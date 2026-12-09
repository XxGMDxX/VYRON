using System.Collections.Generic;
using System.Linq;
using GPUControlLab;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class MotherboardCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly MotherboardPawnBackend _motherboard;
        public string BackendName => "PawnIO / LibreHardwareMonitor";

        public MotherboardCapabilityProvider(MotherboardPawnBackend motherboard)
        {
            _motherboard = motherboard;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_motherboard.IsOpen) return result;

            _motherboard.Refresh();
            if (_motherboard.Controls.Count == 0 && _motherboard.Fans.Count == 0 &&
                _motherboard.TemperatureCount == 0 && _motherboard.VoltageCount == 0 &&
                _motherboard.HardwareNames.Count == 0)
                return result;

            string hardwareName = _motherboard.HardwareNames
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ??
                _motherboard.Controls.Select(c => c.Hardware)
                    .Concat(_motherboard.Fans.Select(f => f.Hardware))
                    .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Motherboard / Super I/O";

            var info = new HardwareDeviceInfo
            {
                Key = "motherboard:primary:0",
                Kind = HardwareDeviceKind.Motherboard,
                Vendor = HardwareVendor.Unknown,
                Name = hardwareName,
                Capabilities = HardwareCapability.Identity | HardwareCapability.FanCurve
            };

            if (_motherboard.TemperatureCount > 0) info.Capabilities |= HardwareCapability.TemperatureRead;
            if (_motherboard.VoltageCount > 0) info.Capabilities |= HardwareCapability.VoltageRead;
            if (_motherboard.HardwareNames.Count > 0) info.Capabilities |= HardwareCapability.SuperIoSensorRead;
            if (_motherboard.Fans.Count > 0) info.Capabilities |= HardwareCapability.FanRpmRead;
            if (_motherboard.Controls.Count > 0)
            {
                info.Capabilities |= HardwareCapability.FanPwmRead |
                                     HardwareCapability.FanPwmWrite |
                                     HardwareCapability.FanAutoRestore;
            }

            info.AddNote($"PWM/control channels: {_motherboard.Controls.Count}");
            info.AddNote($"Tach/RPM sensors: {_motherboard.Fans.Count}");
            info.AddNote($"Temperature sensors: {_motherboard.TemperatureCount}");
            info.AddNote($"Voltage sensors: {_motherboard.VoltageCount}");
            info.AddNote($"Hardware/Super I/O nodes: {_motherboard.HardwareNames.Count}");
            result.Add(info);
            return result;
        }
    }
}
