using GPUControlLab.Core;
using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class WindowsGpuDiscoveryTests
    {
        [Theory]
        [InlineData("10DE", "NVIDIA GeForce", 1)]
        [InlineData("1002", "AMD Radeon", 2)]
        [InlineData("8086", "Intel UHD Graphics", 3)]
        [InlineData("", "Unknown Adapter", 0)]
        public void Vendor_is_derived_from_pci_or_name(string pciVendor, string name, int expected)
        {
            Assert.Equal((HardwareVendor)expected, WindowsGpuDiscovery.VendorFromPci(pciVendor, name));
        }

        [Fact]
        public void Runtime_discovery_is_non_throwing_and_keys_are_stable()
        {
            var discovery = new WindowsGpuDiscovery();
            var first = discovery.Discover();
            var second = discovery.Discover();
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal(first.Count, second.Count);
            Assert.Equal(first.Select(a => a.StableKey()), second.Select(a => a.StableKey()));
        }
    }
}
