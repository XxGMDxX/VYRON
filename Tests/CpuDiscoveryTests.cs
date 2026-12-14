using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class CpuDiscoveryTests
    {
        [Fact]
        public void WindowsTopologyReportsNonZeroCounts()
        {
            if (!OperatingSystem.IsWindows()) return;

            CpuTopologySnapshot snapshot = CpuTopologyBackend.Read();
            Assert.True(snapshot.IsAvailable, snapshot.Error);
            Assert.True(uint.Parse(snapshot.TotalLogicalProcessors) > 0);
            Assert.True(uint.Parse(snapshot.ProcessorGroups) > 0);
            Assert.NotEqual("N/A", snapshot.PhysicalCores);
            Assert.NotEqual("N/A", snapshot.Packages);
            Assert.NotEqual("N/A", snapshot.NumaNodes);
        }

        [Fact]
        public void CpuIdentityUsesRuntimeSourcesOnly()
        {
            if (!OperatingSystem.IsWindows()) return;

            CpuIdentityInfo info = new CpuIdentityBackend().Read();
            Assert.DoesNotContain("catalog", info.Source ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual("N/A", info.LogicalProcessors);
            Assert.Contains(info.WmiStatus, new[] { "Available", "ReadError", "NotAvailable" });
            Assert.Contains(info.CpuidStatus, new[] { "Available", "Unsupported", "ReadError", "NotAvailable" });
            Assert.Contains(info.SmbiosStatus, new[] { "Available", "Unsupported", "ReadError", "NotAvailable" });
            Assert.Contains(info.ArchitectureStatus, new[] { "Available", "Unsupported", "ReadError", "NotAvailable" });
            Assert.Contains(info.TopologyStatus, new[] { "Available", "ReadError", "Unsupported", "NotAvailable" });
            Assert.True(info.Evidence.ContainsKey("LogicalProcessors"));
            Assert.Equal(info.LogicalProcessors, info.Evidence["LogicalProcessors"].Value);
            Assert.NotEqual(default, info.Evidence["LogicalProcessors"].CapturedAtUtc);
            Assert.False(string.IsNullOrWhiteSpace(info.Evidence["LogicalProcessors"].Reason));
            if (info.TopologyStatus == "Available")
            {
                Assert.Equal("Available", info.Evidence["LogicalProcessors"].Status);
                Assert.Equal("Windows topology", info.Evidence["LogicalProcessors"].Source);
            }
        }

        [Fact]
        public void CpuIdentityReportsInjectedWmiFailureWithoutFabricatingValues()
        {
            var backend = new CpuIdentityBackend(() => throw new InvalidOperationException("fixture WMI unavailable"));

            CpuIdentityInfo info = backend.Read();

            Assert.Equal("ReadError", info.WmiStatus);
            Assert.Contains("InvalidOperationException", info.WmiError);
            Assert.Equal("N/A", info.Tdp);
        }

        [Fact]
        public void CpuIdentityDoesNotInventCommercialOrHybridDetails()
        {
            var info = new CpuIdentityInfo();

            Assert.Equal("N/A", info.Tdp);
            Assert.Equal("N/A", info.CoreType);
            Assert.Equal("N/A", info.HybridCores);
            Assert.DoesNotContain("P-Core", info.HybridCores, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("E-Core", info.HybridCores, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void CpuPresentationExposesRawCoreTypeWithoutPOrEAssumption()
        {
            var info = new CpuIdentityInfo { CoreType = "CPUID.1A core type: 0x40 (raw value; vendor semantics not relabeled)" };

            var rows = CpuIdentityPresentation.BuildIdentityRows(info);

            Assert.Contains(rows, row => row[0] == "CPUID core type (raw)" && row[1].Contains("0x40"));
            Assert.DoesNotContain(rows, row => row[1].Contains("P-Core", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(rows, row => row[1].Contains("E-Core", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task CpuIdentityControllerSharesConcurrentLoad()
        {
            int reads = 0;
            var allCallbacks = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var controller = new CpuIdentityController(() =>
            {
                Interlocked.Increment(ref reads);
                Thread.Sleep(25);
                return new CpuIdentityInfo { Name = "fixture CPU" };
            });

            Parallel.For(0, 8, _ => controller.LoadAsync(
                _ =>
                {
                    if (Interlocked.Increment(ref reads) == 9)
                        allCallbacks.TrySetResult(true);
                },
                ex => allCallbacks.TrySetException(ex)));

            await allCallbacks.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, reads - 8);
        }

        [Fact]
        public void CpuValueResolverKeepsFirstReliableValueAndRecordsConflict()
        {
            var conflicts = new System.Collections.Generic.List<string>();

            string selected = CpuValueResolver.Select("4", "8", "CPUID", "PhysicalCores", conflicts);

            Assert.Equal("4", selected);
            Assert.Single(conflicts);
            Assert.Contains("PhysicalCores", conflicts[0]);
            Assert.Contains("kept '4'", conflicts[0]);
        }

        [Fact]
        public void CpuValueResolverCanPreferAuthoritativeRuntimeProvider()
        {
            var conflicts = new System.Collections.Generic.List<string>();

            string selected = CpuValueResolver.Prefer("WMI value", "CPUID value", "CPUID", "Name", conflicts);

            Assert.Equal("CPUID value", selected);
            Assert.Single(conflicts);
            Assert.Contains("preferred", conflicts[0]);
            Assert.Contains("Name", conflicts[0]);
        }

        [Fact]
        public void CpuPresentationKeepsEvidenceAndConflictRows()
        {
            var info = new CpuIdentityInfo { Name = "Unknown runtime CPU", CacheTopology = "L2 Unified 1 MB x4" };
            info.Conflicts.Add("CPUID conflict for Name");

            var rows = CpuIdentityPresentation.BuildIdentityRows(info);

            Assert.Contains(rows, row => row[0] == "Cache topology" && row[1] == "L2 Unified 1 MB x4");
            Assert.Contains(rows, row => row[0] == "Provider conflicts" && row[1].Contains("CPUID conflict"));
            Assert.Contains(rows, row => row[0] == "Evidence");
        }

        [Fact]
        public void TopologyRecordParserStopsOnInvalidSize()
        {
            byte[] buffer = Enumerable.Repeat((byte)0, 20).ToArray();
            BitConverter.GetBytes(8u).CopyTo(buffer, 4);
            BitConverter.GetBytes(4u).CopyTo(buffer, 12);

            Assert.Equal(1, CpuTopologyRecordParser.CountRecords(buffer));
        }

        [Fact]
        public void TopologyRecordParserCountsCompleteVariableRecords()
        {
            byte[] buffer = Enumerable.Repeat((byte)0, 24).ToArray();
            BitConverter.GetBytes(8u).CopyTo(buffer, 4);
            BitConverter.GetBytes(16u).CopyTo(buffer, 12);

            Assert.Equal(2, CpuTopologyRecordParser.CountRecords(buffer));
        }

        [Fact]
        public void CacheParserDescribesLevelsTypesAndLineSize()
        {
            byte[] buffer = Enumerable.Repeat((byte)0, 40).ToArray();
            BitConverter.GetBytes(20u).CopyTo(buffer, 4);
            buffer[8] = 1;
            BitConverter.GetBytes((ushort)64).CopyTo(buffer, 10);
            BitConverter.GetBytes(32u * 1024u).CopyTo(buffer, 12);
            buffer[16] = 2;

            BitConverter.GetBytes(20u).CopyTo(buffer, 24);
            buffer[28] = 2;
            BitConverter.GetBytes((ushort)64).CopyTo(buffer, 30);
            BitConverter.GetBytes(1024u * 1024u).CopyTo(buffer, 32);
            buffer[36] = 0;

            string description = CpuTopologyRecordParser.DescribeCacheRecords(buffer);

            Assert.Contains("L1 Data 32 KB line 64 B x1", description);
            Assert.Contains("L2 Unified 1 MB line 64 B x1", description);
        }

        [Fact]
        public void CacheParserStopsOnTruncatedRecord()
        {
            byte[] buffer = Enumerable.Repeat((byte)0, 24).ToArray();
            BitConverter.GetBytes(20u).CopyTo(buffer, 4);
            buffer[8] = 1;
            BitConverter.GetBytes(32u * 1024u).CopyTo(buffer, 12);
            buffer[16] = 2;
            BitConverter.GetBytes(40u).CopyTo(buffer, 20);

            string description = CpuTopologyRecordParser.DescribeCacheRecords(buffer);

            Assert.Contains("L1 Data 32 KB", description);
            Assert.DoesNotContain("L2", description);
        }

        [Fact]
        public void CpuSetParserReportsEfficiencyClassesWithoutNamingCoreTypes()
        {
            byte[] buffer = Enumerable.Repeat((byte)0, 40).ToArray();
            BitConverter.GetBytes(20u).CopyTo(buffer, 0);
            BitConverter.GetBytes(20u).CopyTo(buffer, 20);
            buffer[18] = 0;
            buffer[38] = 2;

            string description = CpuSetRecordParser.DescribeEfficiencyClasses(buffer);

            Assert.Contains("Efficiency classes: 0=1, 2=1", description);
            Assert.DoesNotContain("P=", description);
            Assert.DoesNotContain("E=", description);
        }

        [Fact]
        public void CpuSetParserStopsOnInvalidRecordSize()
        {
            byte[] buffer = Enumerable.Repeat((byte)0, 24).ToArray();
            BitConverter.GetBytes(20u).CopyTo(buffer, 0);
            buffer[18] = 1;
            BitConverter.GetBytes(4u).CopyTo(buffer, 20);

            string description = CpuSetRecordParser.DescribeEfficiencyClasses(buffer);

            Assert.Contains("Efficiency classes: 1=1", description);
        }

        [Fact]
        public void SmbiosParserReadsProcessorInformationStrings()
        {
            byte[] formatted = Enumerable.Repeat((byte)0, 0x12).ToArray();
            formatted[0] = 4;
            formatted[1] = 0x12;
            formatted[4] = 1;
            formatted[7] = 2;
            formatted[16] = 3;
            byte[] strings = System.Text.Encoding.ASCII.GetBytes("CPU Socket\0Acme\0Model X\0\0");
            byte[] raw = new byte[8 + formatted.Length + strings.Length];
            BitConverter.GetBytes((uint)(formatted.Length + strings.Length)).CopyTo(raw, 4);
            formatted.CopyTo(raw, 8);
            strings.CopyTo(raw, 8 + formatted.Length);

            CpuSmbiosSnapshot result = CpuSmbiosBackend.Parse(raw);

            Assert.Equal("Available", result.Status);
            Assert.Equal("CPU Socket", result.Socket);
            Assert.Equal("Acme", result.Manufacturer);
            Assert.Equal("Model X", result.Name);
        }

        [Fact]
        public void SmbiosParserRejectsTruncatedWrapper()
        {
            CpuSmbiosSnapshot result = CpuSmbiosBackend.Parse(new byte[7]);

            Assert.NotEqual("Available", result.Status);
            Assert.False(string.IsNullOrWhiteSpace(result.Error));
        }

        [Fact]
        public void SmbiosParserClampsDeclaredLengthToAvailableBuffer()
        {
            byte[] raw = Enumerable.Repeat((byte)0, 12).ToArray();
            BitConverter.GetBytes(uint.MaxValue).CopyTo(raw, 4);

            CpuSmbiosSnapshot result = CpuSmbiosBackend.Parse(raw);

            Assert.NotEqual("Available", result.Status);
            Assert.Contains("Processor Information", result.Error);
        }

        [Theory]
        [InlineData((ushort)0x8664, "X64")]
        [InlineData((ushort)0xAA64, "ARM64")]
        [InlineData((ushort)0x014C, "X86")]
        public void ArchitectureMappingUsesDocumentedMachineValues(ushort machine, string expected)
        {
            Assert.Equal(expected, CpuArchitectureBackend.MapMachine(machine));
        }

        [Fact]
        public void CpuIdentityDoesNotUseProcessBitnessAsHardwareArchitectureFallback()
        {
            var info = new CpuIdentityInfo();

            Assert.Equal("N/A", info.Architecture);
            Assert.NotEqual("x86", info.Architecture, StringComparer.OrdinalIgnoreCase);
            Assert.NotEqual("x64", info.Architecture, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void CpuidFixtureLeavesUnsupportedBranchesUnavailable()
        {
            CpuCpuidSnapshot snapshot = CpuCpuidBackend.ReadForTest((leaf, _) =>
                leaf == 0
                    ? new CpuCpuidBackend.CpuRegisters(0, 0, 0, 0)
                    : leaf == unchecked((int)0x80000000)
                        ? new CpuCpuidBackend.CpuRegisters(0, 0, 0, 0)
                        : throw new InvalidOperationException("Unsupported CPUID leaf was queried."));

            Assert.Contains("0x00000000", snapshot.SupportedLeaves);
            Assert.Equal("N/A", snapshot.Name);
            Assert.Equal("N/A", snapshot.Family);
            Assert.Equal("N/A", snapshot.BaseFrequency);
            Assert.Equal("", snapshot.Error);
        }
    }
}
