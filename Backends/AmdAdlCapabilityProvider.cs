using System.Collections.Generic;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class AmdAdlCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly AmdAdlNative _adl;
        public string BackendName => "AMD ADL";

        public AmdAdlCapabilityProvider(AmdAdlNative adl)
        {
            _adl = adl;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_adl.IsAvailable)
                return result;

            var ordinals = new Dictionary<string, int>();
            foreach (AmdAdlNative.Adapter adapter in _adl.Adapters)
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

                if (adapter.CanReadTemperature && _adl.TryGetTemperature(adapter, out _, out _))
                    info.Capabilities |= HardwareCapability.TemperatureRead;

                if (adapter.CanReadActivity && _adl.TryGetActivity(adapter, out AmdAdlNative.ActivitySnapshot activity, out _))
                {
                    if (activity.CoreClockMhz > 0)
                        info.Capabilities |= HardwareCapability.CoreClockRead;
                    if (activity.MemoryClockMhz > 0)
                        info.Capabilities |= HardwareCapability.MemoryClockRead;
                    info.Capabilities |= HardwareCapability.UtilizationRead;
                }

                if (adapter.CanReadFanRpm)
                    info.Capabilities |= HardwareCapability.FanRpmRead;
                if (adapter.CanReadFanPercent)
                    info.Capabilities |= HardwareCapability.FanPwmRead;
                if (adapter.CanWriteFanPercent)
                    info.Capabilities |= HardwareCapability.FanPwmWrite;
                if (adapter.CanRestoreFanDefault)
                    info.Capabilities |= HardwareCapability.FanAutoRestore;
                if (adapter.CanWriteFanPercent && adapter.CanRestoreFanDefault)
                    info.Capabilities |= HardwareCapability.FanCurve;

                info.AddNote($"ADL adapter index: {adapter.AdapterIndex}");
                info.AddNote(adapter.PciLocation);
                info.AddNote($"Overdrive: version {adapter.OverdriveVersion}, supported={adapter.OverdriveSupported}, enabled={adapter.OverdriveEnabled}");


                result.Add(info);
            }

            return result;
        }
    }
}
