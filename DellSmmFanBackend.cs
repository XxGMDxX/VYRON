using System;
using System.Collections.Generic;
using System.IO;
using System.Management;

namespace GPUControlLab
{
    /// <summary>
    /// Independent, opt-in compatibility layer for Dell's WMI SMM bridge.
    /// It only exposes a fan endpoint when the bridge and a valid RPM response
    /// are both present. Unknown SMM transports are never probed with writes.
    /// </summary>
    internal sealed class DellSmmFanBackend
    {
        private const string Namespace = @"root\WMI";
        private const string BDat = "BDat";
        private const string BFn = "BFn";
        private const string DoBFn = "DoBFn";

        // Dell SMI token protocol values used by the public Dell SMBIOS tooling.
        private const uint FanOverrideEnable = 0x02FD;
        private const uint FanOverrideDisable = 0x02FE;
        private const uint FanAuto = 0x0332;
        private const uint FanHigh = 0x0333;
        private const uint FanMedium = 0x0334;
        private const uint FanLow = 0x0335;
        private const uint Fan1Rpm = 0xF600;
        private const uint Fan2Rpm = 0xF610;

        private bool _initialized;
        private bool _supported;
        private string _lastError = "";

        public string BackendName => "Dell SMM/ACPI WMI";
        public bool IsSupported => EnsureInitialized();
        public string LastError => _lastError;

        public bool TryGetFanRpm(int index, out float rpm)
        {
            rpm = 0;
            if (!EnsureInitialized()) return false;
            uint token = index == 0 ? Fan1Rpm : Fan2Rpm;
            if (!TryReadToken(token, out _, out uint value, out _)) return false;
            if (value > 20000) return false;
            rpm = value;
            return value > 0;
        }

        public bool SetManual(int percent, out string message)
        {
            message = "Dell SMM no disponible.";
            if (!EnsureInitialized()) return false;

            // Dell's token interface exposes discrete firmware levels, not PWM.
            uint speedToken = percent >= 75 ? FanHigh : percent >= 35 ? FanMedium : FanLow;
            if (!TryWriteToken(FanOverrideEnable, out message)) return false;
            if (!TryWriteToken(speedToken, out message)) return false;
            message = "Nivel Dell SMM aplicado (control discreto del firmware).";
            return true;
        }

        public bool SetAuto(out string message)
        {
            message = "Dell SMM no disponible.";
            if (!EnsureInitialized()) return false;
            if (!TryWriteToken(FanAuto, out message)) return false;
            if (!TryWriteToken(FanOverrideDisable, out message)) return false;
            message = "Control automático Dell restaurado.";
            return true;
        }

