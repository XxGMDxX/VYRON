using System.Collections.Generic;
using GPUControlLab;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class NvidiaNvapiCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly NvapiDirect _nvapi;
        public string BackendName => "NVIDIA NVAPI";

        public NvidiaNvapiCapabilityProvider(NvapiDirect nvapi)
        {
            _nvapi = nvapi;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            var result = new List<HardwareDeviceInfo>();
            if (!_nvapi.IsAvailable) return result;

            var ordinals = new Dictionary<string, int>();
            for (int index = 0; index < _nvapi.GpuCount; index++)
            {
                string name = _nvapi.GetName(index);
                if (string.IsNullOrWhiteSpace(name) || name == "--")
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
                    Capabilities = HardwareCapability.Identity | HardwareCapability.FanCurve
                };

                if (_nvapi.TryGetFanState(index, out NvapiDirect.FanState state, out _))
                {
                    if (state.Rpm > 0 || _nvapi.CanReadLegacyTach)
                        info.Capabilities |= HardwareCapability.FanRpmRead;
                    info.Capabilities |= HardwareCapability.FanPwmRead;
                    if (_nvapi.CanWriteFanControl)
                        info.Capabilities |= HardwareCapability.FanPwmWrite | HardwareCapability.FanAutoRestore;
                }
                else if (_nvapi.CanReadLegacyTach)
                {
                    info.Capabilities |= HardwareCapability.FanRpmRead;
                }

                result.Add(info);
            }

            return result;
        }
    }
}
