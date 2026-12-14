using System.Collections.Generic;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    /// <summary>Generic read-only GPU identity fallback based on Windows WMI/PNP.</summary>
    internal sealed class WindowsGpuCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly WindowsGpuDiscovery _discovery;
        public string BackendName => "Windows GPU discovery (DXGI/WMI/PNP)";

        public WindowsGpuCapabilityProvider(WindowsGpuDiscovery discovery)
        {
            _discovery = discovery;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            foreach (WindowsGpuDiscovery.Adapter adapter in _discovery.Discover())
            {
                HardwareVendor vendor = WindowsGpuDiscovery.VendorFromPci(adapter.VendorId, adapter.Name);
                var info = new HardwareDeviceInfo
                {
                    Key = adapter.StableKey(),
                    Kind = HardwareDeviceKind.Gpu,
                    Vendor = vendor,
                    Name = adapter.Name,
                    Capabilities = HardwareCapability.Identity
                };

                if (adapter.AdapterRamBytes > 0)
                    info.Capabilities |= HardwareCapability.VramRead;
                if (adapter.IsPci)
                    info.Capabilities |= HardwareCapability.PciExpressTopologyRead;

                info.AddNote("Windows identity source: Win32_VideoController / PNP");
                if (!string.IsNullOrWhiteSpace(adapter.PnpDeviceId)) info.AddNote("PNP: " + adapter.PnpDeviceId);
                if (!string.IsNullOrWhiteSpace(adapter.VendorId)) info.AddNote($"PCI: {adapter.VendorId}:{adapter.DeviceId} subsystem={adapter.SubsystemId}");
                if (!string.IsNullOrWhiteSpace(adapter.DriverVersion)) info.AddNote("Driver: " + adapter.DriverVersion);
                if (!string.IsNullOrWhiteSpace(adapter.VideoProcessor)) info.AddNote("Video processor: " + adapter.VideoProcessor);
                if (adapter.AdapterRamBytes > 0) info.AddNote($"Adapter memory reported by Windows: {adapter.AdapterRamBytes / 1024 / 1024} MiB");
                if (!string.IsNullOrWhiteSpace(adapter.Status)) info.AddNote("Status: " + adapter.Status);
                if (adapter.HasDxgiIdentity)
                {
                    info.AddNote("DXGI LUID: " + adapter.Luid);
                    if (adapter.DedicatedVideoMemoryBytes > 0)
                        info.AddNote($"DXGI dedicated memory: {adapter.DedicatedVideoMemoryBytes / 1024 / 1024} MiB");
                    if (adapter.SharedSystemMemoryBytes > 0)
                        info.AddNote($"DXGI shared memory: {adapter.SharedSystemMemoryBytes / 1024 / 1024} MiB");
                    if (adapter.IsSoftware) info.AddNote("DXGI software adapter");
                }
                info.AddNote("WMI identity is complementary; it is not used as a temperature, power or fan measurement.");
                result.Add(info);
            }
            return result;
        }
    }
}
