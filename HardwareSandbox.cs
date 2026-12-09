using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace GPUControlLab
{
    internal sealed class HardwareSandboxEngine : IDisposable
    {
        private readonly FintekReadProbeBackend _fintek;
        private readonly AuraSmbusBackend _aura;
        private readonly AcpiEcBackend _ec;
        private readonly BoardInfoBackend _board;
        private byte[] _baseline;
        private Dictionary<ushort, byte> _auraBaseline;

        public SandboxRecipe Recipe { get; private set; }
        public string RecipePath { get; private set; } = "";
        public string LastMessage { get; private set; } = "No recipe loaded.";
        public DateTime LastLoad { get; private set; }
        public DateTime LastSnapshot { get; private set; }
        public byte[] LastRegisters { get; private set; }
        public Dictionary<ushort, byte> LastAuraRegisters { get; private set; }

        public bool IsFintekProvider => string.Equals(Recipe?.Provider, "fintek-f718xx", StringComparison.OrdinalIgnoreCase);
        public bool IsAuraProvider => string.Equals(Recipe?.Provider, "asus-aura-smbus", StringComparison.OrdinalIgnoreCase);
        public bool IsEcProvider => string.Equals(Recipe?.Provider, "acpi-ec", StringComparison.OrdinalIgnoreCase);

        public HardwareSandboxEngine(FintekReadProbeBackend fintek, AuraSmbusBackend aura, AcpiEcBackend ec, BoardInfoBackend board)
        {
            _fintek = fintek;
            _aura = aura;
            _ec = ec;
            _board = board;
        }

        public bool LoadRecipe(string path, out string message)
        {
            message = "";
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    AllowTrailingCommas = true,
                    ReadCommentHandling = JsonCommentHandling.Skip
                };
                SandboxRecipe recipe = JsonSerializer.Deserialize<SandboxRecipe>(json, options);
                if (recipe == null)
                {
                    message = "Recipe JSON is empty or invalid.";
                    return false;
                }
                if (recipe.SchemaVersion != 1)
                {
                    message = $"Unsupported sandbox schemaVersion {recipe.SchemaVersion}; expected 1.";
                    return false;
                }

                bool fintekProvider = string.Equals(recipe.Provider, "fintek-f718xx", StringComparison.OrdinalIgnoreCase);
                bool auraProvider = string.Equals(recipe.Provider, "asus-aura-smbus", StringComparison.OrdinalIgnoreCase);
                bool ecProvider = string.Equals(recipe.Provider, "acpi-ec", StringComparison.OrdinalIgnoreCase);
                if (!fintekProvider && !auraProvider && !ecProvider)
                {
                    message = $"Provider '{recipe.Provider}' is not implemented in Sandbox E1. Supported: fintek-f718xx, asus-aura-smbus, acpi-ec.";
                    return false;
                }

                recipe.Target ??= new SandboxTargetRecipe();
                recipe.Channels ??= new List<SandboxChannelRecipe>();
                recipe.RgbControls ??= new List<SandboxRgbRecipe>();
                recipe.AllowedWriteRegisters ??= new List<string>();
                recipe.AllowedWriteRanges ??= new List<SandboxRangeRecipe>();
                recipe.WatchRanges ??= new List<SandboxRangeRecipe>();
                recipe.Target.BoardContains ??= new List<string>();
                recipe.Target.SuperIoContains ??= new List<string>();
                recipe.Target.AuraDeviceContains ??= new List<string>();
                recipe.Target.SmbusPorts ??= new List<int>();
                recipe.Target.SmbusAddresses ??= new List<string>();

                foreach (string reg in recipe.AllowedWriteRegisters)
                    ParseUShort(reg, "allowedWriteRegisters");
                foreach (SandboxRangeRecipe range in recipe.AllowedWriteRanges)
                    ValidateRange(range, "allowedWriteRanges");
                foreach (SandboxRangeRecipe range in recipe.WatchRanges)
                    ValidateRange(range, "watchRanges");

                if (fintekProvider)
                {
                    foreach (SandboxChannelRecipe channel in recipe.Channels)
                        ValidateChannel(channel);
                }
                else if (auraProvider)
                {
                    foreach (string address in recipe.Target.SmbusAddresses)
                    {
                        ushort parsed = ParseUShort(address, "target.smbusAddresses");
                        if (parsed > 0x7F) throw new FormatException($"SMBus address '{address}' exceeds 7-bit range.");
                    }
                    foreach (int port in recipe.Target.SmbusPorts)
                        if (port < 0 || port > 4) throw new FormatException($"PIIX4 port {port} is outside 0..4.");
                    foreach (SandboxRgbRecipe rgb in recipe.RgbControls)
                        ValidateRgb(rgb);
                }
                else if (ecProvider)
                {
                    // Generic EC writes are intentionally stricter than read-only dumps. A write
                    // recipe must be tied to at least one board/system identifier and still use
                    // the normal exact-register/range allowlist.
                    if (recipe.WriteEnabled && recipe.Target.BoardContains.Count == 0)
                        throw new InvalidOperationException("acpi-ec write recipes require target.boardContains; generic unrestricted EC writes are blocked.");
                    if (recipe.Channels.Count > 0 || recipe.RgbControls.Count > 0)
                        throw new InvalidOperationException("acpi-ec E1 uses RAW register controls only; channels/rgbControls are not supported yet.");
                    foreach (string reg in recipe.AllowedWriteRegisters)
                        if (ParseUShort(reg, "allowedWriteRegisters") > 0xFF) throw new FormatException("ACPI EC register addresses must be 0x00..0xFF.");
                    foreach (SandboxRangeRecipe range in recipe.AllowedWriteRanges)
                        if (ParseUShort(range.End, "allowedWriteRanges.end") > 0xFF) throw new FormatException("ACPI EC write ranges must end at 0xFF or below.");
                }

                Recipe = recipe;
                RecipePath = Path.GetFullPath(path);
                LastLoad = DateTime.Now;
                _baseline = null;
                _auraBaseline = null;
                LastRegisters = null;
                LastAuraRegisters = null;
                LastMessage = $"Recipe loaded: {recipe.Name}";
                message = LastMessage;
                return true;
            }
            catch (Exception ex)
            {
                LastMessage = ex.GetBaseException().Message;
                message = LastMessage;
                return false;
            }
        }

        public bool Reload(out string message)
        {
            if (string.IsNullOrWhiteSpace(RecipePath) || !File.Exists(RecipePath))
            {
                message = "No existing recipe file to reload.";
                return false;
            }
            return LoadRecipe(RecipePath, out message);
        }

        public bool RefreshTarget(out string message)
        {
            _board.Refresh();
            if (Recipe == null)
            {
                message = "No recipe loaded.";
                return false;
            }

            if (IsFintekProvider)
            {
                bool fintek = _fintek.Refresh();
                if (!fintek)
                {
                    message = "Fintek target unavailable: " + _fintek.LastError;
                    return false;
                }
                return TargetMatches(out message);
            }

            if (IsAuraProvider)
            {
                byte[] addresses = Recipe.Target.SmbusAddresses.Count == 0
                    ? new byte[] { 0x40, 0x4E, 0x4F }
                    : Recipe.Target.SmbusAddresses.Select(v => (byte)ParseUShort(v, "target.smbusAddresses")).ToArray();
                int[] ports = Recipe.Target.SmbusPorts.Count == 0
                    ? new[] { 1, 0, 2 }
                    : Recipe.Target.SmbusPorts.ToArray();
                if (!_aura.Detect(ports, addresses, Recipe.Target.AuraDeviceContains, out message))
                    return false;
                return TargetMatches(out message);
            }

            if (IsEcProvider)
            {
                if (!_ec.ModuleLoaded)
                {
                    message = "Generic ACPI EC PawnIO module is unavailable: " + _ec.LastError;
                    return false;
                }
                return TargetMatches(out message);
            }

            message = "Unsupported provider.";
            return false;
        }

        public bool TargetMatches(out string message)
        {
            message = "";
            if (Recipe == null)
            {
                message = "No recipe loaded.";
                return false;
            }

            string boardText = string.Join(" ", new[]
            {
                _board.BaseBoardManufacturer,
                _board.BaseBoardProduct,
                _board.BaseBoardVersion,
                _board.SystemManufacturer,
                _board.SystemProductName
            }.Where(v => !string.IsNullOrWhiteSpace(v)));
            bool boardOk = MatchesAnyRequired(boardText, Recipe.Target?.BoardContains);

            if (IsFintekProvider)
            {
                if (!_fintek.Detected)
                {
                    message = "Fintek target is not detected.";
                    return false;
                }
                string chipText = _fintek.ChipName ?? "";
                bool chipOk = MatchesAnyRequired(chipText, Recipe.Target?.SuperIoContains);
                if (!boardOk || !chipOk)
                {
                    message = $"TARGET MISMATCH · board='{boardText}' · superIO='{chipText}'";
                    return false;
                }
                message = $"TARGET OK · {_board.BaseBoardProduct} · {_fintek.ChipName}";
                return true;
            }

            if (IsAuraProvider)
            {
                if (!_aura.Detected)
                {
                    message = "Aura target is not detected.";
                    return false;
                }
                bool auraOk = MatchesAnyRequired(_aura.DeviceName ?? "", Recipe.Target?.AuraDeviceContains);
                if (!boardOk || !auraOk)
                {
                    message = $"TARGET MISMATCH · board='{boardText}' · Aura='{_aura.DeviceName}'";
                    return false;
                }
                message = $"TARGET OK · {_board.BaseBoardProduct} · {_aura.DeviceName} · P{_aura.Port}/0x{_aura.Address:X2}";
                return true;
            }

            if (IsEcProvider)
            {
                if (!_ec.ModuleLoaded)
                {
                    message = "Generic ACPI EC module is unavailable: " + _ec.LastError;
                    return false;
                }
                if (!boardOk)
                {
                    message = $"TARGET MISMATCH · board='{boardText}' · provider=acpi-ec";
                    return false;
                }
                message = $"TARGET OK · {_board.SystemManufacturer} {_board.SystemProductName} · generic ACPI EC";
                return true;
            }

            message = "Unsupported provider.";
            return false;
        }

        private static bool MatchesAnyRequired(string actual, List<string> candidates)
        {
            if (candidates == null || candidates.Count == 0) return true;
            return candidates.Any(c => !string.IsNullOrWhiteSpace(c) && actual.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public bool CaptureTelemetry(out string message)
        {
            if (IsAuraProvider || IsEcProvider) return CaptureLive(out message);

            message = "";
            if (!TargetMatches(out string target))
            {
                message = target;
                return false;
            }
            if (LastRegisters == null) return CaptureLive(out message);

            var addresses = new HashSet<byte>();
            foreach (SandboxChannelRecipe channel in Recipe.Channels)
            {
                addresses.Add(ParseByte(channel.TachHigh, "tachHigh"));
                addresses.Add(ParseByte(channel.TachLow, "tachLow"));
                addresses.Add(ParseByte(channel.PwmWrite, "pwmWrite"));
                addresses.Add(ParseByte(channel.DutyRead, "dutyRead"));
                addresses.Add(ParseByte(channel.ModeRegister, "modeRegister"));
            }

            if (!_fintek.SandboxReadRegisters(addresses, out Dictionary<byte, byte> values, out string readMessage))
            {
                message = readMessage;
                return false;
            }
            foreach (KeyValuePair<byte, byte> pair in values) LastRegisters[pair.Key] = pair.Value;
            LastSnapshot = DateTime.Now;
            LastMessage = target + " · " + readMessage;
            message = LastMessage;
            return true;
        }

        public bool CaptureLive(out string message)
        {
            message = "";
            if (!TargetMatches(out string target))
            {
                message = target;
                return false;
            }

            if (IsFintekProvider)
            {
                if (!_fintek.SandboxSnapshotRegisters(out byte[] registers, out string snapshotMessage))
                {
                    message = snapshotMessage;
                    return false;
                }
                LastRegisters = registers;
                LastSnapshot = DateTime.Now;
                LastMessage = target + " · " + snapshotMessage;
                message = LastMessage;
                return true;
            }

            if (IsAuraProvider)
            {
                HashSet<ushort> registers = BuildAuraWatchSet();
                if (!_aura.ReadRegisters(registers, out Dictionary<ushort, byte> values, out string readMessage))
                {
                    message = readMessage;
                    return false;
                }
                LastAuraRegisters = values;
                LastSnapshot = DateTime.Now;
                LastMessage = target + " · " + readMessage;
                message = LastMessage;
                return true;
            }

            if (IsEcProvider)
            {
                if (!_ec.Snapshot(out byte[] registers, out string snapshotMessage))
                {
                    message = snapshotMessage;
                    return false;
                }
                LastRegisters = registers;
                LastSnapshot = DateTime.Now;
                LastMessage = target + " · " + snapshotMessage;
                message = LastMessage;
                return true;
            }

            message = "Unsupported provider.";
            return false;
        }

        private HashSet<ushort> BuildAuraWatchSet()
        {
            var registers = new HashSet<ushort>();
            foreach (SandboxRangeRecipe range in Recipe.WatchRanges)
            {
                ushort start = ParseUShort(range.Start, "watchRanges.start");
                ushort end = ParseUShort(range.End, "watchRanges.end");
                int count = end - start + 1;
                if (count > 512) throw new InvalidOperationException($"Watch range '{range.Label}' exceeds 512 registers.");
                for (uint reg = start; reg <= end; reg++) registers.Add((ushort)reg);
            }
            foreach (SandboxRgbRecipe rgb in Recipe.RgbControls)
            {
                registers.Add(ParseUShort(rgb.ModeRegister, rgb.Name + ".modeRegister"));
                registers.Add(ParseUShort(rgb.SpeedRegister, rgb.Name + ".speedRegister"));
                registers.Add(ParseUShort(rgb.DirectionRegister, rgb.Name + ".directionRegister"));
                ushort effect = ParseUShort(rgb.EffectRegister, rgb.Name + ".effectRegister");
                registers.Add(effect);
                registers.Add((ushort)(effect + 1));
                registers.Add((ushort)(effect + 2));
            }
            return registers;
        }

        public bool CaptureBaseline(out string message)
        {
            if (!CaptureLive(out message)) return false;
            if (IsFintekProvider || IsEcProvider)
                _baseline = (byte[])LastRegisters.Clone();
            else if (IsAuraProvider)
                _auraBaseline = new Dictionary<ushort, byte>(LastAuraRegisters);
            message = "Baseline captured · " + message;
            return true;
        }

        public bool HasBaseline => IsAuraProvider ? _auraBaseline != null : _baseline != null;

        public IReadOnlyList<SandboxChannelState> ReadChannelStates()
        {
            var result = new List<SandboxChannelState>();
            if (!IsFintekProvider || Recipe == null || LastRegisters == null) return result;

            foreach (SandboxChannelRecipe channel in Recipe.Channels)
            {
                byte tachHigh = ParseByte(channel.TachHigh, "tachHigh");
                byte tachLow = ParseByte(channel.TachLow, "tachLow");
                byte dutyRead = ParseByte(channel.DutyRead, "dutyRead");
                byte pwmWrite = ParseByte(channel.PwmWrite, "pwmWrite");
                byte modeReg = ParseByte(channel.ModeRegister, "modeRegister");
                byte modeMask = ParseByte(channel.ModeMask, "modeMask");

                ushort raw = (ushort)((LastRegisters[tachHigh] << 8) | LastRegisters[tachLow]);
                double rpm = raw > 0 && raw < channel.TachStoppedRaw ? channel.TachClock / raw : 0.0;
                double duty = LastRegisters[dutyRead] * 100.0 / 255.0;
                byte masked = (byte)(LastRegisters[modeReg] & modeMask);
                int shift = LowestBit(modeMask);
                int mode = shift >= 0 ? masked >> shift : 0;

                result.Add(new SandboxChannelState
                {
                    Name = channel.Name,
                    Rpm = rpm,
                    DutyPercent = duty,
                    RawCounter = raw,
                    PwmByte = LastRegisters[pwmWrite],
                    Mode = mode,
                    ModeText = ModeText(mode)
                });
            }
            return result;
        }

        public IReadOnlyList<SandboxRgbState> ReadRgbStates()
        {
            var result = new List<SandboxRgbState>();
            if (!IsAuraProvider || Recipe == null || LastAuraRegisters == null) return result;

            foreach (SandboxRgbRecipe rgb in Recipe.RgbControls)
            {
                ushort effect = ParseUShort(rgb.EffectRegister, rgb.Name + ".effectRegister");
                ushort modeReg = ParseUShort(rgb.ModeRegister, rgb.Name + ".modeRegister");
                ushort speedReg = ParseUShort(rgb.SpeedRegister, rgb.Name + ".speedRegister");
                ushort dirReg = ParseUShort(rgb.DirectionRegister, rgb.Name + ".directionRegister");
                byte red = GetAuraValue(effect);
                byte blue = GetAuraValue((ushort)(effect + 1));
                byte green = GetAuraValue((ushort)(effect + 2));
                byte mode = GetAuraValue(modeReg);
                result.Add(new SandboxRgbState
                {
                    Name = rgb.Name,
                    Red = red,
                    Green = green,
                    Blue = blue,
                    Mode = mode,
                    ModeName = rgb.Modes.FirstOrDefault(m => m.Value == mode)?.Name ?? $"Mode {mode}",
                    Speed = GetAuraValue(speedReg),
                    Direction = GetAuraValue(dirReg),
                    LedCount = _aura.LedCount,
                    DeviceName = _aura.DeviceName
                });
            }
            return result;
        }

        private byte GetAuraValue(ushort register)
        {
            return LastAuraRegisters != null && LastAuraRegisters.TryGetValue(register, out byte value) ? value : (byte)0;
        }

        public bool ApplyChannelPercent(int channelIndex, int percent, out string message)
        {
            message = "";
            if (!IsFintekProvider)
            {
                message = "Current recipe is not a Fintek fan recipe.";
                return false;
            }
            if (!CanWrite(out message)) return false;
            if (channelIndex < 0 || channelIndex >= Recipe.Channels.Count)
            {
                message = "Sandbox channel index is out of range.";
                return false;
            }
            percent = Math.Clamp(percent, 0, 100);
            SandboxChannelRecipe channel = Recipe.Channels[channelIndex];
            byte pwmReg = ParseByte(channel.PwmWrite, "pwmWrite");
            byte modeReg = ParseByte(channel.ModeRegister, "modeRegister");
            byte modeMask = ParseByte(channel.ModeMask, "modeMask");
            byte manualMode = ParseByte(channel.ManualMode, "manualMode");
            if (!IsWriteAllowed(pwmReg) || !IsWriteAllowed(modeReg))
            {
                message = $"Recipe does not allow write to CR{modeReg:X2}/CR{pwmReg:X2}.";
                return false;
            }

            if (!_fintek.SandboxWriteMasked(modeReg, modeMask, manualMode, out byte modeRb, out string modeMsg))
            {
                message = modeMsg;
                return false;
            }
            byte duty = (byte)Math.Clamp((int)Math.Round(percent * 255.0 / 100.0), 0, 255);
            bool ok = _fintek.SandboxWriteRegister(pwmReg, duty, out byte pwmRb, out string pwmMsg);
            CaptureLive(out string liveMsg);
            message = $"{channel.Name}: {percent}% · {modeMsg} · {pwmMsg} · {liveMsg}";
            return ok && (modeRb & modeMask) == (manualMode & modeMask) && pwmRb == duty;
        }

        public bool ApplyRgbControl(int controlIndex, byte red, byte green, byte blue, byte mode, out string message)
        {
            message = "";
            if (!IsAuraProvider)
            {
                message = "Current recipe is not an ASUS Aura recipe.";
                return false;
            }
            if (!CanWrite(out message)) return false;
            if (controlIndex < 0 || controlIndex >= Recipe.RgbControls.Count)
            {
                message = "Sandbox RGB control index is out of range.";
                return false;
            }

            SandboxRgbRecipe rgb = Recipe.RgbControls[controlIndex];
            ushort effect = ParseUShort(rgb.EffectRegister, rgb.Name + ".effectRegister");
            ushort modeReg = ParseUShort(rgb.ModeRegister, rgb.Name + ".modeRegister");
            ushort speedReg = ParseUShort(rgb.SpeedRegister, rgb.Name + ".speedRegister");
            ushort dirReg = ParseUShort(rgb.DirectionRegister, rgb.Name + ".directionRegister");
            ushort applyReg = ParseUShort(rgb.ApplyRegister, rgb.Name + ".applyRegister");
            int ledCount = Math.Min(_aura.LedCount, Math.Clamp(rgb.MaxLeds, 1, 10));
            if (ledCount <= 0)
            {
                message = "Aura LED/channel count is not validated; write blocked.";
                return false;
            }

            if (!IsWriteAllowed(modeReg) || !IsWriteAllowed(speedReg) || !IsWriteAllowed(dirReg) || !IsWriteAllowed(applyReg))
            {
                message = "Recipe does not authorize one or more Aura mode/apply registers.";
                return false;
            }
            for (int i = 0; i < ledCount * 3; i++)
            {
                if (!IsWriteAllowed((ushort)(effect + i)))
                {
                    message = $"Recipe does not authorize Aura effect register 0x{effect + i:X4}.";
                    return false;
                }
            }

            if (rgb.Modes.Count > 0 && !rgb.Modes.Any(m => m.Value == mode))
            {
                message = $"Aura mode {mode} is not listed in this recipe.";
                return false;
            }

            bool ok = _aura.ApplyEffect(effect, modeReg, speedReg, dirReg, applyReg, ledCount, mode, red, green, blue, out message);
            CaptureLive(out string _);
            return ok;
        }

        public bool ReadRegister(ushort address, out byte value, out string message)
        {
            value = 0;
            if (!TargetMatches(out message)) return false;
            if (IsFintekProvider)
            {
                if (address > 0xFF)
                {
                    message = "Fintek register address must be 0x00..0xFF.";
                    return false;
                }
                return _fintek.SandboxReadRegister((byte)address, out value, out message);
            }
            if (IsAuraProvider) return _aura.ReadRegister(address, out value, out message);
            if (IsEcProvider)
            {
                if (address > 0xFF)
                {
                    message = "ACPI EC register address must be 0x00..0xFF.";
                    return false;
                }
                return _ec.ReadRegister((byte)address, out value, out message);
            }
            message = "Unsupported provider.";
            return false;
        }

        public bool WriteRegister(ushort address, byte value, out byte readback, out string message)
        {
            readback = 0;
            if (!CanWrite(out message)) return false;
            if (!IsWriteAllowed(address))
            {
                message = $"Register 0x{address:X4} is not in this recipe's write allowlist.";
                return false;
            }

            if (IsFintekProvider)
            {
                if (address > 0xFF)
                {
                    message = "Fintek register address must be 0x00..0xFF.";
                    return false;
                }
                bool ok = _fintek.SandboxWriteRegister((byte)address, value, out readback, out message);
                CaptureLive(out string _);
                return ok;
            }
            if (IsAuraProvider)
            {
                // RAW Aura writes are volatile by policy; the original byte is backed up.
                bool ok = _aura.WriteRegister(address, value, true, out readback, out message);
                CaptureLive(out string _);
                return ok;
            }
            if (IsEcProvider)
            {
                if (address > 0xFF)
                {
                    message = "ACPI EC register address must be 0x00..0xFF.";
                    return false;
                }
                bool ok = _ec.WriteRegister((byte)address, value, out readback, out message);
                CaptureLive(out string _);
                return ok;
            }
            message = "Unsupported provider.";
            return false;
        }

        public bool RestoreSession(out string message)
        {
            if (Recipe == null)
            {
                message = "No recipe loaded; nothing to restore.";
                return true;
            }
            if (IsFintekProvider)
            {
                bool ok = _fintek.RestoreSandboxRegisters(out message);
                CaptureLive(out string _);
                return ok;
            }
            if (IsAuraProvider)
            {
                ushort applyReg = Recipe.RgbControls.Count > 0
                    ? ParseUShort(Recipe.RgbControls[0].ApplyRegister, "rgb.applyRegister")
                    : (ushort)0x80A0;
                bool ok = _aura.RestoreSession(applyReg, out message);
                CaptureLive(out string _);
                return ok;
            }
            if (IsEcProvider)
            {
                bool ok = _ec.RestoreSession(out message);
                CaptureLive(out string _);
                return ok;
            }
            message = "Unsupported provider.";
            return false;
        }

        public bool CanWrite(out string message)
        {
            message = "";
            if (Recipe == null)
            {
                message = "No recipe loaded.";
                return false;
            }
            if (!Recipe.WriteEnabled)
            {
                message = "Recipe is READ-ONLY (writeEnabled=false).";
                return false;
            }
            if (!TargetMatches(out message)) return false;

            if (IsFintekProvider)
            {
                if (!_fintek.WriteBridgeReady)
                {
                    message = _fintek.WriteBridgeStatus;
                    return false;
                }
                message = "WRITE READY";
                return true;
            }
            if (IsAuraProvider)
            {
                if (!_aura.ModuleLoaded)
                {
                    message = "PawnIO PIIX4 module is unavailable.";
                    return false;
                }
                if (Recipe.RgbControls.Count > 0 && _aura.LedCount <= 0)
                {
                    message = "Aura device detected, but LED/channel count is not validated.";
                    return false;
                }
                message = "AURA WRITE READY · volatile only · no flash SAVE";
                return true;
            }
            if (IsEcProvider)
            {
                if (!_ec.ModuleLoaded)
                {
                    message = "Generic ACPI EC PawnIO module is unavailable.";
                    return false;
                }
                if (Recipe.Target.BoardContains == null || Recipe.Target.BoardContains.Count == 0)
                {
                    message = "ACPI EC writes require a board-gated recipe.";
                    return false;
                }
                message = "ACPI EC WRITE READY · EXPERIMENTAL · board target + explicit allowlist required";
                return true;
            }
            message = "Unsupported provider.";
            return false;
        }

        public bool IsWriteAllowed(ushort address)
        {
            if (Recipe == null) return false;
            foreach (string item in Recipe.AllowedWriteRegisters ?? new List<string>())
                if (ParseUShort(item, "allowedWriteRegisters") == address) return true;
            foreach (SandboxRangeRecipe range in Recipe.AllowedWriteRanges ?? new List<SandboxRangeRecipe>())
            {
                ushort start = ParseUShort(range.Start, "allowedWriteRanges.start");
                ushort end = ParseUShort(range.End, "allowedWriteRanges.end");
                if (address >= start && address <= end) return true;
            }
            return false;
        }

        public string SummaryText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON HARDWARE SANDBOX ===");
            sb.AppendLine("Recipe-driven test environment. Fan Center and stable fan backends are not modified by recipe files.");
            sb.AppendLine();
            if (Recipe == null)
            {
                sb.AppendLine("Recipe: --");
                sb.AppendLine("Use 'Cargar receta' and select a .gpulab.json file.");
                return sb.ToString();
            }

            sb.AppendLine($"Recipe: {Recipe.Name}");
            sb.AppendLine($"File: {RecipePath}");
            sb.AppendLine($"Provider: {Recipe.Provider}");
            sb.AppendLine($"Write enabled by recipe: {Recipe.WriteEnabled}");
            int modified = IsAuraProvider ? _aura.ModifiedRegisterCount : (IsEcProvider ? _ec.ModifiedRegisterCount : _fintek.SandboxModifiedRegisterCount);
            sb.AppendLine($"Modified registers this sandbox session: {modified}");
            if (!string.IsNullOrWhiteSpace(Recipe.Description)) sb.AppendLine("Description: " + Recipe.Description);
            TargetMatches(out string target);
            sb.AppendLine("Target: " + target);
            sb.AppendLine($"Last load: {LastLoad:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Last live snapshot: {((IsAuraProvider ? LastAuraRegisters == null : LastRegisters == null) ? "--" : LastSnapshot.ToString("yyyy-MM-dd HH:mm:ss"))}");

            if (IsFintekProvider && LastRegisters != null)
            {
                sb.AppendLine();
                sb.AppendLine("Channels:");
                foreach (SandboxChannelState state in ReadChannelStates())
                    sb.AppendLine($"  {state.Name,-20} {state.Rpm,9:0.0} RPM · {state.DutyPercent,5:0.0}% · PWM=0x{state.PwmByte:X2} · {state.ModeText}");
            }
            else if (IsAuraProvider)
            {
                sb.AppendLine();
                sb.Append(_aura.StatusText());
                if (LastAuraRegisters != null)
                {
                    sb.AppendLine("RGB controls:");
                    foreach (SandboxRgbState state in ReadRgbStates())
                        sb.AppendLine($"  {state.Name}: {state.ModeName} · RGB({state.Red},{state.Green},{state.Blue}) · LEDs/channels {state.LedCount}");
                }
            }
            else if (IsEcProvider)
            {
                sb.AppendLine();
                sb.Append(_ec.StatusText());
                sb.AppendLine("E1 EC recipes expose RAW 00-FF only. Fan/thermal meanings are discovered through baseline/diff before any board profile is promoted to a native backend.");
            }

            sb.AppendLine();
            sb.AppendLine("Allowed exact writes:");
            sb.AppendLine(Recipe.AllowedWriteRegisters.Count == 0 ? "  none" : "  " + string.Join(", ", Recipe.AllowedWriteRegisters));
            if (Recipe.AllowedWriteRanges.Count > 0)
            {
                sb.AppendLine("Allowed write ranges:");
                foreach (SandboxRangeRecipe range in Recipe.AllowedWriteRanges)
                    sb.AppendLine($"  {range.Label}: {range.Start}..{range.End}");
            }
            sb.AppendLine();
            sb.AppendLine("Safety model: exact target match + recipe write allowlist + first-write backup + readback/session restore. Aura never issues flash SAVE (0xAA); ACPI EC write recipes require boardContains and 0xFF is blocked.");
            return sb.ToString();
        }

        public string RawHexText()
        {
            if (IsFintekProvider || IsEcProvider)
            {
                if (LastRegisters == null) return SummaryText() + Environment.NewLine + "No live dump captured.";
                return FormatHex(LastRegisters, IsEcProvider ? "LIVE ACPI EC 00-FF RAW HEX" : "LIVE F718XX RAW HEX");
            }
            if (IsAuraProvider)
            {
                if (LastAuraRegisters == null) return SummaryText() + Environment.NewLine + "No Aura watch dump captured.";
                return FormatAuraRanges(LastAuraRegisters, Recipe.WatchRanges, "LIVE ASUS AURA / ENE WATCH HEX");
            }
            return "No recipe/provider loaded.";
        }

        public string BaselineDiffText()
        {
            if (IsFintekProvider || IsEcProvider)
            {
                if (_baseline == null) return "No baseline captured. Click 'Capturar base' first.";
                if (LastRegisters == null) return "No live dump captured.";
                var sb = new StringBuilder();
                sb.AppendLine(IsEcProvider ? "=== ACPI EC SANDBOX BASELINE DIFF ===" : "=== SANDBOX BASELINE DIFF ===");
                sb.AppendLine("Register | Before | Now | Delta");
                int changes = 0;
                for (int i = 0; i < 256; i++)
                {
                    if (_baseline[i] == LastRegisters[i]) continue;
                    changes++;
                    int delta = (int)LastRegisters[i] - _baseline[i];
                    string prefix = IsEcProvider ? $"0x{i:X2}" : $"CR{i:X2}";
                    sb.AppendLine($"{prefix,-8} | 0x{_baseline[i]:X2}   | 0x{LastRegisters[i]:X2} | {delta.ToString("+0;-0;0", CultureInfo.InvariantCulture)}");
                }
                if (changes == 0) sb.AppendLine("No register changes detected.");
                sb.AppendLine();
                sb.AppendLine($"Changed registers: {changes}");
                return sb.ToString();
            }

            if (IsAuraProvider)
            {
                if (_auraBaseline == null) return "No baseline captured. Click 'Capturar base' first.";
                if (LastAuraRegisters == null) return "No live Aura dump captured.";
                var sb = new StringBuilder();
                sb.AppendLine("=== AURA SANDBOX BASELINE DIFF ===");
                sb.AppendLine("Register | Before | Now | Delta");
                int changes = 0;
                foreach (ushort reg in _auraBaseline.Keys.Union(LastAuraRegisters.Keys).Distinct().OrderBy(v => v))
                {
                    byte before = _auraBaseline.TryGetValue(reg, out byte b) ? b : (byte)0;
                    byte now = LastAuraRegisters.TryGetValue(reg, out byte n) ? n : (byte)0;
                    if (before == now) continue;
                    changes++;
                    int delta = now - before;
                    sb.AppendLine($"0x{reg:X4}   | 0x{before:X2}   | 0x{now:X2} | {delta.ToString("+0;-0;0", CultureInfo.InvariantCulture)}");
                }
                if (changes == 0) sb.AppendLine("No watched register changes detected.");
                sb.AppendLine();
                sb.AppendLine($"Changed registers: {changes}");
                return sb.ToString();
            }
            return "No recipe/provider loaded.";
        }

        public string FullDumpText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(SummaryText());
            sb.AppendLine();
            sb.AppendLine(RawHexText());
            if (HasBaseline)
            {
                sb.AppendLine();
                sb.AppendLine(BaselineDiffText());
            }
            return sb.ToString();
        }

        private static void ValidateChannel(SandboxChannelRecipe c)
        {
            if (string.IsNullOrWhiteSpace(c.Name)) throw new FormatException("A sandbox channel has no name.");
            ParseByte(c.TachHigh, c.Name + ".tachHigh");
            ParseByte(c.TachLow, c.Name + ".tachLow");
            ParseByte(c.PwmWrite, c.Name + ".pwmWrite");
            ParseByte(c.DutyRead, c.Name + ".dutyRead");
            ParseByte(c.ModeRegister, c.Name + ".modeRegister");
            ParseByte(c.ModeMask, c.Name + ".modeMask");
            ParseByte(c.ManualMode, c.Name + ".manualMode");
            if (c.TachClock <= 0) throw new FormatException(c.Name + ".tachClock must be > 0.");
            if (c.TachStoppedRaw <= 0 || c.TachStoppedRaw > 0xFFFF) throw new FormatException(c.Name + ".tachStoppedRaw is invalid.");
        }

        private static void ValidateRgb(SandboxRgbRecipe rgb)
        {
            if (string.IsNullOrWhiteSpace(rgb.Name)) throw new FormatException("An RGB control has no name.");
            ParseUShort(rgb.EffectRegister, rgb.Name + ".effectRegister");
            ParseUShort(rgb.ModeRegister, rgb.Name + ".modeRegister");
            ParseUShort(rgb.SpeedRegister, rgb.Name + ".speedRegister");
            ParseUShort(rgb.DirectionRegister, rgb.Name + ".directionRegister");
            ParseUShort(rgb.ApplyRegister, rgb.Name + ".applyRegister");
            if (rgb.MaxLeds < 1 || rgb.MaxLeds > 10) throw new FormatException(rgb.Name + ".maxLeds must be 1..10.");
            rgb.Modes ??= new List<SandboxAuraModeRecipe>();
            foreach (SandboxAuraModeRecipe mode in rgb.Modes)
                if (mode.Value < 0 || mode.Value > 255) throw new FormatException(rgb.Name + ".modes contains an invalid byte value.");
        }

        private static void ValidateRange(SandboxRangeRecipe range, string field)
        {
            ushort start = ParseUShort(range.Start, field + ".start");
            ushort end = ParseUShort(range.End, field + ".end");
            if (end < start) throw new FormatException($"Range {range.Label}: end is below start.");
        }

        internal static byte ParseByte(string text, string field)
        {
            ushort value = ParseUShort(text, field);
            if (value > 0xFF) throw new FormatException($"{field}='{text}' is not an 8-bit hexadecimal register/value.");
            return (byte)value;
        }

        internal static ushort ParseUShort(string text, string field)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new FormatException(field + " is empty.");
            string value = text.Trim();
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) value = value.Substring(2);
            if (ushort.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort result)) return result;
            throw new FormatException($"{field}='{text}' is not a 16-bit hexadecimal register/value.");
        }

        private static int LowestBit(byte mask)
        {
            if (mask == 0) return -1;
            for (int i = 0; i < 8; i++) if ((mask & (1 << i)) != 0) return i;
            return -1;
        }

        private static string ModeText(int mode)
        {
            return mode switch
            {
                0 => "AUTO RPM",
                1 => "AUTO DUTY",
                2 => "MANUAL RPM",
                3 => "MANUAL DUTY",
                _ => "MODE " + mode
            };
        }

        private static string FormatHex(byte[] registers, string title)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== " + title + " ===");
            sb.AppendLine("      00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F");
            for (int row = 0; row < 0x100; row += 0x10)
            {
                sb.Append($" {row:X2}  ");
                for (int col = 0; col < 16; col++) sb.Append($" {registers[row + col]:X2}");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private static string FormatAuraRanges(Dictionary<ushort, byte> values, List<SandboxRangeRecipe> ranges, string title)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== " + title + " ===");
            foreach (SandboxRangeRecipe range in ranges)
            {
                ushort start = ParseUShort(range.Start, "watchRanges.start");
                ushort end = ParseUShort(range.End, "watchRanges.end");
                sb.AppendLine();
                sb.AppendLine($"[{range.Label}] 0x{start:X4}..0x{end:X4}");
                for (uint row = start; row <= end; row += 16)
                {
                    uint rowEnd = Math.Min((uint)end, row + 15);
                    sb.Append($"  0x{row:X4}: ");
                    for (uint reg = row; reg <= rowEnd; reg++)
                    {
                        byte value = values.TryGetValue((ushort)reg, out byte v) ? v : (byte)0;
                        sb.Append($"{value:X2} ");
                    }
                    sb.AppendLine();
                    if (row > 0xFFF0) break;
                }
            }
            return sb.ToString();
        }

        public void Dispose()
        {
            try { RestoreSession(out string _); } catch { }
            try { _aura.Dispose(); } catch { }
        }
    }

    internal sealed class SandboxRecipe
    {
        public int SchemaVersion { get; set; } = 1;
        public string Name { get; set; } = "Unnamed recipe";
        public string Description { get; set; } = "";
        public string Provider { get; set; } = "fintek-f718xx";
        public bool WriteEnabled { get; set; } = false;
        public int PollMs { get; set; } = 1000;
        public SandboxTargetRecipe Target { get; set; } = new SandboxTargetRecipe();
        public List<string> AllowedWriteRegisters { get; set; } = new List<string>();
        public List<SandboxRangeRecipe> AllowedWriteRanges { get; set; } = new List<SandboxRangeRecipe>();
        public List<SandboxChannelRecipe> Channels { get; set; } = new List<SandboxChannelRecipe>();
        public List<SandboxRgbRecipe> RgbControls { get; set; } = new List<SandboxRgbRecipe>();
        public List<SandboxRangeRecipe> WatchRanges { get; set; } = new List<SandboxRangeRecipe>();
    }

    internal sealed class SandboxTargetRecipe
    {
        public List<string> BoardContains { get; set; } = new List<string>();
        public List<string> SuperIoContains { get; set; } = new List<string>();
        public List<string> AuraDeviceContains { get; set; } = new List<string>();
        public List<int> SmbusPorts { get; set; } = new List<int>();
        public List<string> SmbusAddresses { get; set; } = new List<string>();
    }

    internal sealed class SandboxChannelRecipe
    {
        public string Name { get; set; } = "Channel";
        public string TachHigh { get; set; } = "0xA0";
        public string TachLow { get; set; } = "0xA1";
        public string PwmWrite { get; set; } = "0xA3";
        public string DutyRead { get; set; } = "0x2D";
        public string ModeRegister { get; set; } = "0x96";
        public string ModeMask { get; set; } = "0x03";
        public string ManualMode { get; set; } = "0x03";
        public double TachClock { get; set; } = 1500000.0;
        public int TachStoppedRaw { get; set; } = 4095;
    }

    internal sealed class SandboxRgbRecipe
    {
        public string Name { get; set; } = "RGB control";
        public string EffectRegister { get; set; } = "0x8160";
        public string ModeRegister { get; set; } = "0x8021";
        public string SpeedRegister { get; set; } = "0x8022";
        public string DirectionRegister { get; set; } = "0x8023";
        public string ApplyRegister { get; set; } = "0x80A0";
        public int MaxLeds { get; set; } = 10;
        public List<SandboxAuraModeRecipe> Modes { get; set; } = new List<SandboxAuraModeRecipe>();
    }

    internal sealed class SandboxAuraModeRecipe
    {
        public string Name { get; set; } = "Mode";
        public int Value { get; set; }
        public override string ToString() => Name;
    }

    internal sealed class SandboxRangeRecipe
    {
        public string Label { get; set; } = "Range";
        public string Start { get; set; } = "0x00";
        public string End { get; set; } = "0x0F";
    }

    internal sealed class SandboxChannelState
    {
        public string Name { get; set; } = "";
        public double Rpm { get; set; }
        public double DutyPercent { get; set; }
        public ushort RawCounter { get; set; }
        public byte PwmByte { get; set; }
        public int Mode { get; set; }
        public string ModeText { get; set; } = "--";
    }

    internal sealed class SandboxRgbState
    {
        public string Name { get; set; } = "";
        public byte Red { get; set; }
        public byte Green { get; set; }
        public byte Blue { get; set; }
        public byte Mode { get; set; }
        public string ModeName { get; set; } = "--";
        public byte Speed { get; set; }
        public byte Direction { get; set; }
        public int LedCount { get; set; }
        public string DeviceName { get; set; } = "--";
    }
}
