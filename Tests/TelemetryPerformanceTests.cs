using GPUControlLab;
using System;
using System.Linq;
using Xunit.Abstractions;
using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class TelemetryPerformanceTests
    {
        private readonly ITestOutputHelper _output;

        public TelemetryPerformanceTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void ClosedTelemetryRefreshReportsDurationAndCount()
        {
            using var backend = new SystemTelemetryBackend();

            backend.Refresh();

            Assert.Equal(1, backend.RefreshCount);
            Assert.True(backend.LastRefreshDurationMs >= 0);
        }

        [Fact]
        public void ConcurrentClosedRefreshesProduceIndependentSnapshots()
        {
            using var backend = new SystemTelemetryBackend();

            System.Threading.Tasks.Parallel.For(0, 8, _ => backend.Refresh());

            Assert.Equal(8, backend.RefreshCount);
            Assert.NotNull(backend.Devices);
        }

        [Fact]
        public async System.Threading.Tasks.Task DisposeCanRaceWithRefreshWithoutThrowing()
        {
            using var backend = new SystemTelemetryBackend();

            System.Threading.Tasks.Task[] operations =
            {
                System.Threading.Tasks.Task.Run(() => backend.Dispose()),
                System.Threading.Tasks.Task.Run(() => backend.Refresh()),
                System.Threading.Tasks.Task.Run(() => backend.Refresh())
            };

            await System.Threading.Tasks.Task.WhenAll(operations);
            Assert.False(backend.IsOpen);
        }

        [Fact]
        public void TelemetryStatusDistinguishesUnsupportedFromStale()
        {
            var unsupported = new SystemTelemetryBackend.DeviceTelemetry();
            var unsupportedMetrics = SystemTelemetryBackend.BuildMetrics(
                unsupported, cpu: true, effectiveClockSource: null,
                updatedAt: System.DateTimeOffset.UtcNow, stale: false);

            Assert.Equal(SystemTelemetryBackend.MetricStatus.UnsupportedByHardware,
                unsupportedMetrics["temperature"].Status);

            var stale = new SystemTelemetryBackend.DeviceTelemetry { TemperatureC = 52.5f };
            var staleMetrics = SystemTelemetryBackend.BuildMetrics(
                stale, cpu: true, effectiveClockSource: null,
                updatedAt: System.DateTimeOffset.UtcNow, stale: true);

            Assert.Equal(SystemTelemetryBackend.MetricStatus.TemporarilyUnavailable,
                staleMetrics["temperature"].Status);
        }

        [Fact]
        public void LiveTelemetryMeasurementRecordsHostSampleWithoutClaimingImprovement()
        {
            if (!OperatingSystem.IsWindows()) return;

            using var backend = new SystemTelemetryBackend();
            if (!backend.Open())
            {
                _output.WriteLine("Live telemetry unavailable: " + backend.LastError);
                return;
            }

            var samples = new System.Collections.Generic.List<double>();
            for (int i = 0; i < 10; i++)
            {
                backend.Refresh();
                samples.Add(backend.LastRefreshDurationMs);
            }

            double medianMs = samples.OrderBy(value => value).ElementAt(samples.Count / 2);
            _output.WriteLine($"Host sample: refreshes={backend.RefreshCount}, medianMs={medianMs:0.###}, lastMs={backend.LastRefreshDurationMs:0.###}, devices={backend.Devices.Count}, sampleKind=single-run");
            Assert.True(backend.RefreshCount >= 11);
            Assert.All(samples, sample => Assert.True(sample >= 0));
        }
    }
}
