using GPUControlLab;
using System;
using System.IO;
using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class IntelIgclNativeTests
    {
        [Fact]
        public void Igcl_probe_is_optional_and_read_only()
        {
            using var igcl = new IntelIgclNative();
            bool initialized = igcl.Initialize(out string message);

            Assert.False(string.IsNullOrWhiteSpace(message));
            if (File.Exists(Path.Combine(Environment.SystemDirectory, "ControlLib.dll")))
                Assert.True(initialized, message);
            if (!initialized)
                return;

            Assert.True(igcl.IsInitialized);
            foreach (IntelIgclNative.Adapter adapter in igcl.Adapters)
            {
                Assert.False(string.IsNullOrWhiteSpace(adapter.Name));
                Assert.Equal(0x8086u, adapter.VendorId);
            }
        }

        [Fact]
        public void Telemetry_deltas_reject_counter_reset_and_calculate_real_values()
        {
            var previous = new IntelIgclNative.TelemetrySnapshot
            {
                TimestampSeconds = 10, EnergyJoules = 100, GlobalActivitySeconds = 2
            };
            var current = new IntelIgclNative.TelemetrySnapshot
            {
                TimestampSeconds = 12, EnergyJoules = 130, GlobalActivitySeconds = 3
            };
            Assert.True(IntelIgclNative.TryCalculatePowerWatts(previous, current, out double watts));
            Assert.Equal(15, watts, 6);
            Assert.True(IntelIgclNative.TryCalculateActivityPercent(previous, current, out double activity));
            Assert.Equal(50, activity, 6);

            current.EnergyJoules = 20;
            Assert.False(IntelIgclNative.TryCalculatePowerWatts(previous, current, out _));
        }
    }
}
