using System.Collections.Generic;

namespace GPUControlLab.Core
{
    internal interface IHardwareCapabilityProvider
    {
        string BackendName { get; }
        IEnumerable<HardwareDeviceInfo> Detect();
    }
}
