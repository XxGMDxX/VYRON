using System;
using System.Collections.Generic;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class SuperIoCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly SuperIoProbeBackend _probe;
        public string BackendName => "VYRON Super I/O discovery";

        public SuperIoCapabilityProvider(SuperIoProbeBackend probe)
        {
            _probe = probe;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            _probe.Refresh(false);

            foreach (var n in _probe.Nodes)
            {
                bool isEc = n.Kind.Equals("EmbeddedController", StringComparison.OrdinalIgnoreCase);
                var info = new HardwareDeviceInfo
                {
                    Key = (isEc ? "ec:" : "superio:") + HardwareIdentity.Normalize(n.Identifier),
                    Kind = HardwareDeviceKind.Controller,
                    Vendor = HardwareVendor.Other,
                    Name = n.Name,
                    Capabilities = HardwareCapability.Identity |
                                   HardwareCapability.SuperIoIdentityRead |
                                   HardwareCapability.SuperIoProbeReport
                };

                if (isEc)
                    info.Capabilities |= HardwareCapability.EmbeddedControllerRead;
                if (n.Temperatures > 0) info.Capabilities |= HardwareCapability.TemperatureRead;
                if (n.Voltages > 0) info.Capabilities |= HardwareCapability.VoltageRead;
                if (n.Fans > 0) info.Capabilities |= HardwareCapability.FanRpmRead;
                if (n.Controls > 0) info.Capabilities |= HardwareCapability.FanPwmRead;
                if (n.Temperatures + n.Voltages + n.Fans + n.Controls + n.OtherSensors > 0)
                    info.Capabilities |= HardwareCapability.SuperIoSensorRead;

                info.AddNote("Vendor/family: " + n.Vendor + " / " + n.Family);
                info.AddNote("Identifier: " + n.Identifier);
                info.AddNote("Chip symbol: " + n.ChipSymbol);
                info.AddNote($"Sensors: temp={n.Temperatures}, fan={n.Fans}, pwm/control={n.Controls}, voltage={n.Voltages}, other={n.OtherSensors}");
                info.AddNote("Safety: discovery provider is read-only; PWM writes remain owned by the validated motherboard control backend.");
                result.Add(info);
            }

            return result;
        }
    }
}