        private bool EnsureInitialized()
        {
            if (_initialized) return _supported;
            _initialized = true;
            try
            {
                ManagementScope scope = CreateScope();
                scope.Connect();
                using var dataClass = new ManagementClass(scope, new ManagementPath(BDat), null);
                dataClass.Get();
                using var functionClass = new ManagementClass(scope, new ManagementPath(BFn), null);
                functionClass.Get();
                bool hasDoBfn = false;
                foreach (MethodData method in functionClass.Methods)
                    if (method.Name.Equals(DoBFn, StringComparison.OrdinalIgnoreCase)) hasDoBfn = true;
                if (!hasDoBfn)
                {
                    _lastError = "BFn existe, pero DoBFn no está disponible.";
                    return false;
                }

                bool hasInterface = false;
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName FROM " + BFn));
                foreach (ManagementObject item in searcher.Get())
                {
                    string instance = item["InstanceName"]?.ToString() ?? "";
                    if (IsDellAcpiManagementInstance(instance))
                    {
                        hasInterface = true;
                        break;
                    }
                }
                if (!hasInterface)
                {
                    _lastError = "No se encontró la instancia ACPI PNP0C14 del puente Dell.";
                    return false;
                }

                // Read-only capability test. No token write is sent here.
                _supported = TryReadToken(Fan1Rpm, out _, out uint rpm, out _)
                    && rpm <= 20000;
                if (!_supported) _lastError = "El puente existe, pero no respondió al token de RPM.";
                return _supported;
            }
            catch (Exception ex)
            {
                _lastError = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        private bool TryReadToken(uint token, out uint status, out uint value, out uint setValue)
        {
            var message = new SmiMessage { Class = 0, Selector = 0, Input1 = token };
            if (!Execute(ref message))
            {
                status = uint.MaxValue; value = 0; setValue = 0;
                return false;
            }
            status = message.Output1;
            value = message.Output2;
            setValue = message.Output3;
            return status == 0;
        }

        private bool TryWriteToken(uint token, out string message)
        {
            if (!TryReadToken(token, out _, out _, out uint setValue))
            {
                message = "El firmware rechazó la lectura del token Dell 0x" + token.ToString("X4") + ".";
                return false;
            }
            var command = new SmiMessage { Class = 1, Selector = 0, Input1 = token, Input2 = setValue };
            if (!Execute(ref command) || command.Output1 != 0)
            {
                message = "El firmware rechazó la escritura del token Dell 0x" + token.ToString("X4") + ".";
                return false;
            }
            message = "OK";
            return true;
        }

        private static bool Execute(ref SmiMessage message)
        {
            byte[] buffer = new byte[32768];
            byte[] input = message.ToBytes();
            Buffer.BlockCopy(input, 0, buffer, 0, input.Length);
            try
            {
                ManagementScope scope = CreateScope();
                using var dataClass = new ManagementClass(scope, new ManagementPath(BDat), null);
                using ManagementBaseObject data = dataClass.CreateInstance();
                data["Bytes"] = buffer;
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM " + BFn));
                foreach (ManagementObject function in searcher.Get())
                {
                    string instance = function["InstanceName"]?.ToString() ?? "";
                    if (!IsDellAcpiManagementInstance(instance)) continue;
                    using ManagementBaseObject parameters = function.GetMethodParameters(DoBFn);
                    parameters["Data"] = data;
                    using ManagementBaseObject result = (ManagementBaseObject)function.InvokeMethod(DoBFn, parameters, null)["Data"];
                    if (result?["Bytes"] is not byte[] output || output.Length < 36) return false;
                    message = SmiMessage.FromBytes(output);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static ManagementScope CreateScope()
        {
            return new ManagementScope(@"\\.\" + Namespace, new ConnectionOptions
            {
                EnablePrivileges = false,
                Impersonation = ImpersonationLevel.Impersonate,
                Timeout = TimeSpan.FromSeconds(3)
            });
        }

        private static bool IsDellAcpiManagementInstance(string instance)
        {
            // Firmware revisions expose this as PNP0C14\\0, PNP0C14\\0_0 or
            // PNP0C14\\OPT1. Accept the family and let the read-only token test
            // decide whether it is actually Dell-compatible.
            return instance.IndexOf("PNP0C14", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private struct SmiMessage
        {
            public ushort Class;
            public ushort Selector;
            public uint Input1, Input2, Input3, Input4;
            public uint Output1, Output2, Output3, Output4;

            public byte[] ToBytes()
            {
                using var stream = new MemoryStream(36);
                using var writer = new BinaryWriter(stream);
                writer.Write(Class); writer.Write(Selector);
                writer.Write(Input1); writer.Write(Input2); writer.Write(Input3); writer.Write(Input4);
                writer.Write(Output1); writer.Write(Output2); writer.Write(Output3); writer.Write(Output4);
                return stream.ToArray();
            }

            public static SmiMessage FromBytes(byte[] bytes)
            {
                using var stream = new MemoryStream(bytes, false);
                using var reader = new BinaryReader(stream);
                return new SmiMessage
                {
                    Class = reader.ReadUInt16(), Selector = reader.ReadUInt16(),
                    Input1 = reader.ReadUInt32(), Input2 = reader.ReadUInt32(), Input3 = reader.ReadUInt32(), Input4 = reader.ReadUInt32(),
                    Output1 = reader.ReadUInt32(), Output2 = reader.ReadUInt32(), Output3 = reader.ReadUInt32(), Output4 = reader.ReadUInt32()
                };
            }
        }
    }
}
