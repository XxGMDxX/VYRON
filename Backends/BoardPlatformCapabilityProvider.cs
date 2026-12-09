using System.Collections.Generic;
using GPUControlLab.Core;

namespace GPUControlLab.Backends
{
    internal sealed class BoardPlatformCapabilityProvider : IHardwareCapabilityProvider
    {
        private readonly BoardInfoBackend _board;
        private readonly PciExpressBackend _pcie;
        public string BackendName => "Windows board/firmware inventory";

        public BoardPlatformCapabilityProvider(BoardInfoBackend board, PciExpressBackend pcie)
        {
            _board = board;
            _pcie = pcie;
        }

        public IEnumerable<HardwareDeviceInfo> Detect()
        {
            _board.Refresh();
            _pcie.Refresh();

            var info = new HardwareDeviceInfo
            {
                Key = "motherboard:primary:0",
                Kind = HardwareDeviceKind.Motherboard,
                Vendor = HardwareVendor.Other,
                Name = ((_board.BaseBoardManufacturer + " " + _board.BaseBoardProduct).Trim()),
                Capabilities = HardwareCapability.Identity |
                               HardwareCapability.MotherboardIdentityRead |
                               HardwareCapability.BiosInfoRead |
                               HardwareCapability.PciExpressTopologyRead
            };

            if (string.IsNullOrWhiteSpace(info.Name) || info.Name == "-- --")
                info.Name = "Motherboard / platform";

            if (_pcie.PcieDevices.Count > 0)
                info.Capabilities |= HardwareCapability.PciExpressLinkRead;
            if (_pcie.PlatformControllers.Count > 0)
                info.Capabilities |= HardwareCapability.ChipsetInfoRead;

            info.AddNote("Board: " + _board.BaseBoardManufacturer + " " + _board.BaseBoardProduct);
            info.AddNote("BIOS/UEFI: " + _board.BiosVendor + " " + _board.BiosVersion + " · " + _board.FirmwareMode);
            info.AddNote($"PCI devices: {_pcie.Devices.Count}; PCIe link properties: {_pcie.PcieDevices.Count}");
            yield return info;
        }
    }
}
