using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace GPUControlLab
{
    /// <summary>
    /// Experimental generic ACPI Embedded Controller access for Hardware Sandbox / OEM Lab.
    ///
    /// Uses LibreHardwareMonitor's embedded PawnIO LpcIO module, but implements only the
    /// standard ACPI EC byte protocol on ports 0x66/0x62. Reads are useful for discovery on
    /// OEM systems where LHM has no board-specific EC map. E1 does not force a 0xFF bank switch
    /// on unknown hardware; the 00-FF snapshot therefore represents the EC page exposed by firmware. Writes are never automatic and are
    /// intended only for board-gated Sandbox recipes with an explicit register allowlist.
    ///
    /// IMPORTANT: firmware/ACPI does not coordinate with the userspace mutex. Generic EC writes
    /// are therefore model-specific and experimental. Register 0xFF is blocked from writing
    /// because it is commonly used as a bank selector by EC implementations.
    /// </summary>
    internal sealed class AcpiEcBackend : IDisposable
    {
        private const ushort CommandPort = 0x66;
        private const ushort DataPort = 0x62;
        private const byte CommandRead = 0x80;
        private const byte CommandWrite = 0x81;
        private const byte StatusOutputBufferFull = 0x01;
        private const byte StatusInputBufferFull = 0x02;
        private const int WaitSpins = 50;
        private const int MaxRetries = 4;

        private readonly object _gate = new object();
        private readonly Dictionary<byte, byte> _original = new Dictionary<byte, byte>();
        private object _lpcIo;
        private MethodInfo _readPort;
        private MethodInfo _writePort;
        private MethodInfo _close;
        private MethodInfo _waitEc;
        private MethodInfo _releaseEc;
        private bool _disposed;
        private int _waitReadFailures;

        public bool ModuleLoaded => _lpcIo != null && _readPort != null && _writePort != null;
        public string LastError { get; private set; } = "";
        public DateTime LastAccess { get; private set; }
        public int ModifiedRegisterCount => _original.Count;

        public AcpiEcBackend()
        {
            TryLoadModule();
        }

        private void TryLoadModule()
        {
            if (_disposed) return;
            try
            {
                Assembly asm = typeof(Computer).Assembly;
                Type lpcType = asm.GetType("LibreHardwareMonitor.PawnIo.LpcIO", false);
                if (lpcType == null)
                    throw new TypeLoadException("LibreHardwareMonitor PawnIO LpcIO type was not found.");

                _lpcIo = Activator.CreateInstance(lpcType, true);
                _readPort = lpcType.GetMethod("ReadPort", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(ushort) }, null);
                _writePort = lpcType.GetMethod("WritePort", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(ushort), typeof(byte) }, null);
                _close = lpcType.GetMethod("Close", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                Type mutexes = asm.GetType("LibreHardwareMonitor.Hardware.Mutexes", false);
                _waitEc = mutexes?.GetMethod("WaitEc", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(int) }, null);
                _releaseEc = mutexes?.GetMethod("ReleaseEc", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

                if (_lpcIo == null || _readPort == null || _writePort == null || _waitEc == null || _releaseEc == null)
                    throw new MissingMethodException("Required LHM PawnIO/EC methods are unavailable.");

                LastError = "";
            }
            catch (Exception ex)
            {
                LastError = ex.GetBaseException().Message;
                try { _close?.Invoke(_lpcIo, null); } catch { }
                _lpcIo = null;
                _readPort = null;
                _writePort = null;
                _close = null;
                _waitEc = null;
                _releaseEc = null;
            }
        }

        private bool EnsureModule(out string message)
        {
            if (_disposed)
            {
                message = "ACPI EC backend is disposed.";
                return false;
            }
            if (!ModuleLoaded)
            {
                TryLoadModule();
                if (!ModuleLoaded)
                {
                    message = "PawnIO LpcIO unavailable: " + LastError;
                    return false;
                }
            }
            message = "OK";
            return true;
        }

        private bool AcquireEc(int timeoutMs)
        {
            object result = _waitEc?.Invoke(null, new object[] { timeoutMs });
            return result is bool b && b;
        }

        private void ReleaseEc()
        {
            try { _releaseEc?.Invoke(null, null); } catch { }
        }

        private byte ReadPort(ushort port)
        {
            return (byte)_readPort.Invoke(_lpcIo, new object[] { port });
        }

        private void WritePort(ushort port, byte value)
        {
            _writePort.Invoke(_lpcIo, new object[] { port, value });
        }

        private bool WaitForStatus(byte status, bool set)
        {
            for (int i = 0; i < WaitSpins; i++)
            {
                byte value = ReadPort(CommandPort);
                bool has = (value & status) != 0;
                if (has == set) return true;
                Thread.Sleep(1);
            }
            return false;
        }

        private bool WaitWrite()
        {
            return WaitForStatus(StatusInputBufferFull, false);
        }

        private bool WaitRead()
        {
            if (_waitReadFailures > 20) return true;

            for (int i = 0; i < MaxRetries; i++)
            {
                byte status = ReadPort(CommandPort);
                if ((status & StatusOutputBufferFull) != 0)
                {
                    _waitReadFailures = 0;
                    return true;
                }
                Thread.Sleep(1);
            }

            // Same compatibility fallback used by LHM on some ASUS/EC implementations:
            // data can be ready once IBF is clear even when OBF is unreliable.
            for (int i = 0; i < WaitSpins; i++)
            {
                byte status = ReadPort(CommandPort);
                if ((status & StatusInputBufferFull) == 0)
                {
                    _waitReadFailures = 0;
                    return true;
                }
                Thread.Sleep(1);
            }

            _waitReadFailures++;
            return false;
        }

        private bool ReadByteNoLock(byte register, out byte value)
        {
            value = 0;
            for (int attempt = 0; attempt < MaxRetries; attempt++)
            {
                if (!WaitWrite()) continue;
                WritePort(CommandPort, CommandRead);
                if (!WaitWrite()) continue;
                WritePort(DataPort, register);
                if (!WaitWrite() || !WaitRead()) continue;
                value = ReadPort(DataPort);
                return true;
            }
            return false;
        }

        private bool WriteByteNoLock(byte register, byte value)
        {
            for (int attempt = 0; attempt < MaxRetries; attempt++)
            {
                if (!WaitWrite()) continue;
                WritePort(CommandPort, CommandWrite);
                if (!WaitWrite()) continue;
                WritePort(DataPort, register);
                if (!WaitWrite()) continue;
                WritePort(DataPort, value);
                return true;
            }
            return false;
        }

        public bool Snapshot(out byte[] registers, out string message)
        {
            registers = null;
            message = "";
            if (!EnsureModule(out message)) return false;

            lock (_gate)
            {
                if (!AcquireEc(1000))
                {
                    message = "Could not acquire LibreHardwareMonitor EC mutex.";
                    return false;
                }
                try
                {
                    // Fast preflight prevents a machine with no responsive ACPI EC from spending
                    // a long time timing out across all 256 offsets.
                    int preflightFailures = 0;
                    foreach (byte probe in new byte[] { 0x00, 0x20, 0x40, 0x80 })
                        if (!ReadByteNoLock(probe, out byte _)) preflightFailures++;
                    if (preflightFailures >= 3)
                    {
                        message = "ACPI EC preflight failed; generic EC 00-FF read was aborted.";
                        LastError = message;
                        return false;
                    }

                    var data = new byte[256];
                    var failures = new List<byte>();
                    for (int i = 0; i < 256; i++)
                    {
                        if (!ReadByteNoLock((byte)i, out data[i]))
                            failures.Add((byte)i);
                    }
                    registers = data;
                    LastAccess = DateTime.Now;
                    LastError = failures.Count == 0 ? "" : $"{failures.Count} EC byte(s) did not answer.";
                    message = failures.Count == 0
                        ? "ACPI EC 00-FF snapshot captured (256 bytes; no forced bank switch)."
                        : $"ACPI EC snapshot captured with {failures.Count} read failure(s): " + string.Join(", ", failures.Take(24).Select(v => $"0x{v:X2}"));
                    return failures.Count < 128;
                }
                catch (Exception ex)
                {
                    LastError = ex.GetBaseException().Message;
                    message = LastError;
                    return false;
                }
                finally
                {
                    ReleaseEc();
                }
            }
        }

        public bool ReadRegister(byte register, out byte value, out string message)
        {
            value = 0;
            message = "";
            if (!EnsureModule(out message)) return false;
            lock (_gate)
            {
                if (!AcquireEc(750))
                {
                    message = "Could not acquire LibreHardwareMonitor EC mutex.";
                    return false;
                }
                try
                {
                    bool ok = ReadByteNoLock(register, out value);
                    LastAccess = DateTime.Now;
                    message = ok ? $"EC 0x{register:X2} = 0x{value:X2}" : $"EC 0x{register:X2} read failed.";
                    if (!ok) LastError = message;
                    return ok;
                }
                catch (Exception ex)
                {
                    LastError = ex.GetBaseException().Message;
                    message = LastError;
                    return false;
                }
                finally { ReleaseEc(); }
            }
        }

        public bool WriteRegister(byte register, byte value, out byte readback, out string message)
        {
            readback = 0;
            message = "";
            if (register == 0xFF)
            {
                message = "EC register 0xFF is blocked by Sandbox policy (commonly used as bank selector).";
                return false;
            }
            if (!EnsureModule(out message)) return false;

            lock (_gate)
            {
                if (!AcquireEc(1000))
                {
                    message = "Could not acquire LibreHardwareMonitor EC mutex.";
                    return false;
                }
                try
                {
                    if (!ReadByteNoLock(register, out byte original))
                    {
                        message = $"Could not back up EC 0x{register:X2}; write blocked.";
                        return false;
                    }
                    if (!_original.ContainsKey(register)) _original[register] = original;
                    if (!WriteByteNoLock(register, value))
                    {
                        message = $"EC 0x{register:X2} write failed.";
                        return false;
                    }
                    bool readOk = ReadByteNoLock(register, out readback);
                    LastAccess = DateTime.Now;
                    bool ok = readOk && readback == value;
                    message = $"EC 0x{register:X2}: 0x{original:X2} -> 0x{value:X2} · readback {(readOk ? $"0x{readback:X2}" : "FAILED")} · {(ok ? "OK" : "REVIEW")}";
                    return ok;
                }
                catch (Exception ex)
                {
                    LastError = ex.GetBaseException().Message;
                    message = LastError;
                    return false;
                }
                finally { ReleaseEc(); }
            }
        }

        public bool RestoreSession(out string message)
        {
            message = "";
            if (_original.Count == 0)
            {
                message = "ACPI EC sandbox session has no modified registers.";
                return true;
            }
            if (!EnsureModule(out message)) return false;

            lock (_gate)
            {
                if (!AcquireEc(1000))
                {
                    message = "Could not acquire LibreHardwareMonitor EC mutex.";
                    return false;
                }
                try
                {
                    bool all = true;
                    var lines = new List<string>();
                    foreach (var pair in _original.OrderByDescending(v => v.Key).ToArray())
                    {
                        bool wrote = WriteByteNoLock(pair.Key, pair.Value);
                        bool read = ReadByteNoLock(pair.Key, out byte rb);
                        bool ok = wrote && read && rb == pair.Value;
                        all &= ok;
                        lines.Add($"EC 0x{pair.Key:X2}: restore 0x{pair.Value:X2} · readback {(read ? $"0x{rb:X2}" : "FAILED")} · {(ok ? "OK" : "REVIEW")}");
                    }
                    if (all) _original.Clear();
                    message = string.Join(Environment.NewLine, lines);
                    return all;
                }
                catch (Exception ex)
                {
                    LastError = ex.GetBaseException().Message;
                    message = LastError;
                    return false;
                }
                finally { ReleaseEc(); }
            }
        }

        public string StatusText()
        {
            return "=== GENERIC ACPI EC ===\r\n" +
                   $"PawnIO LpcIO: {(ModuleLoaded ? "loaded" : "unavailable")}\r\n" +
                   "Protocol: ACPI EC ports 0x66/0x62 · offsets 00-FF · no forced bank switch\r\n" +
                   $"Modified registers: {_original.Count}\r\n" +
                   $"Last access: {(LastAccess == default ? "--" : LastAccess.ToString("yyyy-MM-dd HH:mm:ss"))}\r\n" +
                   (string.IsNullOrWhiteSpace(LastError) ? "" : "Last error: " + LastError + "\r\n");
        }

        public void Dispose()
        {
            if (_disposed) return;
            // Restore while the backend is still usable; EnsureModule intentionally rejects
            // operations once _disposed becomes true.
            try { RestoreSession(out string _); } catch { }
            _disposed = true;
            try { _close?.Invoke(_lpcIo, null); } catch { }
            _lpcIo = null;
        }
    }
}
