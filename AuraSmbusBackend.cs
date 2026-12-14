using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using LibreHardwareMonitor.PawnIo;

namespace GPUControlLab
{
    /// <summary>
    /// Experimental ASUS Aura / ENE SMBus backend used only by Hardware Sandbox recipes.
    ///
    /// This module intentionally does NOT touch Fan Center, MotherboardPawnBackend or
    /// UnifiedFanManager. It loads LibreHardwareMonitor's embedded PawnIO SmbusPIIX4
    /// module and accesses the ENE Aura controller using the register protocol used by
    /// OpenRGB: write the 16-bit ENE register pointer with SMBus WORD_DATA command 0x00,
    /// then read/write the byte through commands 0x81/0x01.
    ///
    /// Every PIIX4 port change is performed while holding the conventional global SMBus
    /// mutex and the previous port is restored before the mutex is released.
    /// </summary>
    internal sealed class AuraSmbusBackend : IDisposable
    {
        private const int SmbusRead = 1;
        private const int SmbusWrite = 0;
        private const int SmbusByteData = 2;
        private const int SmbusWordData = 3;

        private const ushort EneDeviceName = 0x1000;
        private const ushort EneConfigTable = 0x1C00;
        private const ushort EneApply = 0x80A0;

        private const string PawnResource = "LibreHardwareMonitor.Resources.PawnIo.SmbusPIIX4.bin";
        private const string SmbusMutexGlobal = @"Global\Access_SMBUS.HTP.Method";
        private const string SmbusMutexLocal = @"Access_SMBUS.HTP.Method";

        private PawnIo _pawn;
        private readonly Dictionary<ushort, byte> _originalRegisters = new Dictionary<ushort, byte>();
        private bool _disposed;

        public bool ModuleLoaded => _pawn != null && _pawn.IsLoaded;
        public bool Detected { get; private set; }
        public int Port { get; private set; } = -1;
        public byte Address { get; private set; }
        public string DeviceName { get; private set; } = "--";
        public byte[] ConfigTable { get; private set; } = Array.Empty<byte>();
        public int LedCount { get; private set; }
        public string LastError { get; private set; } = "";
        public DateTime LastRefresh { get; private set; }
        public int ModifiedRegisterCount => _originalRegisters.Count;

        public AuraSmbusBackend()
        {
            TryLoadModule();
        }

