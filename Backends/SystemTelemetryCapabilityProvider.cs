using System.Collections.Generic;
using GPUControlLab;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class SystemTelemetryCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly SystemTelemetryBackend _telemetry;
        public string BackendName => "LibreHardwareMonitor";

        public SystemTelemetryCapabilityProvider(SystemTelemetryBackend telemetry)
        {
            _telemetry = telemetry;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_telemetry.IsOpen) return result;

            var ordinals = new Dictionary<string, int>();
            foreach (SystemTelemetryBackend.DeviceTelemetry device in _telemetry.Refresh())
            {
                // Intel GPUs have a dedicated provider so their capabilities are not
                // hidden inside the generic LibreHardwareMonitor fallback entry.
                if (device.Kind == "GPU" && device.Key.StartsWith("GpuIntel:", System.StringComparison.OrdinalIgnoreCase))
                    continue;

                HardwareDeviceKind kind = device.Kind == "CPU" ? HardwareDeviceKind.Cpu : HardwareDeviceKind.Gpu;
                HardwareVendor vendor = HardwareIdentity.DetectVendor(device.Name);
                string bucket = kind + "|" + vendor + "|" + HardwareIdentity.Normalize(device.Name);
                int ordinal = ordinals.TryGetValue(bucket, out int n) ? n : 0;
                ordinals[bucket] = ordinal + 1;

                var info = new HardwareDeviceInfo
                {
                    Key = HardwareIdentity.LogicalKey(kind, vendor, device.Name, ordinal),
                    Kind = kind,
                    Vendor = vendor,
                    Name = device.Name,
                    Capabilities = HardwareCapability.Identity
                };

                if (device.TemperatureC.HasValue)
                    info.Capabilities |= HardwareCapability.TemperatureRead;
                if (device.ClockMhz.HasValue)
                    info.Capabilities |= HardwareCapability.CoreClockRead;

                result.Add(info);
            }

            return result;
        }
    }
}
