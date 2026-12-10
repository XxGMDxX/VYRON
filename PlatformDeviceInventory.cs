using System;
using System.Collections.Generic;
using System.Management;
using System.Text;

namespace GPUControlLab
{
    /// <summary>One-shot, read-only inventory used to identify OEM EC/USB paths.</summary>
    internal sealed class PlatformDeviceInventory
    {
        public string CollectReport()
        {
            var rows = new List<string>();
            AddPnpRows(rows);
            AddDrivers(rows);

            var sb = new StringBuilder();
            sb.AppendLine("=== WINDOWS OEM / EC / USB INVENTORY (READ-ONLY) ===");
            sb.AppendLine("Purpose: locate candidate EC, ACPI, SMBus, USB and OEM fan-control devices.");
            sb.AppendLine("This inventory does not access registers or send hardware commands.");
            sb.AppendLine();
            if (rows.Count == 0) sb.AppendLine("No matching platform devices were returned by WMI.");
            else foreach (string row in rows) sb.AppendLine(row);
            return sb.ToString();
        }

        private static void AddPnpRows(List<string> rows)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, Manufacturer, PNPDeviceID, PNPClass, Service, Status " +
                    "FROM Win32_PnPEntity WHERE Present=TRUE");
                using ManagementObjectCollection devices = searcher.Get();
                foreach (ManagementObject device in devices)
                {
                    string id = Text(device["PNPDeviceID"]);
                    string name = Text(device["Name"]);
                    string cls = Text(device["PNPClass"]);
                    string service = Text(device["Service"]);
                    string haystack = (id + " " + name + " " + cls + " " + service).ToUpperInvariant();
                    if (!haystack.Contains("ACPI") && !haystack.Contains("EC") &&
                        !haystack.Contains("SMBUS") && !haystack.Contains("USB") &&
                        !haystack.Contains("DELL") && !haystack.Contains("OMCI") &&
                        !haystack.Contains("I2C")) continue;

                    rows.Add($"PNP | {name} | Manufacturer={Text(device["Manufacturer"])} | Class={cls} | Service={service} | ID={id}");
                }
            }
            catch (Exception ex)
            {
                rows.Add("PNP query unavailable: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void AddDrivers(List<string> rows)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, DisplayName, State, PathName FROM Win32_SystemDriver");
                using ManagementObjectCollection drivers = searcher.Get();
                foreach (ManagementObject driver in drivers)
                {
                    string value = (Text(driver["Name"]) + " " + Text(driver["DisplayName"]) + " " + Text(driver["PathName"])).ToUpperInvariant();
                    if (!value.Contains("DELL") && !value.Contains("OMCI") && !value.Contains("EC") &&
                        !value.Contains("ACPI") && !value.Contains("SMBUS") && !value.Contains("I2C")) continue;
                    rows.Add($"DRIVER | {Text(driver["Name"])} | {Text(driver["DisplayName"])} | State={Text(driver["State"])} | Path={Text(driver["PathName"])}");
                }
            }
            catch (Exception ex)
            {
                rows.Add("Driver query unavailable: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static string Text(object value) => value == null ? "N/A" : value.ToString().Trim();
    }
}
