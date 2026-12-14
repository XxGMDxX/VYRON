using System;
using System.Collections.Generic;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    /// <summary>
    /// Intel GPU telemetry provider backed by LibreHardwareMonitor's Intel hardware tree.
    /// Intel exposes different metric sets across generations and driver branches, so
    /// each capability is advertised only when a live sensor value exists.
    /// </summary>
    internal sealed class IntelGpuCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly SystemTelemetryBackend _telemetry;
        public string BackendName => "Intel GPU telemetry";

        public IntelGpuCapabilityProvider(SystemTelemetryBackend telemetry)
        {
            _telemetry = telemetry;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_telemetry.IsOpen) return result;

            var ordinals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (SystemTelemetryBackend.DeviceTelemetry device in _telemetry.Refresh())
            {
                if (device.Kind != "GPU" ||
                    !device.Key.StartsWith("GpuIntel:", StringComparison.OrdinalIgnoreCase))
                    continue;

                string name = string.IsNullOrWhiteSpace(device.Name) ? "Intel GPU" : device.Name;
                string bucket = HardwareIdentity.Normalize(name);
                int ordinal = ordinals.TryGetValue(bucket, out int n) ? n : 0;
                ordinals[bucket] = ordinal + 1;

                var info = new HardwareDeviceInfo
                {
                    Key = HardwareIdentity.LogicalKey(HardwareDeviceKind.Gpu, HardwareVendor.Intel, name, ordinal),
                    Kind = HardwareDeviceKind.Gpu,
                    Vendor = HardwareVendor.Intel,
                    Name = name,
                    Capabilities = HardwareCapability.Identity
                };

                if (!device.IsStale)
                {
                    if (device.TemperatureC.HasValue) info.Capabilities |= HardwareCapability.TemperatureRead;
                    if (device.ClockMhz.HasValue) info.Capabilities |= HardwareCapability.CoreClockRead;
                    if (device.MemoryClockMhz.HasValue) info.Capabilities |= HardwareCapability.MemoryClockRead;
                    if (device.UsagePercent.HasValue) info.Capabilities |= HardwareCapability.UtilizationRead;
                    if (device.PowerW.HasValue) info.Capabilities |= HardwareCapability.PowerRead;
                    if (device.FanRpm.HasValue) info.Capabilities |= HardwareCapability.FanRpmRead;
                }
                else
                {
                    info.AddNote("Telemetry snapshot is stale; dynamic Intel GPU read capabilities are not advertised until refresh succeeds.");
                }

                info.AddBackend("LibreHardwareMonitor");
                info.AddNote("Intel GPU sensor tree detected: " + device.Key);
                info.AddNote("Metrics are driver-dependent; unavailable sensors are omitted.");
                result.Add(info);
            }

            return result;
        }
    }
}
