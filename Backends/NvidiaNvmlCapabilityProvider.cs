using System;
using System.Collections.Generic;
using GPUControlLab;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class NvidiaNvmlCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly NvmlNative _nvml;
        public string BackendName => "NVIDIA NVML";

        public NvidiaNvmlCapabilityProvider(NvmlNative nvml)
        {
            _nvml = nvml;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_nvml.IsAvailable) return result;

            var ordinals = new Dictionary<string, int>();
            uint count = _nvml.GetDeviceCount(out int countStatus);
            if (countStatus != NvmlNative.Success) return result;

            for (uint index = 0; index < count; index++)
            {
                IntPtr device = _nvml.GetDevice(index, out int handleStatus);
                if (handleStatus != NvmlNative.Success || device == IntPtr.Zero) continue;

                string name = _nvml.GetName(device, out int nameStatus);
                if (nameStatus != NvmlNative.Success || string.IsNullOrWhiteSpace(name))
                    name = "NVIDIA GPU " + index;

                string bucket = HardwareIdentity.Normalize(name);
                int ordinal = ordinals.TryGetValue(bucket, out int n) ? n : 0;
                ordinals[bucket] = ordinal + 1;

                var info = new HardwareDeviceInfo
                {
                    Key = HardwareIdentity.LogicalKey(HardwareDeviceKind.Gpu, HardwareVendor.Nvidia, name, ordinal),
                    Kind = HardwareDeviceKind.Gpu,
                    Vendor = HardwareVendor.Nvidia,
                    Name = name,
                    Capabilities = HardwareCapability.Identity
                };

                if (_nvml.TryGetTemperature(device, out _, out _)) info.Capabilities |= HardwareCapability.TemperatureRead;
                if (_nvml.TryGetClock(device, 0, out _, out _)) info.Capabilities |= HardwareCapability.CoreClockRead;
                if (_nvml.TryGetClock(device, 2, out _, out _)) info.Capabilities |= HardwareCapability.MemoryClockRead;
                if (_nvml.TryGetUtil(device, out _, out _)) info.Capabilities |= HardwareCapability.UtilizationRead;
                if (_nvml.TryGetMemory(device, out _, out _)) info.Capabilities |= HardwareCapability.VramRead;
                if (_nvml.TryGetPower(device, out _, out _)) info.Capabilities |= HardwareCapability.PowerRead;
                if (_nvml.TryGetPowerLimit(device, out _, out _)) info.Capabilities |= HardwareCapability.PowerLimitRead;

                string vbios = _nvml.GetVbiosVersion(device, out int vbiosStatus);
                if (vbiosStatus == NvmlNative.Success && !string.IsNullOrWhiteSpace(vbios) && vbios != "--")
                    info.Capabilities |= HardwareCapability.VbiosRead;

                if (_nvml.TryGetNumFans(device, out uint fanCount, out _) && fanCount > 0)
                {
                    if (_nvml.CanReadFanSpeed) info.Capabilities |= HardwareCapability.FanPwmRead;
                    if (_nvml.CanWriteFanSpeed) info.Capabilities |= HardwareCapability.FanPwmWrite;
                    if (_nvml.CanRestoreFanDefault) info.Capabilities |= HardwareCapability.FanAutoRestore;
                    if (_nvml.CanWriteFanSpeed && _nvml.CanRestoreFanDefault)
                        info.Capabilities |= HardwareCapability.FanCurve;
                }

                if (_nvml.CanReadCoreOffset) info.Capabilities |= HardwareCapability.CoreClockOffsetRead;
                if (_nvml.CanWriteCoreOffset) info.Capabilities |= HardwareCapability.CoreClockOffsetWrite;
                if (_nvml.CanReadMemoryOffset) info.Capabilities |= HardwareCapability.MemoryClockOffsetRead;
                if (_nvml.CanWriteMemoryOffset) info.Capabilities |= HardwareCapability.MemoryClockOffsetWrite;

                result.Add(info);
            }

            return result;
        }
    }
}
