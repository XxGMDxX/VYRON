using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace GPUControlLab
{
    internal sealed class PciExpressBackend
    {
        public sealed class PciDeviceInfo
        {
            public string InstanceId = "";
            public string Name = "Unknown PCI device";
            public string Manufacturer = "--";
            public string ClassName = "--";
            public string Location = "--";
            public string HardwareId = "--";
            public string VendorDeviceId = "--";
            public uint? DeviceType;
            public uint? CurrentLinkSpeedCode;
            public uint? CurrentLinkWidth;
            public uint? MaxLinkSpeedCode;
            public uint? MaxLinkWidth;

            public bool HasPcieLink => CurrentLinkSpeedCode.HasValue || CurrentLinkWidth.HasValue || MaxLinkSpeedCode.HasValue || MaxLinkWidth.HasValue;
            public string DeviceTypeText => FormatDeviceType(DeviceType);
            public string CurrentLinkText => FormatLink(CurrentLinkSpeedCode, CurrentLinkWidth);
            public string MaxLinkText => FormatLink(MaxLinkSpeedCode, MaxLinkWidth);
            public bool IsInfrastructure => IsInfrastructureDevice(this);
            public bool IsCompactVisible => !IsInfrastructure && IsUsefulEndpoint(this);
        }

        private readonly List<PciDeviceInfo> _devices = new List<PciDeviceInfo>();
        public IReadOnlyList<PciDeviceInfo> Devices => _devices;
        public IReadOnlyList<PciDeviceInfo> PcieDevices => _devices.Where(d => d.HasPcieLink).ToList();
        public IReadOnlyList<PciDeviceInfo> PlatformControllers => _devices.Where(IsPlatformController).ToList();
        public string LastError { get; private set; } = "";
        public DateTime LastRefresh { get; private set; }

        public bool Refresh()
        {
            _devices.Clear();
            IntPtr infoSet = IntPtr.Zero;
            try
            {
                infoSet = SetupDiGetClassDevs(IntPtr.Zero, "PCI", IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
                if (infoSet == INVALID_HANDLE_VALUE)
                    throw new InvalidOperationException("SetupDiGetClassDevs(PCI) failed: " + Marshal.GetLastWin32Error());

                uint index = 0;
                while (true)
                {
                    var devInfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                    if (!SetupDiEnumDeviceInfo(infoSet, index, ref devInfo))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == ERROR_NO_MORE_ITEMS) break;
                        index++;
                        continue;
                    }

                    string instance = GetInstanceId(infoSet, ref devInfo);
                    string friendly = GetRegistryString(infoSet, ref devInfo, SPDRP_FRIENDLYNAME);
                    string desc = GetRegistryString(infoSet, ref devInfo, SPDRP_DEVICEDESC);
                    string hardwareIds = GetRegistryString(infoSet, ref devInfo, SPDRP_HARDWAREID);

                    var item = new PciDeviceInfo
                    {
                        InstanceId = instance,
                        Name = FirstNonEmpty(friendly, desc, instance, "Unknown PCI device"),
                        Manufacturer = FirstNonEmpty(GetRegistryString(infoSet, ref devInfo, SPDRP_MFG), "--"),
                        ClassName = FirstNonEmpty(GetRegistryString(infoSet, ref devInfo, SPDRP_CLASS), "--"),
                        Location = FirstNonEmpty(GetRegistryString(infoSet, ref devInfo, SPDRP_LOCATION_INFORMATION), "--"),
                        HardwareId = FirstNonEmpty(hardwareIds, "--"),
                        VendorDeviceId = ParseVendorDeviceId(hardwareIds, instance),
                        DeviceType = GetPciUInt(infoSet, ref devInfo, 1),
                        CurrentLinkSpeedCode = GetPciUInt(infoSet, ref devInfo, 9),
                        CurrentLinkWidth = GetPciUInt(infoSet, ref devInfo, 10),
                        MaxLinkSpeedCode = GetPciUInt(infoSet, ref devInfo, 11),
                        MaxLinkWidth = GetPciUInt(infoSet, ref devInfo, 12)
                    };

                    _devices.Add(item);
                    index++;
                }

                _devices.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                LastError = "";
                LastRefresh = DateTime.Now;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                LastRefresh = DateTime.Now;
                return false;
            }
            finally
            {
                if (infoSet != IntPtr.Zero && infoSet != INVALID_HANDLE_VALUE)
                    SetupDiDestroyDeviceInfoList(infoSet);
            }
        }

        public bool RefreshLinkStates()
        {
            // Fast path for live UI: keep the same PciDeviceInfo objects so ListView rows
            // can be updated in place instead of being destroyed/recreated every second.
            if (_devices.Count == 0) return Refresh();

            IntPtr infoSet = IntPtr.Zero;
            try
            {
                var byInstance = _devices
                    .Where(d => !string.IsNullOrWhiteSpace(d.InstanceId))
                    .ToDictionary(d => d.InstanceId, StringComparer.OrdinalIgnoreCase);

                infoSet = SetupDiGetClassDevs(IntPtr.Zero, "PCI", IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
                if (infoSet == INVALID_HANDLE_VALUE)
                    throw new InvalidOperationException("SetupDiGetClassDevs(PCI) failed: " + Marshal.GetLastWin32Error());

                uint index = 0;
                int seen = 0;
                while (true)
                {
                    var devInfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                    if (!SetupDiEnumDeviceInfo(infoSet, index, ref devInfo))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == ERROR_NO_MORE_ITEMS) break;
                        index++;
                        continue;
                    }

                    string instance = GetInstanceId(infoSet, ref devInfo);
                    if (!string.IsNullOrWhiteSpace(instance) && byInstance.TryGetValue(instance, out PciDeviceInfo item))
                    {
                        // A transiently unavailable property must not erase the last
                        // usable reading; this is common on older mobile GPUs.
                        uint? currentSpeed = GetPciUInt(infoSet, ref devInfo, 9);
                        uint? currentWidth = GetPciUInt(infoSet, ref devInfo, 10);
                        if (currentSpeed.HasValue) item.CurrentLinkSpeedCode = currentSpeed;
                        if (currentWidth.HasValue) item.CurrentLinkWidth = currentWidth;
                        // Max values normally do not change, but refresh them when Windows exposes them.
                        uint? maxSpeed = GetPciUInt(infoSet, ref devInfo, 11);
                        uint? maxWidth = GetPciUInt(infoSet, ref devInfo, 12);
                        if (maxSpeed.HasValue) item.MaxLinkSpeedCode = maxSpeed;
                        if (maxWidth.HasValue) item.MaxLinkWidth = maxWidth;
                        seen++;
                    }
                    index++;
                }

                // Hot-plug/topology changes are uncommon. If the count no longer matches,
                // rebuild once so the cache stays correct.
                if (seen < Math.Max(1, _devices.Count / 2))
                    return Refresh();

                LastError = "";
                LastRefresh = DateTime.Now;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                LastRefresh = DateTime.Now;
                return false;
            }
            finally
            {
                if (infoSet != IntPtr.Zero && infoSet != INVALID_HANDLE_VALUE)
                    SetupDiDestroyDeviceInfoList(infoSet);
            }
        }

        public PciDeviceInfo FindLikelyDisplayDevice(string gpuName)
        {
            string wanted = (gpuName ?? "").Trim();
            var candidates = _devices.Where(d =>
                d.ClassName.IndexOf("display", StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Name.IndexOf("geforce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Name.IndexOf("quadro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Name.IndexOf("tesla", StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Name.IndexOf("radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Name.IndexOf("arc", StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Name.IndexOf("iris", StringComparison.OrdinalIgnoreCase) >= 0 ||
                d.Name.IndexOf("uhd graphics", StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            if (candidates.Count == 0) return null;
            if (string.IsNullOrWhiteSpace(wanted)) return candidates.FirstOrDefault(d => d.HasPcieLink) ?? candidates[0];

            string[] ignored = { "nvidia", "geforce", "amd", "radeon", "intel", "graphics", "gpu", "series" };
            string[] tokens = wanted.ToLowerInvariant()
                .Replace("(r)", " ").Replace("(tm)", " ")
                .Split(new[] { ' ', '-', '_', '/', '(', ')' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 3 && !ignored.Contains(t))
                .Distinct()
                .ToArray();

            PciDeviceInfo best = null;
            int bestScore = -1;
            foreach (var candidate in candidates)
            {
                string name = candidate.Name.ToLowerInvariant();
                int score = tokens.Count(t => name.Contains(t));
                if (candidate.HasPcieLink) score += 1;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
            return best;
        }

        public string StatusText(bool onlyExpress = false)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== WINDOWS PCI / PCI EXPRESS INVENTORY ===");
            sb.AppendLine($"Devices: {_devices.Count} | PCIe link properties: {_devices.Count(d => d.HasPcieLink)} | Refreshed: {LastRefresh:HH:mm:ss}");
            if (!string.IsNullOrWhiteSpace(LastError)) sb.AppendLine("LastError: " + LastError);
            sb.AppendLine();

            IEnumerable<PciDeviceInfo> list = onlyExpress ? _devices.Where(d => d.HasPcieLink) : _devices;
            foreach (var d in list)
            {
                sb.AppendLine(d.Name);
                sb.AppendLine($"  Vendor: {d.Manufacturer}");
                sb.AppendLine($"  Class/Type: {d.ClassName} / {d.DeviceTypeText}");
                sb.AppendLine($"  Current: {d.CurrentLinkText}");
                sb.AppendLine($"  Maximum: {d.MaxLinkText}");
                sb.AppendLine($"  Location: {d.Location}");
                sb.AppendLine($"  PCI ID: {d.VendorDeviceId}");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        public static string FormatLink(uint? speedCode, uint? width)
        {
            if (!speedCode.HasValue && !width.HasValue) return "--";
            string gen = speedCode.HasValue ? SpeedCodeToGeneration(speedCode.Value) : "PCIe ?";
            string rate = speedCode.HasValue ? SpeedCodeToRate(speedCode.Value) : "? GT/s";
            string lanes = width.HasValue && width.Value > 0 ? "x" + width.Value : "x?";
            return $"{gen} {lanes} · {rate}";
        }

        private static string SpeedCodeToGeneration(uint code) => code switch
        {
            1 => "PCIe 1.0",
            2 => "PCIe 2.0",
            3 => "PCIe 3.0",
            4 => "PCIe 4.0",
            5 => "PCIe 5.0",
            6 => "PCIe 6.0",
            _ => "PCIe gen " + code
        };

        private static string SpeedCodeToRate(uint code) => code switch
        {
            1 => "2.5 GT/s",
            2 => "5.0 GT/s",
            3 => "8.0 GT/s",
            4 => "16.0 GT/s",
            5 => "32.0 GT/s",
            6 => "64.0 GT/s",
            _ => code + " (encoded)"
        };

        private static string FormatDeviceType(uint? type)
        {
            if (!type.HasValue) return "--";
            return type.Value switch
            {
                0 => "Conventional PCI",
                1 => "PCI-X",
                2 => "PCIe endpoint",
                3 => "PCIe legacy endpoint",
                4 => "PCIe Root Complex integrated endpoint",
                5 => "PCIe treated as PCI",
                6 => "PCI bridge",
                7 => "PCI-X bridge",
                8 => "PCIe Root Port",
                9 => "PCIe upstream switch port",
                10 => "PCIe downstream switch port",
                11 => "PCIe-to-PCI-X bridge",
                12 => "PCI-X-to-PCIe bridge",
                13 => "PCIe bridge treated as PCI",
                14 => "PCIe event collector",
                _ => "Type " + type.Value
            };
        }

        private static bool IsInfrastructureDevice(PciDeviceInfo d)
        {
            string name = (d.Name ?? "").Trim().ToLowerInvariant();
            string cls = (d.ClassName ?? "").Trim().ToLowerInvariant();

            // Bridges, root ports and generic host/platform entries create most of the noise
            // seen in Device Manager/SetupAPI and are hidden in compact mode.
            if (d.DeviceType.HasValue && d.DeviceType.Value >= 6 && d.DeviceType.Value <= 14)
                return true;

            if (name == "amd pci" || name == "pci express root complex" ||
                name.Contains("puente pci a pci") || name.Contains("pci-to-pci bridge") ||
                name.Contains("puente pci de cpu host") || name.Contains("cpu host bridge") ||
                name.Contains("root port") || name.Contains("root complex") ||
                name.Contains("upstream switch port") || name.Contains("downstream switch port"))
                return true;

            // Generic system-device rows without a useful endpoint identity stay available
            // under "Mostrar internos", but do not clutter the default view.
            if ((cls.Contains("system") || cls.Contains("sistema")) && !d.HasPcieLink)
                return true;

            return false;
        }

        private static bool IsUsefulEndpoint(PciDeviceInfo d)
        {
            string text = ((d.Name ?? "") + " " + (d.ClassName ?? "")).ToLowerInvariant();

            if (d.HasPcieLink) return true;

            // Keep a small set of useful motherboard controllers even when Windows does not
            // expose link properties for them.
            return text.Contains("smbus") || text.Contains("sata") || text.Contains("nvme") ||
                   text.Contains("ethernet") || text.Contains("network") || text.Contains("wi-fi") ||
                   text.Contains("wireless") || text.Contains("usb") || text.Contains("audio") ||
                   text.Contains("display") || text.Contains("radeon") || text.Contains("geforce") ||
                   text.Contains("quadro") || text.Contains("arc") || text.Contains("graphics");
        }

        private static bool IsPlatformController(PciDeviceInfo d)
        {
            string text = (d.Name + " " + d.ClassName).ToLowerInvariant();
            return text.Contains("smbus") || text.Contains("lpc") || text.Contains("isa bridge") ||
                   text.Contains("host bridge") || text.Contains("root port") || text.Contains("root complex") ||
                   text.Contains("chipset") || text.Contains("pch") || text.Contains("system device") ||
                   text.Contains("system devices") || text.Contains("i/o controller") || text.Contains("io controller");
        }

        private static string ParseVendorDeviceId(string hardwareIds, string instance)
        {
            string text = FirstNonEmpty(hardwareIds, instance, "");
            int ven = text.IndexOf("VEN_", StringComparison.OrdinalIgnoreCase);
            int dev = text.IndexOf("DEV_", StringComparison.OrdinalIgnoreCase);
            if (ven >= 0 && dev >= 0 && ven + 8 <= text.Length && dev + 8 <= text.Length)
            {
                string v = text.Substring(ven + 4, 4).ToUpperInvariant();
                string d = text.Substring(dev + 4, 4).ToUpperInvariant();
                return $"VEN_{v}&DEV_{d}";
            }
            return "--";
        }

        private static uint? GetPciUInt(IntPtr infoSet, ref SP_DEVINFO_DATA devInfo, uint pid)
        {
            var key = new DEVPROPKEY
            {
                fmtid = new Guid("3AB22E31-8264-4B4E-9AF5-A8D2D8E33E62"),
                pid = pid
            };
            byte[] buffer = new byte[16];
            if (!SetupDiGetDeviceProperty(infoSet, ref devInfo, ref key, out uint propertyType, buffer, (uint)buffer.Length, out uint required, 0))
                return null;
            if (required >= 4) return BitConverter.ToUInt32(buffer, 0);
            if (required >= 1) return buffer[0];
            return null;
        }

        private static string GetInstanceId(IntPtr infoSet, ref SP_DEVINFO_DATA devInfo)
        {
            var sb = new StringBuilder(1024);
            return SetupDiGetDeviceInstanceId(infoSet, ref devInfo, sb, sb.Capacity, out _) ? sb.ToString() : "";
        }

        private static string GetRegistryString(IntPtr infoSet, ref SP_DEVINFO_DATA devInfo, uint property)
        {
            byte[] buffer = new byte[4096];
            if (!SetupDiGetDeviceRegistryProperty(infoSet, ref devInfo, property, out _, buffer, (uint)buffer.Length, out uint required))
                return "";
            if (required < 2) return "";

            string raw = Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(required, (uint)buffer.Length));
            string[] parts = raw.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? string.Join(" | ", parts) : "";
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            return "";
        }

        private const uint DIGCF_PRESENT = 0x00000002;
        private const uint DIGCF_ALLCLASSES = 0x00000004;
        private const uint SPDRP_DEVICEDESC = 0x00000000;
        private const uint SPDRP_HARDWAREID = 0x00000001;
        private const uint SPDRP_CLASS = 0x00000007;
        private const uint SPDRP_MFG = 0x0000000B;
        private const uint SPDRP_FRIENDLYNAME = 0x0000000C;
        private const uint SPDRP_LOCATION_INFORMATION = 0x0000000D;
        private const int ERROR_NO_MORE_ITEMS = 259;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(IntPtr ClassGuid, string Enumerator, IntPtr hwndParent, uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr DeviceInfoSet, uint MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInstanceId(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, StringBuilder DeviceInstanceId, int DeviceInstanceIdSize, out int RequiredSize);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, uint Property, out uint PropertyRegDataType, byte[] PropertyBuffer, uint PropertyBufferSize, out uint RequiredSize);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceProperty(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref DEVPROPKEY PropertyKey, out uint PropertyType, byte[] PropertyBuffer, uint PropertyBufferSize, out uint RequiredSize, uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);
    }
}
