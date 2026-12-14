using GPUControlLab.Core;
using GPUControlLab.Backends;
using GPUControlLab;
using System.Linq;
using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class HardwareInventoryTests
    {
        [Fact]
        public void MergePreservesCapabilitiesAndRecordsProviderConflicts()
        {
            var first = new HardwareDeviceInfo
            {
                Key = "gpu:test",
                Kind = HardwareDeviceKind.Gpu,
                Vendor = HardwareVendor.Nvidia,
                Name = "Provider A",
                Capabilities = HardwareCapability.Identity
            };
            first.AddBackend("Provider A");

            var second = new HardwareDeviceInfo
            {
                Key = "gpu:test",
                Kind = HardwareDeviceKind.Gpu,
                Vendor = HardwareVendor.Amd,
                Name = "Provider B",
                Capabilities = HardwareCapability.TemperatureRead
            };
            second.AddBackend("Provider B");

            first.MergeFrom(second);

            Assert.Equal(HardwareVendor.Nvidia, first.Vendor);
            Assert.Equal("Provider A", first.Name);
            Assert.True(first.Has(HardwareCapability.Identity));
            Assert.True(first.Has(HardwareCapability.TemperatureRead));
            Assert.Contains(first.Notes, note => note.Contains("vendor conflict"));
            Assert.Contains(first.Notes, note => note.Contains("name conflict"));
        }

        [Fact]
        public void MergeRecordsDeviceKindConflictsWithoutChangingCapabilities()
        {
            var first = new HardwareDeviceInfo
            {
                Key = "device:test",
                Kind = HardwareDeviceKind.Gpu,
                Capabilities = HardwareCapability.Identity
            };
            first.AddBackend("Provider A");

            var second = new HardwareDeviceInfo
            {
                Key = "device:test",
                Kind = HardwareDeviceKind.Controller,
                Capabilities = HardwareCapability.TemperatureRead
            };
            second.AddBackend("Provider B");

            first.MergeFrom(second);

            Assert.Equal(HardwareDeviceKind.Gpu, first.Kind);
            Assert.True(first.Has(HardwareCapability.Identity));
            Assert.True(first.Has(HardwareCapability.TemperatureRead));
            Assert.Contains(first.Notes, note => note.Contains("kind conflict"));
        }

        [Fact]
        public void FailedProviderNeverAdvertisesControlCapabilities()
        {
            var inventory = new HardwareInventory();
            inventory.Rebuild(new IHardwareCapabilityProvider[] { new ThrowingProvider() });

            HardwareDeviceInfo failure = inventory.Devices.Single();

            Assert.Equal(HardwareCapability.None, failure.Capabilities);
            Assert.False(failure.Has(HardwareCapability.FanPwmWrite));
            Assert.False(failure.Has(HardwareCapability.CoreClockOffsetWrite));
            Assert.Contains(failure.Notes, note => note.Contains("Detection error"));
        }

        [Fact]
        public void ProviderNameFailureDoesNotHideDetectionFailure()
        {
            var inventory = new HardwareInventory();
            inventory.Rebuild(new IHardwareCapabilityProvider[] { new UnnamedThrowingProvider() });

            HardwareDeviceInfo failure = inventory.Devices.Single();

            Assert.Contains("UnnamedThrowingProvider", failure.Name);
            Assert.Contains(failure.Notes, note => note.Contains("Detection error"));
            Assert.Equal(HardwareCapability.None, failure.Capabilities);
        }

        [Fact]
        public void InventoryRecordsCapabilitySourcePerLogicalDevice()
        {
            var inventory = new HardwareInventory();
            inventory.Rebuild(new IHardwareCapabilityProvider[] { new CapabilitySourceProvider() });

            HardwareDeviceInfo device = inventory.Devices.Single();

            Assert.Contains("fixture capability provider", device.SourcesFor(HardwareCapability.Identity));
            Assert.Contains("source: fixture capability provider", device.ToDetailedText());
        }

        [Fact]
        public void InventoryArbitrationUnionsCapabilitiesAndPreservesEachSource()
        {
            var inventory = new HardwareInventory();
            inventory.Rebuild(new IHardwareCapabilityProvider[]
            {
                new SharedDeviceProvider("identity provider", HardwareCapability.Identity, HardwareVendor.Intel, "Provider A"),
                new SharedDeviceProvider("telemetry provider", HardwareCapability.TemperatureRead, HardwareVendor.Intel, "Provider A")
            });

            HardwareDeviceInfo device = inventory.Devices.Single();

            Assert.True(device.Has(HardwareCapability.Identity));
            Assert.True(device.Has(HardwareCapability.TemperatureRead));
            Assert.Contains("identity provider", device.SourcesFor(HardwareCapability.Identity));
            Assert.Contains("telemetry provider", device.SourcesFor(HardwareCapability.TemperatureRead));
            Assert.Contains(device.Backends, backend => backend == "identity provider");
            Assert.Contains(device.Backends, backend => backend == "telemetry provider");
        }

        [Fact]
        public void RestoreAllToAutoAttemptsEveryTouchedEndpoint()
        {
            var manager = new UnifiedFanManager();
            var first = new TestFanDriver(true);
            var second = new TestFanDriver(false);
            manager.Fans.Add(new UnifiedFanManager.FanEndpoint { Driver = first, LastCommandPercent = 40 });
            manager.Fans.Add(new UnifiedFanManager.FanEndpoint { Driver = second, LastCommandPercent = 60 });

            Assert.Equal(1, manager.RestoreAllToAuto());
            Assert.Equal(1, first.Calls);
            Assert.Equal(1, second.Calls);
            Assert.Null(manager.Fans[0].LastCommandPercent);
            Assert.Equal(60, manager.Fans[1].LastCommandPercent);
        }

        [Fact]
        public void CpuIdentityProviderUsesStableLogicalKeyAndReportsConflicts()
        {
            var identity = new CpuIdentityInfo
            {
                Manufacturer = "GenuineIntel",
                Name = "Runtime CPU",
                LogicalProcessors = "16",
                CpuidStatus = "Available",
                WmiStatus = "Available",
                TopologyStatus = "Available"
            };
            identity.Conflicts.Add("CPUID conflict for Name: kept 'Runtime CPU', candidate 'Other CPU'.");

            HardwareDeviceInfo device = new CpuIdentityCapabilityProvider(identity).Detect().Single();

            Assert.Equal("cpu:system:0", device.Key);
            Assert.Equal(HardwareDeviceKind.Cpu, device.Kind);
            Assert.Equal(HardwareVendor.Intel, device.Vendor);
            Assert.Contains(device.Notes, note => note.Contains("CPUID conflict"));
        }

        private sealed class TestFanDriver : UnifiedFanManager.IFanEndpointDriver
        {
            private readonly bool _success;
            public int Calls { get; private set; }
            public string BackendName => "test";

            public TestFanDriver(bool success) => _success = success;
            public void Refresh(UnifiedFanManager.FanEndpoint endpoint) { }
            public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
            {
                message = "";
                return true;
            }
            public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
            {
                Calls++;
                message = "";
                return _success;
            }
        }

        private sealed class ThrowingProvider : IHardwareCapabilityProvider
        {
            public string BackendName => "test failure backend";

            public System.Collections.Generic.IEnumerable<HardwareDeviceInfo> Detect() =>
                throw new System.InvalidOperationException("fixture failure");
        }

        private sealed class UnnamedThrowingProvider : IHardwareCapabilityProvider
        {
            public string BackendName => throw new System.InvalidOperationException("name failure");

            public System.Collections.Generic.IEnumerable<HardwareDeviceInfo> Detect() =>
                throw new System.InvalidOperationException("detection failure");
        }

        private sealed class CapabilitySourceProvider : IHardwareCapabilityProvider
        {
            public string BackendName => "fixture capability provider";

            public System.Collections.Generic.IEnumerable<HardwareDeviceInfo> Detect()
            {
                yield return new HardwareDeviceInfo
                {
                    Key = "fixture:capability",
                    Kind = HardwareDeviceKind.Controller,
                    Name = "Fixture device",
                    Capabilities = HardwareCapability.Identity | HardwareCapability.TemperatureRead
                };
            }
        }

        private sealed class SharedDeviceProvider : IHardwareCapabilityProvider
        {
            private readonly string _name;
            private readonly HardwareCapability _capability;
            private readonly HardwareVendor _vendor;
            private readonly string _deviceName;

            public SharedDeviceProvider(string name, HardwareCapability capability, HardwareVendor vendor, string deviceName)
            {
                _name = name;
                _capability = capability;
                _vendor = vendor;
                _deviceName = deviceName;
            }

            public string BackendName => _name;

            public System.Collections.Generic.IEnumerable<HardwareDeviceInfo> Detect()
            {
                yield return new HardwareDeviceInfo
                {
                    Key = "fixture:shared-device",
                    Kind = HardwareDeviceKind.Gpu,
                    Vendor = _vendor,
                    Name = _deviceName,
                    Capabilities = _capability
                };
            }
        }
    }
}
