using GPUControlLab;
using System;
using System.IO;
using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class IntelLevelZeroNativeTests
    {
        [Fact]
        public void Sysman_probe_is_optional_and_read_only()
        {
            using var levelZero = new IntelLevelZeroNative();
            bool initialized = levelZero.Initialize(out string message);
            Assert.False(string.IsNullOrWhiteSpace(message));
            if (initialized)
            {
                Assert.True(levelZero.IsInitialized);
                Assert.True(levelZero.DriverCount >= 0);
                Assert.True(levelZero.DeviceCount >= 0);
            }
        }
    }
}
