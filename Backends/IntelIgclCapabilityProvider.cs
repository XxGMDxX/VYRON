using System.Collections.Generic;
using System.Linq;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class IntelIgclCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly IntelIgclNative _igcl;
        public string BackendName => "Intel IGCL";
        public IntelIgclCapabilityProvider(IntelIgclNative igcl) { _igcl = igcl; }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_igcl.IsInitialized) return result;
            foreach (IntelIgclNative.Adapter adapter in _igcl.Adapters)
            {
                var info = new HardwareDeviceInfo
                {
                    Key = "gpu:igcl:" + adapter.VendorId.ToString("X4") + ":" + adapter.DeviceId.ToString("X4") + ":" + adapter.Bus + ":" + adapter.Device + ":" + adapter.Function,
                    Kind = HardwareDeviceKind.Gpu, Vendor = HardwareVendor.Intel,
                    Name = adapter.Name, Capabilities = HardwareCapability.Identity
                };
                if (_igcl.TryGetTelemetry(adapter, out IntelIgclNative.TelemetrySnapshot telemetry, out _))
                {
                    if (telemetry.TemperatureC.HasValue) info.Capabilities |= HardwareCapability.TemperatureRead;
                    if (telemetry.CoreClockMhz.HasValue) info.Capabilities |= HardwareCapability.CoreClockRead;
                    if (telemetry.MemoryClockMhz.HasValue) info.Capabilities |= HardwareCapability.MemoryClockRead;
                    if (telemetry.VoltageV.HasValue) info.Capabilities |= HardwareCapability.VoltageRead;
                    if (telemetry.EnergyJoules.HasValue && telemetry.TimestampSeconds.HasValue)
                        info.Capabilities |= HardwareCapability.PowerRead;
                    if (telemetry.GlobalActivitySeconds.HasValue && telemetry.TimestampSeconds.HasValue)
                        info.Capabilities |= HardwareCapability.UtilizationRead;
                    if (telemetry.FanRpm.Any(rpm => rpm >= 0)) info.Capabilities |= HardwareCapability.FanRpmRead;
                }
                if (adapter.Fans.Any(fan => fan.CanControl))
                    info.Capabilities |= HardwareCapability.FanPwmWrite | HardwareCapability.FanAutoRestore;
                info.AddNote($"IGCL PCI: {adapter.VendorId:X4}:{adapter.DeviceId:X4} rev={adapter.RevisionId:X2}");
                info.AddNote($"IGCL BDF: {adapter.Bus}:{adapter.Device}.{adapter.Function}");
                info.AddNote("IGCL telemetry capabilities are advertised only after payload units and types validate.");
                if (adapter.IsIntegrated) info.AddNote("IGCL reports integrated graphics.");
                result.Add(info);
            }
            return result;
        }
    }
}