        private void TryLoadModule()
        {
            try
            {
                MethodInfo loader = typeof(PawnIo).GetMethod(
                    "LoadModuleFromResource",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (loader == null)
                    throw new MissingMethodException("LibreHardwareMonitor PawnIo.LoadModuleFromResource was not found.");

                object result = loader.Invoke(null, new object[] { typeof(PawnIo).Assembly, PawnResource });
                _pawn = result as PawnIo;
                if (_pawn == null || !_pawn.IsLoaded)
                    throw new InvalidOperationException("PawnIO SmbusPIIX4 module could not be loaded. Check PawnIO installation/admin rights.");
                LastError = "";
            }
            catch (Exception ex)
            {
                LastError = ex.GetBaseException().Message;
                try { _pawn?.Close(); } catch { }
                _pawn = null;
            }
        }

        public bool Detect(IEnumerable<int> ports, IEnumerable<byte> addresses, IEnumerable<string> expectedDeviceFragments, out string message)
        {
            message = "";
            LastRefresh = DateTime.Now;
            Detected = false;
            Port = -1;
            Address = 0;
            DeviceName = "--";
            ConfigTable = Array.Empty<byte>();
            LedCount = 0;

            if (!EnsureModule(out message)) return false;

            int[] candidatePorts = (ports ?? Enumerable.Empty<int>()).Distinct().ToArray();
            byte[] candidateAddresses = (addresses ?? Enumerable.Empty<byte>()).Distinct().ToArray();
            string[] expected = (expectedDeviceFragments ?? Enumerable.Empty<string>())
                .Where(v => !string.IsNullOrWhiteSpace(v)).ToArray();

            if (candidatePorts.Length == 0) candidatePorts = new[] { 1, 0, 2 };
            if (candidateAddresses.Length == 0) candidateAddresses = new byte[] { 0x40, 0x4E, 0x4F };

            var attempts = new List<string>();
            foreach (int port in candidatePorts)
            {
                if (port < 0 || port > 4) continue;
                foreach (byte address in candidateAddresses)
                {
                    try
                    {
                        byte[] nameBytes = null;
                        byte[] config = null;
                        bool ok = WithPort(port, delegate
                        {
                            // Mirror OpenRGB's read-only ENE detection guard before using the
                            // ENE indirect register protocol.  ENE maps BYTE_DATA 0xA0..0xAF
                            // to the values 0x00..0x0F.  This avoids sending ENE pointer writes
                            // to an unrelated SMBus device that happens to share a candidate address.
                            for (int probe = 0; probe < 16; probe++)
                            {
                                byte observed = SmbusReadByteDataNoLock(address, (byte)(0xA0 + probe));
                                if (observed != (byte)probe)
                                    throw new AuraTargetMismatchException($"ENE probe mismatch at 0x{0xA0 + probe:X2}: 0x{observed:X2}");
                            }

                            nameBytes = ReadBlockNoLock(address, EneDeviceName, 16);
                            string name = DecodeAscii(nameBytes);
                            if (!DeviceMatches(name, expected))
                                throw new AuraTargetMismatchException($"signature '{name}'");
                            config = ReadBlockNoLock(address, EneConfigTable, 64);
                        }, out string detail);

                        if (!ok)
                        {
                            attempts.Add($"P{port}/0x{address:X2}: {detail}");
                            continue;
                        }

                        string deviceName = DecodeAscii(nameBytes);
                        int ledCount = config != null && config.Length > 2 ? config[2] : 0;
                        // ENE v2 boards normally expose no more than 10 logical LEDs/channels.
                        // Never guess an invalid count for writes; a recipe may still read RAW.
                        if (ledCount < 1 || ledCount > 10) ledCount = 0;

                        Port = port;
                        Address = address;
                        DeviceName = deviceName;
                        ConfigTable = config ?? Array.Empty<byte>();
                        LedCount = ledCount;
                        Detected = true;
                        LastError = "";
                        message = $"Aura detected · {DeviceName} · PIIX4 port {Port} · SMBus 0x{Address:X2}" +
                                  (LedCount > 0 ? $" · LEDs/channels {LedCount}" : " · LED count unvalidated");
                        return true;
                    }
                    catch (Exception ex)
                    {
                        attempts.Add($"P{port}/0x{address:X2}: {ex.GetBaseException().Message}");
                    }
                }
            }

            LastError = attempts.Count == 0
                ? "No valid PIIX4 ports/addresses were provided."
                : "Aura signature not found. " + string.Join(" | ", attempts.Take(8));
            message = LastError;
            return false;
        }

        private static bool DeviceMatches(string actual, string[] expected)
        {
            if (string.IsNullOrWhiteSpace(actual)) return false;
            if (expected == null || expected.Length == 0) return true;
            return expected.Any(fragment => actual.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public bool ReadRegister(ushort register, out byte value, out string message)
        {
            value = 0;
            message = "";
            if (!Detected)
            {
                message = "Aura target is not detected.";
                return false;
            }

            byte read = 0;
            bool ok = WithPort(Port, delegate { read = EneReadNoLock(Address, register); }, out message);
            if (ok)
            {
                value = read;
                message = $"Aura 0x{register:X4} = 0x{value:X2}";
            }
            return ok;
        }

        public bool ReadRegisters(IEnumerable<ushort> registers, out Dictionary<ushort, byte> values, out string message)
        {
            values = new Dictionary<ushort, byte>();
            message = "";
            if (!Detected)
            {
                message = "Aura target is not detected.";
                return false;
            }

            ushort[] list = (registers ?? Enumerable.Empty<ushort>()).Distinct().OrderBy(v => v).ToArray();
            Dictionary<ushort, byte> local = values;
            bool ok = WithPort(Port, delegate
            {
                foreach (ushort reg in list)
                    local[reg] = EneReadNoLock(Address, reg);
            }, out message);
            if (ok) message = $"Aura read {values.Count} ENE registers.";
            return ok;
        }

        public bool WriteRegister(ushort register, byte value, bool backup, out byte readback, out string message)
        {
            readback = 0;
            message = "";
            if (!Detected)
            {
                message = "Aura target is not detected.";
                return false;
            }
            // ENE 0x80A0 = APPLY/SAVE command. 0xAA persists to controller flash.
            // Hardware Sandbox is deliberately volatile-only: never allow SAVE through RAW writes.
            if (register == EneApply && value == 0xAA)
            {
                message = "Aura SAVE/flash command 0xAA is blocked by Sandbox policy.";
                return false;
            }

            byte rb = 0;
            bool ok = WithPort(Port, delegate
            {
                if (backup && register != EneApply && !_originalRegisters.ContainsKey(register))
                    _originalRegisters[register] = EneReadNoLock(Address, register);
                EneWriteNoLock(Address, register, value);
                rb = EneReadNoLock(Address, register);
            }, out message);
            readback = rb;
            if (ok)
            {
                ok = rb == value;
                message = ok
                    ? $"Aura 0x{register:X4} <- 0x{value:X2} · readback OK"
                    : $"Aura 0x{register:X4} <- 0x{value:X2} · readback 0x{rb:X2} (mismatch)";
            }
            return ok;
        }

        public bool ApplyEffect(
            ushort effectBase,
            ushort modeRegister,
            ushort speedRegister,
            ushort directionRegister,
            ushort applyRegister,
            int ledCount,
            byte mode,
            byte red,
            byte green,
            byte blue,
            out string message)
        {
            message = "";
            if (!Detected)
            {
                message = "Aura target is not detected.";
                return false;
            }
            if (ledCount < 1 || ledCount > 10)
            {
                message = "Aura LED/channel count is not validated; RGB write blocked.";
                return false;
            }

            bool ok = WithPort(Port, delegate
            {
                // Effect buffer on these ENE v2 devices is R, B, G per logical LED.
                for (int i = 0; i < ledCount; i++)
                {
                    ushort rReg = (ushort)(effectBase + (i * 3));
                    ushort bReg = (ushort)(rReg + 1);
                    ushort gReg = (ushort)(rReg + 2);
                    BackupNoLock(rReg);
                    BackupNoLock(bReg);
                    BackupNoLock(gReg);
                    EneWriteNoLock(Address, rReg, red);
                    EneWriteNoLock(Address, bReg, blue);
                    EneWriteNoLock(Address, gReg, green);
                }

                BackupNoLock(modeRegister);
                BackupNoLock(speedRegister);
                BackupNoLock(directionRegister);
                EneWriteNoLock(Address, modeRegister, mode);
                EneWriteNoLock(Address, speedRegister, 0x02);      // normal
                EneWriteNoLock(Address, directionRegister, 0x00);  // forward

                // Apply volatile state only. Never issue ENE SAVE/flash (0xAA) in Sandbox.
                EneWriteNoLock(Address, applyRegister, 0x01);

                for (int i = 0; i < ledCount; i++)
                {
                    ushort rReg = (ushort)(effectBase + (i * 3));
                    ushort bReg = (ushort)(rReg + 1);
                    ushort gReg = (ushort)(rReg + 2);
                    byte rReadback = EneReadNoLock(Address, rReg);
                    byte bReadback = EneReadNoLock(Address, bReg);
                    byte gReadback = EneReadNoLock(Address, gReg);
                    if (rReadback != red || bReadback != blue || gReadback != green)
                        throw new InvalidOperationException($"Aura RGB readback mismatch at LED {i}: expected ({red},{blue},{green}), read ({rReadback},{bReadback},{gReadback}).");
                }

                byte modeRb = EneReadNoLock(Address, modeRegister);
                if (modeRb != mode)
                    throw new InvalidOperationException($"Aura mode readback mismatch: wrote 0x{mode:X2}, read 0x{modeRb:X2}.");
            }, out message);

            if (ok)
                message = $"Aura applied · mode {mode} · RGB({red},{green},{blue}) · {ledCount} LEDs/channels · volatile only";
            return ok;
        }

        public bool RestoreSession(ushort applyRegister, out string message)
        {
            message = "";
            if (_originalRegisters.Count == 0)
            {
                message = "Aura sandbox session has no modified persistent registers.";
                return true;
            }
            if (!Detected)
            {
                message = "Aura restore pending, but target is not detected.";
                return false;
            }

            KeyValuePair<ushort, byte>[] restore = _originalRegisters.OrderByDescending(k => k.Key).ToArray();
            bool ok = WithPort(Port, delegate
            {
                foreach (KeyValuePair<ushort, byte> pair in restore)
                    EneWriteNoLock(Address, pair.Key, pair.Value);
                EneWriteNoLock(Address, applyRegister, 0x01);

                foreach (KeyValuePair<ushort, byte> pair in restore)
                {
                    byte readback = EneReadNoLock(Address, pair.Key);
                    if (readback != pair.Value)
                        throw new InvalidOperationException($"Aura restore readback mismatch at 0x{pair.Key:X4}: expected 0x{pair.Value:X2}, read 0x{readback:X2}.");
                }
            }, out message);
            if (ok)
            {
                _originalRegisters.Clear();
                message = $"Aura sandbox restored {restore.Length} registers and applied original state.";
            }
            return ok;
        }

        public string StatusText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== ASUS AURA / ENE SMBUS SANDBOX ===");
            sb.AppendLine($"PawnIO PIIX4 module: {(ModuleLoaded ? "loaded" : "unavailable")}");
            sb.AppendLine($"Detected: {Detected}");
            sb.AppendLine($"Device: {DeviceName}");
            sb.AppendLine($"PIIX4 port: {(Port < 0 ? "--" : Port.ToString())}");
            sb.AppendLine($"SMBus address: {(Detected ? $"0x{Address:X2}" : "--")}");
            sb.AppendLine($"LED/channel count: {(LedCount > 0 ? LedCount.ToString() : "unvalidated")}");
            sb.AppendLine($"Modified registers this session: {_originalRegisters.Count}");
            if (!string.IsNullOrWhiteSpace(LastError)) sb.AppendLine("Last error: " + LastError);
            return sb.ToString();
        }

        private void BackupNoLock(ushort register)
        {
            if (register == EneApply || _originalRegisters.ContainsKey(register)) return;
            _originalRegisters[register] = EneReadNoLock(Address, register);
        }

        private byte[] ReadBlockNoLock(byte address, ushort start, int count)
        {
            var result = new byte[count];
            for (int i = 0; i < count; i++) result[i] = EneReadNoLock(address, (ushort)(start + i));
            return result;
        }

        private byte EneReadNoLock(byte address, ushort register)
        {
            ushort swapped = (ushort)(((register << 8) & 0xFF00) | ((register >> 8) & 0x00FF));
            SmbusWriteWordNoLock(address, 0x00, swapped);
            return SmbusReadByteDataNoLock(address, 0x81);
        }

        private void EneWriteNoLock(byte address, ushort register, byte value)
        {
            ushort swapped = (ushort)(((register << 8) & 0xFF00) | ((register >> 8) & 0x00FF));
            SmbusWriteWordNoLock(address, 0x00, swapped);
            SmbusWriteByteDataNoLock(address, 0x01, value);
        }

        private byte SmbusReadByteDataNoLock(byte address, byte command)
        {
            long[] input = { address, SmbusRead, command, SmbusByteData };
            long[] output = new long[1];
            int hr = _pawn.ExecuteHr("ioctl_smbus_xfer", input, (uint)input.Length, output, 1, out uint returned);
            if (hr != 0 || returned < 1)
                throw new InvalidOperationException($"SMBus BYTE_DATA read failed at 0x{address:X2}/0x{command:X2} (hr=0x{unchecked((uint)hr):X8}).");
            return (byte)(output[0] & 0xFF);
        }

        private void SmbusWriteByteDataNoLock(byte address, byte command, byte value)
        {
            long[] input = { address, SmbusWrite, command, SmbusByteData, value };
            long[] output = Array.Empty<long>();
            int hr = _pawn.ExecuteHr("ioctl_smbus_xfer", input, (uint)input.Length, output, 0, out uint _);
            if (hr != 0)
                throw new InvalidOperationException($"SMBus BYTE_DATA write failed at 0x{address:X2}/0x{command:X2} (hr=0x{unchecked((uint)hr):X8}).");
        }

        private void SmbusWriteWordNoLock(byte address, byte command, ushort value)
        {
            long[] input = { address, SmbusWrite, command, SmbusWordData, value };
            long[] output = Array.Empty<long>();
            int hr = _pawn.ExecuteHr("ioctl_smbus_xfer", input, (uint)input.Length, output, 0, out uint _);
            if (hr != 0)
                throw new InvalidOperationException($"SMBus WORD_DATA write failed at 0x{address:X2}/0x{command:X2} (hr=0x{unchecked((uint)hr):X8}).");
        }

        private bool WithPort(int port, Action action, out string message)
        {
            message = "";
            if (!EnsureModule(out message)) return false;

            Mutex mutex = null;
            bool owned = false;
            int previousPort = -1;
            bool selected = false;
            try
            {
                mutex = OpenSmbusMutex();
                try
                {
                    owned = mutex.WaitOne(5000);
                }
                catch (AbandonedMutexException)
                {
                    owned = true;
                }
                if (!owned) throw new TimeoutException("Timeout waiting for global SMBus mutex.");

                long[] selectOut = new long[1];
                long[] selectIn = { port };
                int hr = _pawn.ExecuteHr("ioctl_piix4_port_sel", selectIn, 1, selectOut, 1, out uint returned);
                if (hr != 0 || returned < 1)
                    throw new InvalidOperationException($"PIIX4 port {port} select failed (hr=0x{unchecked((uint)hr):X8}).");
                previousPort = (int)selectOut[0];
                selected = true;

                action();
                message = "OK";
                return true;
            }
            catch (AuraTargetMismatchException ex)
            {
                message = ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                LastError = ex.GetBaseException().Message;
                message = LastError;
                return false;
            }
            finally
            {
                if (selected && previousPort >= 0)
                {
                    try
                    {
                        long[] restoreOut = new long[1];
                        long[] restoreIn = { previousPort };
                        _pawn.ExecuteHr("ioctl_piix4_port_sel", restoreIn, 1, restoreOut, 1, out uint _);
                    }
                    catch { }
                }
                if (owned)
                {
                    try { mutex?.ReleaseMutex(); } catch { }
                }
                try { mutex?.Dispose(); } catch { }
            }
        }

        private static Mutex OpenSmbusMutex()
        {
            try { return new Mutex(false, SmbusMutexGlobal); }
            catch { return new Mutex(false, SmbusMutexLocal); }
        }

        private bool EnsureModule(out string message)
        {
            if (_disposed)
            {
                message = "Aura SMBus backend is disposed.";
                return false;
            }
            if (_pawn == null || !_pawn.IsLoaded)
            {
                TryLoadModule();
                if (_pawn == null || !_pawn.IsLoaded)
                {
                    message = "PawnIO SmbusPIIX4 unavailable: " + LastError;
                    return false;
                }
            }
            message = "OK";
            return true;
        }

        private static string DecodeAscii(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            var sb = new StringBuilder();
            foreach (byte b in bytes)
            {
                if (b == 0 || b == 0xFF) break;
                if (b >= 32 && b <= 126) sb.Append((char)b);
                else break;
            }
            return sb.ToString().Trim();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _pawn?.Close(); } catch { }
            _pawn = null;
        }

        private sealed class AuraTargetMismatchException : Exception
        {
            public AuraTargetMismatchException(string message) : base(message) { }
        }
    }
}
