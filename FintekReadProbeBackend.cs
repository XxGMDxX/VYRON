using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace GPUControlLab
{
    /// <summary>
    /// Isolated Fintek diagnostic/control module for the F71869A/F71811 family.
    /// It reuses the already-open LibreHardwareMonitor instance owned by the stable v3.10.1
    /// motherboard backend. It never opens a second Computer/PawnIO instance.
    ///
    /// Read path: parses the LHM F718XX report and, when possible, reads the same live
    /// F718XX object through reflection.
    /// Write path: experimental and deliberately limited to FAN1/FAN2/FAN3 duty control.
    /// Before the first write per channel it stores the original PWM byte and CR96 mode bits.
    /// Restore puts those original values back. Fan Center remains untouched.
    /// </summary>
    internal sealed class FintekReadProbeBackend
    {
        private readonly MotherboardPawnBackend _motherboard;
        private readonly byte?[] _registers = new byte?[256];
        private readonly List<FanProbe> _fans = new List<FanProbe>();

        private object _superIoObject;
        private MethodInfo _readByteMethod;
        private MethodInfo _writeByteMethod;
        private MethodInfo _waitIsaMethod;
        private MethodInfo _releaseIsaMethod;
        private readonly bool[] _modified = new bool[3];
        private readonly byte[] _originalPwm = new byte[3];
        private readonly byte[] _originalModeBits = new byte[3];
        private readonly Dictionary<byte, byte> _sandboxOriginalRegisters = new Dictionary<byte, byte>();

        private static readonly byte[] TachRegs = { 0xA0, 0xB0, 0xC0 };
        private static readonly byte[] PwmRegs = { 0xA3, 0xB3, 0xC3 };
        private static readonly byte[] CurrentDutyRegs = { 0x2D, 0x2E, 0x2F };

        public bool Detected { get; private set; }
        public bool WriteBridgeReady { get; private set; }
        public string ChipName { get; private set; } = "--";
        public string BaseAddress { get; private set; } = "--";
        public string LastError { get; private set; } = "";
        public string WriteBridgeStatus { get; private set; } = "Not initialized";
        public DateTime LastRefresh { get; private set; }
        public IReadOnlyList<FanProbe> Fans => _fans;
        public bool HasModifiedChannels => _modified.Any(v => v);

        public sealed class FanProbe
        {
            public int Index;
            public string LogicalName;
            public byte TachRegister;
            public ushort RawCounter;
            public float? DecodedRpm;
            public float? LhmRpm;
            public byte? PwmControlByte;
            public byte? PwmValueByte;
            public int Mode;
            public bool Modified;

            public float? DutyPercent => PwmValueByte.HasValue ? PwmValueByte.Value * 100f / 255f : null;

            public string ModeText
            {
                get
                {
                    return Mode switch
                    {
                        0 => "AUTO RPM",
                        1 => "AUTO DUTY",
                        2 => "MANUAL RPM",
                        3 => "MANUAL DUTY",
                        _ => "--"
                    };
                }
            }

            public string MatchText
            {
                get
                {
                    if (!DecodedRpm.HasValue || !LhmRpm.HasValue) return "--";
                    float a = DecodedRpm.Value;
                    float b = LhmRpm.Value;
                    if (a == 0f && b == 0f) return "OK";
                    float max = Math.Max(Math.Abs(a), Math.Abs(b));
                    if (max < 1f) return "OK";
                    float delta = Math.Abs(a - b) / max * 100f;
                    return delta <= 5f ? $"OK ({delta:0.0}%)" : $"REVIEW ({delta:0.0}%)";
                }
            }
        }

        public FintekReadProbeBackend(MotherboardPawnBackend motherboard)
        {
            _motherboard = motherboard;
        }

        public bool Refresh()
        {
            Detected = false;
            WriteBridgeReady = false;
            ChipName = "--";
            BaseAddress = "--";
            LastError = "";
            WriteBridgeStatus = "Not initialized";
            _fans.Clear();
            Array.Clear(_registers, 0, _registers.Length);
            LastRefresh = DateTime.Now;

            if (!_motherboard.IsOpen)
            {
                LastError = "Motherboard backend is not open.";
                return false;
            }

            var fintekNode = _motherboard.HardwareNodes.FirstOrDefault(n =>
                (n.Name ?? "").IndexOf("Fintek", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (n.Identifier ?? "").IndexOf("f718", StringComparison.OrdinalIgnoreCase) >= 0);

            if (fintekNode == null)
            {
                LastError = "No Fintek Super I/O node detected by the stable motherboard backend.";
                return false;
            }

            ChipName = string.IsNullOrWhiteSpace(fintekNode.Name) ? "Fintek F718XX" : fintekNode.Name;

            string report = _motherboard.GetLibreHardwareMonitorReport();
            if (string.IsNullOrWhiteSpace(report))
            {
                LastError = "LibreHardwareMonitor report is empty.";
                return false;
            }

            if (!TryParseF718xxSection(report, out string baseAddress))
            {
                LastError = "Fintek was detected, but the LPC F718XX register dump was not found in the LibreHardwareMonitor report.";
                return false;
            }

            BaseAddress = baseAddress;
            Detected = true;
            BuildFanComparison(fintekNode);
            TryAttachWriteBridge();
            if (WriteBridgeReady)
                RefreshDirectTelemetry();
            return true;
        }

        private bool TryParseF718xxSection(string report, out string baseAddress)
        {
            baseAddress = "--";
            string[] lines = report.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int section = -1;

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Equals("LPC F718XX", StringComparison.OrdinalIgnoreCase))
                {
                    section = i;
                    break;
                }
            }

            if (section < 0) return false;

            Regex baseRx = new Regex(@"Base Address:\s*0x(?<addr>[0-9A-Fa-f]{1,4})", RegexOptions.CultureInvariant);
            Regex rowRx = new Regex(@"^\s*(?<row>[0-9A-Fa-f]{2})\s+(?<bytes>(?:[0-9A-Fa-f]{2}\s+){15}[0-9A-Fa-f]{2})\s*$", RegexOptions.CultureInvariant);
            bool sawRegisters = false;
            bool parsedAny = false;

            for (int i = section + 1; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                if (i > section + 1 && trimmed.StartsWith("LPC ", StringComparison.OrdinalIgnoreCase))
                    break;

                Match bm = baseRx.Match(line);
                if (bm.Success)
                    baseAddress = "0x" + bm.Groups["addr"].Value.ToUpperInvariant().PadLeft(4, '0');

                if (trimmed.Equals("Hardware Monitor Registers", StringComparison.OrdinalIgnoreCase))
                {
                    sawRegisters = true;
                    continue;
                }

                if (!sawRegisters) continue;

                Match rm = rowRx.Match(line);
                if (!rm.Success) continue;

                int row = int.Parse(rm.Groups["row"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                string[] values = rm.Groups["bytes"].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                for (int col = 0; col < 16 && col < values.Length; col++)
                {
                    int address = row + col;
                    if (address >= 0 && address < 256 && byte.TryParse(values[col], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte value))
                    {
                        _registers[address] = value;
                        parsedAny = true;
                    }
                }
            }

            return parsedAny;
        }

        private void BuildFanComparison(MotherboardPawnBackend.HardwareNodeSnapshot fintekNode)
        {
            var lhmFans = fintekNode.Sensors
                .Where(s => string.Equals(s.Type, "Fan", StringComparison.OrdinalIgnoreCase))
                .ToList();

            byte modeRegister = _registers[0x96] ?? 0;
            for (int i = 0; i < 3; i++)
            {
                byte reg = TachRegs[i];
                ushort raw = 0;
                float? rpm = null;
                if (_registers[reg].HasValue && _registers[reg + 1].HasValue)
                {
                    raw = (ushort)((_registers[reg].Value << 8) | _registers[reg + 1].Value);
                    if (raw > 0)
                        rpm = raw < 0x0FFF ? 1500000f / raw : 0f;
                }

                _fans.Add(new FanProbe
                {
                    Index = i,
                    LogicalName = i switch
                    {
                        0 => "CPU FAN / FAN1",
                        1 => "SYS FAN 1 / FAN2",
                        _ => "SYS FAN 2 / FAN3"
                    },
                    TachRegister = reg,
                    RawCounter = raw,
                    DecodedRpm = rpm,
                    LhmRpm = i < lhmFans.Count ? lhmFans[i].Value : null,
                    PwmControlByte = _registers[PwmRegs[i]],
                    PwmValueByte = _registers[CurrentDutyRegs[i]],
                    Mode = (modeRegister >> (i * 2)) & 0x03,
                    Modified = _modified[i]
                });
            }
        }

        private bool TryAttachWriteBridge()
        {
            _superIoObject = null;
            _readByteMethod = null;
            _writeByteMethod = null;
            _waitIsaMethod = null;
            _releaseIsaMethod = null;
            WriteBridgeReady = false;

            // Limit the experimental write bridge to the family physically validated in this project.
            string chip = ChipName ?? "";
            if (chip.IndexOf("F71869A", StringComparison.OrdinalIgnoreCase) < 0 &&
                chip.IndexOf("F71811", StringComparison.OrdinalIgnoreCase) < 0)
            {
                WriteBridgeStatus = "WRITE BLOCKED: only F71869A/F71811 is enabled in F2.";
                return false;
            }

            try
            {
                FieldInfo computerField = typeof(MotherboardPawnBackend).GetField("_computer", BindingFlags.Instance | BindingFlags.NonPublic);
                if (computerField?.GetValue(_motherboard) is not Computer computer)
                {
                    WriteBridgeStatus = "WRITE BLOCKED: stable LHM Computer instance not found.";
                    return false;
                }

                IHardware target = WalkHardware(computer.Hardware).FirstOrDefault(hw =>
                    (hw.Identifier?.ToString() ?? "").IndexOf("f718", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (hw.Name ?? "").IndexOf("F71869", StringComparison.OrdinalIgnoreCase) >= 0);

                if (target == null)
                {
                    WriteBridgeStatus = "WRITE BLOCKED: Fintek SuperIOHardware object not found.";
                    return false;
                }

                FieldInfo superIoField = target.GetType().GetField("_superIO", BindingFlags.Instance | BindingFlags.NonPublic);
                _superIoObject = superIoField?.GetValue(target);
                if (_superIoObject == null || !_superIoObject.GetType().Name.Equals("F718XX", StringComparison.OrdinalIgnoreCase))
                {
                    WriteBridgeStatus = "WRITE BLOCKED: internal F718XX object not found.";
                    return false;
                }

                Type f718Type = _superIoObject.GetType();
                _readByteMethod = f718Type.GetMethod("ReadByte", BindingFlags.Instance | BindingFlags.NonPublic);
                _writeByteMethod = f718Type.GetMethod("WriteByte", BindingFlags.Instance | BindingFlags.NonPublic);

                Assembly asm = typeof(Computer).Assembly;
                Type mutexes = asm.GetType("LibreHardwareMonitor.Hardware.Mutexes", false);
                _waitIsaMethod = mutexes?.GetMethod("WaitIsaBus", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                _releaseIsaMethod = mutexes?.GetMethod("ReleaseIsaBus", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

                if (_readByteMethod == null || _writeByteMethod == null || _waitIsaMethod == null || _releaseIsaMethod == null)
                {
                    WriteBridgeStatus = "WRITE BLOCKED: required LHM F718XX/ISA methods were not found.";
                    return false;
                }

                WriteBridgeReady = true;
                WriteBridgeStatus = "READY: same stable LHM/PawnIO instance · backup/verify/restore enabled";
                return true;
            }
            catch (Exception ex)
            {
                WriteBridgeStatus = "WRITE BLOCKED: " + ex.GetBaseException().Message;
                return false;
            }
        }

        private static IEnumerable<IHardware> WalkHardware(IEnumerable<IHardware> roots)
        {
            foreach (IHardware hw in roots)
            {
                yield return hw;
                foreach (IHardware sub in WalkHardware(hw.SubHardware))
                    yield return sub;
            }
        }

        private bool AcquireIsa(int timeoutMs = 250)
        {
            if (!WriteBridgeReady || _waitIsaMethod == null) return false;
            object result = _waitIsaMethod.Invoke(null, new object[] { timeoutMs });
            return result is bool b && b;
        }

        private void ReleaseIsa()
        {
            try { _releaseIsaMethod?.Invoke(null, null); } catch { }
        }

        private byte ReadByteDirect(byte register)
        {
            return (byte)_readByteMethod.Invoke(_superIoObject, new object[] { register });
        }

        private void WriteByteDirect(byte register, byte value)
        {
            _writeByteMethod.Invoke(_superIoObject, new object[] { register, value });
        }

        public bool SetPercent(int channel, int percent, out string message)
        {
            message = "";
            if (channel < 0 || channel > 2)
            {
                message = "Fintek channel must be 0..2.";
                return false;
            }
            percent = Math.Clamp(percent, 0, 100);

            if (!Detected)
                Refresh();
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }

            if (!AcquireIsa())
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }

            try
            {
                byte programSelect = ReadByteDirect(0x9F);
                if ((programSelect & 0x80) != 0)
                {
                    message = $"WRITE BLOCKED: CR9F=0x{programSelect:X2} has FAN_PROG_SEL=1; CR96 is not the fan-mode register in this state.";
                    return false;
                }

                byte mode = ReadByteDirect(0x96);
                int shift = channel * 2;
                byte mask = (byte)(0x03 << shift);

                if (!_modified[channel])
                {
                    _originalPwm[channel] = ReadByteDirect(PwmRegs[channel]);
                    _originalModeBits[channel] = (byte)(mode & mask);
                    _modified[channel] = true;
                }

                // F71869A CR96: 11b = manual duty mode for the selected fan.
                byte manualDutyMode = (byte)((mode & ~mask) | (0x03 << shift));
                byte duty = (byte)Math.Clamp((int)Math.Round(percent * 255.0 / 100.0), 0, 255);

                WriteByteDirect(0x96, manualDutyMode);
                WriteByteDirect(PwmRegs[channel], duty);

                byte modeReadback = ReadByteDirect(0x96);
                byte pwmReadback = ReadByteDirect(PwmRegs[channel]);
                byte currentDuty = ReadByteDirect(CurrentDutyRegs[channel]);
                bool modeOk = (modeReadback & mask) == (manualDutyMode & mask);
                bool pwmOk = pwmReadback == duty;

                message = $"FAN{channel + 1}: request={percent}% ({duty:X2}h) · " +
                          $"PWM={pwmReadback:X2}h · current={currentDuty * 100f / 255f:0.0}% · " +
                          $"mode={ModeText((modeReadback >> shift) & 3)} · verify={(modeOk && pwmOk ? "OK" : "REVIEW")}";
                return modeOk && pwmOk;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
                RefreshDirectTelemetry();
            }
        }

        public bool RestoreChannel(int channel, out string message)
        {
            message = "";
            if (channel < 0 || channel > 2)
            {
                message = "Fintek channel must be 0..2.";
                return false;
            }
            if (!_modified[channel])
            {
                message = $"FAN{channel + 1}: no VYRON Fintek override to restore.";
                return true;
            }
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }
            if (!AcquireIsa())
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }

            try
            {
                int shift = channel * 2;
                byte mask = (byte)(0x03 << shift);
                byte currentMode = ReadByteDirect(0x96);

                // Restore duty first, then restore only this channel's original CR96 mode bits.
                WriteByteDirect(PwmRegs[channel], _originalPwm[channel]);
                byte restoredMode = (byte)((currentMode & ~mask) | _originalModeBits[channel]);
                WriteByteDirect(0x96, restoredMode);

                byte pwmReadback = ReadByteDirect(PwmRegs[channel]);
                byte modeReadback = ReadByteDirect(0x96);
                bool ok = pwmReadback == _originalPwm[channel] && (modeReadback & mask) == _originalModeBits[channel];
                if (ok) _modified[channel] = false;

                message = $"FAN{channel + 1}: restore {(ok ? "OK" : "REVIEW")} · PWM={pwmReadback:X2}h · " +
                          $"mode={ModeText((modeReadback >> shift) & 3)}";
                return ok;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
                RefreshDirectTelemetry();
            }
        }

        public bool RestoreAll(out string message)
        {
            var lines = new List<string>();
            bool all = true;
            for (int i = 0; i < 3; i++)
            {
                if (!_modified[i]) continue;
                bool ok = RestoreChannel(i, out string m);
                all &= ok;
                lines.Add(m);
            }
            message = lines.Count == 0 ? "No Fintek overrides were active." : string.Join(Environment.NewLine, lines);
            return all;
        }

        public bool RefreshDirectTelemetry()
        {
            if (!Detected || !WriteBridgeReady || _fans.Count < 3) return false;
            if (!AcquireIsa(100)) return false;
            try
            {
                byte mode = ReadByteDirect(0x96);
                for (int i = 0; i < 3; i++)
                {
                    byte msb = ReadByteDirect(TachRegs[i]);
                    byte lsb = ReadByteDirect((byte)(TachRegs[i] + 1));
                    ushort raw = (ushort)((msb << 8) | lsb);
                    _fans[i].RawCounter = raw;
                    _fans[i].DecodedRpm = raw > 0 ? (raw < 0x0FFF ? 1500000f / raw : 0f) : null;
                    _fans[i].PwmControlByte = ReadByteDirect(PwmRegs[i]);
                    _fans[i].PwmValueByte = ReadByteDirect(CurrentDutyRegs[i]);
                    _fans[i].Mode = (mode >> (i * 2)) & 0x03;
                    _fans[i].Modified = _modified[i];
                }
                LastRefresh = DateTime.Now;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseIsa();
            }
        }

        public int SandboxModifiedRegisterCount => _sandboxOriginalRegisters.Count;

        public bool SandboxReadRegister(byte register, out byte value, out string message)
        {
            value = 0;
            message = "";
            if (!Detected)
                Refresh();
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }
            if (!AcquireIsa())
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }
            try
            {
                value = ReadByteDirect(register);
                message = $"CR{register:X2}=0x{value:X2}";
                return true;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
            }
        }

        public bool SandboxWriteRegister(byte register, byte value, out byte readback, out string message)
        {
            readback = 0;
            message = "";
            if (!Detected)
                Refresh();
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }
            if (!AcquireIsa())
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }
            try
            {
                if (!_sandboxOriginalRegisters.ContainsKey(register))
                    _sandboxOriginalRegisters[register] = ReadByteDirect(register);

                WriteByteDirect(register, value);
                readback = ReadByteDirect(register);
                bool ok = readback == value;
                message = $"CR{register:X2}: write 0x{value:X2} · readback 0x{readback:X2} · {(ok ? "OK" : "REVIEW")}";
                return ok;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
                RefreshDirectTelemetry();
            }
        }

        public bool SandboxWriteMasked(byte register, byte mask, byte maskedValue, out byte readback, out string message)
        {
            readback = 0;
            message = "";
            if (!Detected)
                Refresh();
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }
            if (!AcquireIsa())
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }
            try
            {
                byte original = ReadByteDirect(register);
                if (!_sandboxOriginalRegisters.ContainsKey(register))
                    _sandboxOriginalRegisters[register] = original;

                byte next = (byte)((original & ~mask) | (maskedValue & mask));
                WriteByteDirect(register, next);
                readback = ReadByteDirect(register);
                bool ok = (readback & mask) == (next & mask);
                message = $"CR{register:X2}: 0x{original:X2} -> 0x{next:X2} · readback 0x{readback:X2} · mask 0x{mask:X2} · {(ok ? "OK" : "REVIEW")}";
                return ok;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
                RefreshDirectTelemetry();
            }
        }

        public bool SandboxReadRegisters(IEnumerable<byte> addresses, out Dictionary<byte, byte> values, out string message)
        {
            values = new Dictionary<byte, byte>();
            message = "";
            if (!Detected)
                Refresh();
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }
            if (!AcquireIsa(250))
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }
            try
            {
                foreach (byte address in addresses.Distinct())
                    values[address] = ReadByteDirect(address);
                message = $"{values.Count} live register(s) read.";
                return true;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
            }
        }

        public bool SandboxSnapshotRegisters(out byte[] registers, out string message)
        {
            registers = null;
            message = "";
            if (!Detected)
                Refresh();
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }
            if (!AcquireIsa(500))
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }
            try
            {
                byte[] snapshot = new byte[256];
                for (int i = 0; i < 256; i++)
                    snapshot[i] = ReadByteDirect((byte)i);
                registers = snapshot;
                message = "256 live F718XX registers captured.";
                return true;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
            }
        }

        public bool RestoreSandboxRegisters(out string message)
        {
            message = "";
            if (_sandboxOriginalRegisters.Count == 0)
            {
                message = "Sandbox session has no modified registers.";
                return true;
            }
            if (!WriteBridgeReady && !TryAttachWriteBridge())
            {
                message = WriteBridgeStatus;
                return false;
            }
            if (!AcquireIsa(500))
            {
                message = "Could not acquire LibreHardwareMonitor ISA mutex.";
                return false;
            }

            var lines = new List<string>();
            bool all = true;
            try
            {
                // Restore in reverse register order so mode/control registers can be restored after duty bytes
                // when a recipe intentionally touched both.
                foreach (KeyValuePair<byte, byte> pair in _sandboxOriginalRegisters.OrderByDescending(p => p.Key).ToList())
                {
                    WriteByteDirect(pair.Key, pair.Value);
                    byte rb = ReadByteDirect(pair.Key);
                    bool ok = rb == pair.Value;
                    all &= ok;
                    lines.Add($"CR{pair.Key:X2}: restore 0x{pair.Value:X2} · readback 0x{rb:X2} · {(ok ? "OK" : "REVIEW")}");
                }
                if (all)
                    _sandboxOriginalRegisters.Clear();
                message = string.Join(Environment.NewLine, lines);
                return all;
            }
            catch (Exception ex)
            {
                message = ex.GetBaseException().Message;
                return false;
            }
            finally
            {
                ReleaseIsa();
                RefreshDirectTelemetry();
            }
        }

        private static string ModeText(int mode)
        {
            return mode switch
            {
                0 => "AUTO RPM",
                1 => "AUTO DUTY",
                2 => "MANUAL RPM",
                3 => "MANUAL DUTY",
                _ => "--"
            };
        }

        private string Register(byte address)
        {
            return _registers[address].HasValue ? $"0x{_registers[address].Value:X2}" : "--";
        }

        public string StatusText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON Fintek Probe + Experimental Control ===");
            sb.AppendLine("Uses the same stable v3.10.1 LibreHardwareMonitor/PawnIO instance.");
            sb.AppendLine("Fan Center is unchanged. Writes are limited to F71869A/F71811 FAN1..FAN3.");
            sb.AppendLine();
            sb.AppendLine($"Detected: {Detected}");
            sb.AppendLine($"Chip: {ChipName}");
            sb.AppendLine($"HWM base reported by LHM: {BaseAddress}");
            sb.AppendLine($"Write bridge: {WriteBridgeStatus}");
            sb.AppendLine($"Last refresh: {LastRefresh:yyyy-MM-dd HH:mm:ss}");
            if (!string.IsNullOrWhiteSpace(LastError)) sb.AppendLine("Status: " + LastError);
            sb.AppendLine();

            if (!Detected) return sb.ToString();

            sb.AppendLine("Fan channels:");
            sb.AppendLine("Fan | Logical label      | RPM native | LHM RPM | Duty now | PWM reg | Mode        | VYRON override");
            foreach (FanProbe f in _fans)
            {
                string native = f.DecodedRpm.HasValue ? f.DecodedRpm.Value.ToString("0.0", CultureInfo.InvariantCulture) : "--";
                string lhm = f.LhmRpm.HasValue ? f.LhmRpm.Value.ToString("0.0", CultureInfo.InvariantCulture) : "--";
                string duty = f.DutyPercent.HasValue ? f.DutyPercent.Value.ToString("0.0", CultureInfo.InvariantCulture) + "%" : "--";
                string pwm = f.PwmControlByte.HasValue ? $"0x{f.PwmControlByte.Value:X2}" : "--";
                sb.AppendLine($" {f.Index + 1}  | {f.LogicalName,-18} | {native,10} | {lhm,7} | {duty,8} | {pwm,7} | {f.ModeText,-11} | {(f.Modified ? "ACTIVE" : "--")}");
            }

            sb.AppendLine();
            sb.AppendLine("Register reference:");
            sb.AppendLine("  FAN1: tach A0/A1 · duty A3 · current duty 2D · CR96 bits 1:0");
            sb.AppendLine("  FAN2: tach B0/B1 · duty B3 · current duty 2E · CR96 bits 3:2");
            sb.AppendLine("  FAN3: tach C0/C1 · duty C3 · current duty 2F · CR96 bits 5:4");
            sb.AppendLine($"  CR96 report snapshot = {Register(0x96)}");
            sb.AppendLine();
            sb.AppendLine("The board has CPUFAN1/SYSFAN1/SYSFAN2 headers, but raw FAN1/FAN2/FAN3 to connector mapping is treated as provisional until physically confirmed.");
            return sb.ToString();
        }

        public string RawRegisterText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(StatusText());
            if (!Detected) return sb.ToString();
            sb.AppendLine();
            sb.AppendLine("Raw F718XX register dump decoded from the LHM report:");
            sb.AppendLine("      00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F");
            for (int row = 0; row < 0x100; row += 0x10)
            {
                sb.Append($" {row:X2}  ");
                for (int col = 0; col < 16; col++)
                {
                    byte? v = _registers[row + col];
                    sb.Append(v.HasValue ? $" {v.Value:X2}" : " --");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
