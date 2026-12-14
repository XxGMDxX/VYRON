using System;
using System.Collections.Generic;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class CpuIdentityCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly CpuIdentityInfo _identity;

        public string BackendName => "Windows CPU discovery";

        public CpuIdentityCapabilityProvider(CpuIdentityInfo identity)
        {
            _identity = identity;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            if (_identity == null ||
                (IsUnavailable(_identity.Name) && IsUnavailable(_identity.LogicalProcessors)))
                return Array.Empty<HardwareDeviceInfo>();

            HardwareVendor vendor = HardwareIdentity.DetectVendor(_identity.Manufacturer);
            var device = new HardwareDeviceInfo
            {
                Key = "cpu:system:0",
                Kind = HardwareDeviceKind.Cpu,
                Vendor = vendor,
                Name = IsUnavailable(_identity.Name) ? "CPU" : _identity.Name,
                Capabilities = HardwareCapability.Identity
            };

            AddStatusNote(device, "CPUID", _identity.CpuidStatus);
            AddStatusNote(device, "WMI", _identity.WmiStatus);
            AddStatusNote(device, "SMBIOS", _identity.SmbiosStatus);
            AddStatusNote(device, "Windows topology", _identity.TopologyStatus);
            foreach (string conflict in _identity.Conflicts)
                device.AddNote(conflict);

            return new[] { device };
        }

        private static bool IsUnavailable(string value) =>
            string.IsNullOrWhiteSpace(value) || string.Equals(value, "N/A", StringComparison.OrdinalIgnoreCase);

        private static void AddStatusNote(HardwareDeviceInfo device, string source, string status)
        {
            if (!string.IsNullOrWhiteSpace(status) &&
                !string.Equals(status, "Available", StringComparison.OrdinalIgnoreCase))
                device.AddNote(source + " status: " + status + ".");
        }
    }
}
