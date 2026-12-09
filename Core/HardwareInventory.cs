using System;
using System.Collections.Generic;
using System.Linq;

namespace GPUControlLab.Core
{
    internal sealed class HardwareInventory
    {
        private readonly List<HardwareDeviceInfo> _devices = new List<HardwareDeviceInfo>();
        public IReadOnlyList<HardwareDeviceInfo> Devices => _devices;
        public DateTime LastRefresh { get; private set; }

        public void Rebuild(IEnumerable<IHardwareCapabilityProvider> providers)
        {
            var merged = new Dictionary<string, HardwareDeviceInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (IHardwareCapabilityProvider provider in providers)
            {
                if (provider == null) continue;

                IEnumerable<HardwareDeviceInfo> detected;
                try
                {
                    detected = provider.Detect() ?? Enumerable.Empty<HardwareDeviceInfo>();
                }
                catch (Exception ex)
                {
                    detected = new[]
                    {
                        new HardwareDeviceInfo
                        {
                            Key = "backend-error:" + HardwareIdentity.Normalize(provider.BackendName),
                            Kind = HardwareDeviceKind.Controller,
                            Name = provider.BackendName + " backend",
                            Capabilities = HardwareCapability.None
                        }
                    };
                    foreach (HardwareDeviceInfo item in detected)
                        item.AddNote("Detection error: " + ex.Message);
                }

                foreach (HardwareDeviceInfo item in detected)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Key)) continue;
                    item.AddBackend(provider.BackendName);

                    if (merged.TryGetValue(item.Key, out HardwareDeviceInfo existing))
                        existing.MergeFrom(item);
                    else
                        merged[item.Key] = item;
                }
            }

            _devices.Clear();
            _devices.AddRange(merged.Values
                .OrderBy(d => d.Kind)
                .ThenBy(d => d.Vendor)
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase));
            LastRefresh = DateTime.Now;
        }
    }
}
