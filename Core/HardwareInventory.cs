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

                string backendName = SafeBackendName(provider);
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
                            Key = "backend-error:" + HardwareIdentity.Normalize(backendName),
                            Kind = HardwareDeviceKind.Controller,
                            Name = backendName + " backend",
                            Capabilities = HardwareCapability.None
                        }
                    };
                    foreach (HardwareDeviceInfo item in detected)
                        item.AddNote("Detection error: " + ex.Message);
                }

                foreach (HardwareDeviceInfo item in detected)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Key)) continue;
                    item.AddBackend(backendName);
                    item.RecordCapabilitySources(backendName);

                    if (merged.TryGetValue(item.Key, out HardwareDeviceInfo existing))
                        existing.MergeFrom(item);
                    else if (TryFindWindowsIdentity(merged, item, out existing))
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

        private static bool TryFindWindowsIdentity(Dictionary<string, HardwareDeviceInfo> merged,
            HardwareDeviceInfo item, out HardwareDeviceInfo match)
        {
            match = null;
            if (item.Kind != HardwareDeviceKind.Gpu || item.Vendor == HardwareVendor.Unknown)
                return false;

            bool itemIsWindows = item.Key.StartsWith("gpu:windows:", StringComparison.OrdinalIgnoreCase);
            var candidates = merged.Values.Where(d => d.Kind == HardwareDeviceKind.Gpu &&
                d.Vendor == item.Vendor &&
                string.Equals(HardwareIdentity.Normalize(d.Name), HardwareIdentity.Normalize(item.Name), StringComparison.OrdinalIgnoreCase) &&
                (itemIsWindows || d.Key.StartsWith("gpu:windows:", StringComparison.OrdinalIgnoreCase))).ToList();
            if (candidates.Count != 1) return false;
            match = candidates[0];
            return true;
        }

        private static string SafeBackendName(IHardwareCapabilityProvider provider)
        {
            try
            {
                string name = provider.BackendName;
                return string.IsNullOrWhiteSpace(name) ? provider.GetType().Name : name.Trim();
            }
            catch
            {
                return provider.GetType().Name;
            }
        }
    }
}
