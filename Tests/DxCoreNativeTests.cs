using GPUControlLab;
using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class DxCoreNativeTests
    {
        [Fact]
        public void Dxcore_probe_is_optional_and_releases_snapshot()
        {
            using var dxcore = new DxCoreNative();
            bool initialized = dxcore.Initialize(out string message);
            Assert.False(string.IsNullOrWhiteSpace(message));
            if (initialized)
            {
                Assert.True(dxcore.IsInitialized);
                Assert.True(dxcore.AdapterCount == -1);
            }
        }
    }
}
