using System.Collections.Generic;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    /// <summary>
    /// Modern Radeon capability provider backed by AMD ADLX.
    /// Read metrics are advertised only when ADLX reports support. Tuning support is
    /// documented in Notes, but write capabilities are intentionally not claimed yet.
    /// </summary>
    internal sealed class AmdAdlxCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly AmdAdlxNative _adlx;
        public string BackendName => "AMD ADLX";

        public AmdAdlxCapabilityProvider(AmdAdlxNative adlx)
        {
            _adlx = adlx;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_adlx.IsInitialized)
                return result;

            var ordinals = new Dictionary<string, int>();
            foreach (AmdAdlxNative.Adapter adapter in _adlx.Adapters)
            {
                string bucket = HardwareIdentity.Normalize(adapter.Name);
                int ordinal = ordinals.TryGetValue(bucket, out int n) ? n : 0;
                ordinals[bucket] = ordinal + 1;

                var info = new HardwareDeviceInfo
                {
                    Key = HardwareIdentity.LogicalKey(HardwareDeviceKind.Gpu, HardwareVendor.Amd, adapter.Name, ordinal),
                    Kind = HardwareDeviceKind.Gpu,
                    Vendor = HardwareVendor.Amd,
                    Name = adapter.Name,
                    Capabilities = HardwareCapability.Identity
                };

                if (adapter.CanReadTemperature)
                    info.Capabilities |= HardwareCapability.TemperatureRead;
                if (adapter.CanReadCoreClock)
                    info.Capabilities |= HardwareCapability.CoreClockRead;
                if (adapter.CanReadMemoryClock)
                    info.Capabilities |= HardwareCapability.MemoryClockRead;
                if (adapter.CanReadUsage)
                    info.Capabilities |= HardwareCapability.UtilizationRead;
                if (adapter.CanReadVram || adapter.TotalVramMb > 0)
                    info.Capabilities |= HardwareCapability.VramRead;
                if (adapter.CanReadPower || adapter.CanReadTotalBoardPower)
                    info.Capabilities |= HardwareCapability.PowerRead;
                if (adapter.CanReadFanRpm)
                    info.Capabilities |= HardwareCapability.FanRpmRead;
                if (!string.IsNullOrWhiteSpace(adapter.BiosVersion))
                    info.Capabilities |= HardwareCapability.VbiosRead;
                if (adapter.CanReadHotspotTemperature)
                    info.Capabilities |= HardwareCapability.HotspotTemperatureRead;
                if (adapter.CanReadVoltage)
                    info.Capabilities |= HardwareCapability.VoltageRead;
                if (adapter.CanReadIntakeTemperature)
                    info.Capabilities |= HardwareCapability.IntakeTemperatureRead;
                if (adapter.SupportsManualFanTuning)
                    info.Capabilities |= HardwareCapability.ManualFanTuningSupport;
                if (adapter.SupportsManualGfxTuning)
                    info.Capabilities |= HardwareCapability.ManualGfxTuningSupport;
                if (adapter.SupportsManualVramTuning)
                    info.Capabilities |= HardwareCapability.ManualVramTuningSupport;
                if (adapter.SupportsManualPowerTuning)
                    info.Capabilities |= HardwareCapability.ManualPowerTuningSupport;

                info.AddNote($"ADLX runtime: {_adlx.Version}");
                if (!string.IsNullOrWhiteSpace(adapter.DeviceId))
                    info.AddNote($"PCI IDs: vendor={adapter.VendorId}, device={adapter.DeviceId}, revision={adapter.RevisionId}, subsystem={adapter.SubSystemVendorId}:{adapter.SubSystemId}");
                if (!string.IsNullOrWhiteSpace(adapter.PnpString))
                    info.AddNote("PNP: " + adapter.PnpString);
                if (adapter.TotalVramMb > 0)
                    info.AddNote($"VRAM: {adapter.TotalVramMb} MB {adapter.VramType}".TrimEnd());
                if (!string.IsNullOrWhiteSpace(adapter.BiosVersion))
                    info.AddNote($"BIOS: {adapter.BiosVersion} {adapter.BiosDate}".TrimEnd());
                if (adapter.CanReadHotspotTemperature)
                    info.AddNote("ADLX extra metric: GPU hotspot temperature supported.");
                if (adapter.CanReadIntakeTemperature)
                    info.AddNote("ADLX extra metric: GPU intake temperature supported.");
                if (adapter.CanReadVoltage)
                    info.AddNote("ADLX extra metric: GPU voltage supported.");

                info.AddNote($"ADLX tuning discovery: manual GFX={adapter.SupportsManualGfxTuning}, VRAM={adapter.SupportsManualVramTuning}, Fan={adapter.SupportsManualFanTuning}, Power={adapter.SupportsManualPowerTuning}.");
                if (adapter.SupportsManualFanTuning)
                    info.AddNote("Manual fan tuning exists in ADLX, but v3.7.0 keeps it read-only until the existing fan curve can be captured and restored safely. ADL remains the write fallback where available.");

                result.Add(info);
            }

            return result;
        }
    }
}
