using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace GPUControlLab
{
    internal sealed class BoardInfoBackend
    {
        public string BaseBoardManufacturer { get; private set; } = "--";
        public string BaseBoardProduct { get; private set; } = "--";
        public string BaseBoardVersion { get; private set; } = "--";
        public string SystemManufacturer { get; private set; } = "--";
        public string SystemProductName { get; private set; } = "--";
        public string SystemFamily { get; private set; } = "--";
        public string SystemSku { get; private set; } = "--";
        public string BiosVendor { get; private set; } = "--";
        public string BiosVersion { get; private set; } = "--";
        public string BiosReleaseDate { get; private set; } = "--";
        public string FirmwareMode { get; private set; } = "Unknown";
        public string LastError { get; private set; } = "";

        public void Refresh()
        {
            try
            {
                using RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS", false);
                if (key != null)
                {
                    BaseBoardManufacturer = ReadValue(key, "BaseBoardManufacturer");
                    BaseBoardProduct = ReadValue(key, "BaseBoardProduct");
                    BaseBoardVersion = ReadValue(key, "BaseBoardVersion");
                    SystemManufacturer = ReadValue(key, "SystemManufacturer");
                    SystemProductName = ReadValue(key, "SystemProductName");
                    SystemFamily = ReadValue(key, "SystemFamily");
                    SystemSku = ReadValue(key, "SystemSKU");
                    BiosVendor = ReadValue(key, "BIOSVendor");
                    BiosVersion = ReadValue(key, "BIOSVersion");
                    BiosReleaseDate = ReadValue(key, "BIOSReleaseDate");
                }

                FirmwareMode = ReadFirmwareMode();
                LastError = "";
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
        }

        public string StatusText(PciExpressBackend pcie, MotherboardPawnBackend motherboard)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON MOTHERBOARD / PLATFORM ===");
            sb.AppendLine($"Board: {BaseBoardManufacturer} {BaseBoardProduct}".Trim());
            sb.AppendLine($"Board version: {BaseBoardVersion}");
            sb.AppendLine($"System: {SystemManufacturer} {SystemProductName}".Trim());
            if (!IsEmpty(SystemFamily)) sb.AppendLine($"Family: {SystemFamily}");
            if (!IsEmpty(SystemSku)) sb.AppendLine($"SKU: {SystemSku}");
            sb.AppendLine($"BIOS/UEFI vendor: {BiosVendor}");
            sb.AppendLine($"BIOS/UEFI version: {BiosVersion}");
            sb.AppendLine($"BIOS/UEFI date: {BiosReleaseDate}");
            sb.AppendLine($"Firmware boot mode: {FirmwareMode}");

            if (pcie != null)
            {
                sb.AppendLine();
                sb.AppendLine("Chipset / platform controllers:");
                var controllers = pcie.PlatformControllers.Take(12).ToList();
                if (controllers.Count == 0)
                    sb.AppendLine("  --");
                else
                    foreach (var c in controllers)
                        sb.AppendLine($"  - {c.Name} [{c.VendorDeviceId}]");
            }

            if (motherboard != null)
            {
                sb.AppendLine();
                sb.AppendLine("LibreHardwareMonitor / Super I/O tree:");
                var names = motherboard.HardwareNames.Take(16).ToList();
                if (names.Count == 0)
                    sb.AppendLine("  --");
                else
                    foreach (string name in names)
                        sb.AppendLine("  - " + name);
            }

            if (!string.IsNullOrWhiteSpace(LastError))
            {
                sb.AppendLine();
                sb.AppendLine("Board info error: " + LastError);
            }

            return sb.ToString();
        }

        private static string ReadValue(RegistryKey key, string name)
        {
            object value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value == null) return "--";
            if (value is string[] strings)
                return strings.Length == 0 ? "--" : string.Join(" / ", strings.Where(s => !string.IsNullOrWhiteSpace(s)));
            string text = Convert.ToString(value)?.Trim();
            return string.IsNullOrWhiteSpace(text) ? "--" : text;
        }

        private static bool IsEmpty(string value) => string.IsNullOrWhiteSpace(value) || value == "--";

        private static string ReadFirmwareMode()
        {
            try
            {
                if (GetFirmwareType(out FirmwareType type))
                {
                    return type switch
                    {
                        FirmwareType.Bios => "Legacy BIOS",
                        FirmwareType.Uefi => "UEFI",
                        FirmwareType.Max => "Maximum/unknown",
                        _ => "Unknown"
                    };
                }
            }
            catch { }
            return "Unknown";
        }

        private enum FirmwareType : uint
        {
            Unknown = 0,
            Bios = 1,
            Uefi = 2,
            Max = 3
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFirmwareType(out FirmwareType FirmwareType);
    }
}
