using System;
using System.Collections.Generic;
using System.Management;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using GPUControlLab.Core;

namespace GPUControlLab
{
    /// <summary>
    /// Read-only Windows adapter discovery. It supplies identity and driver metadata
    /// when a vendor runtime is absent; it never treats WMI as a sensor backend.
    /// </summary>
    internal sealed class WindowsGpuDiscovery
    {
        private static readonly Regex PciId = new Regex(
            @"VEN_(?<vendor>[0-9A-F]{4})&DEV_(?<device>[0-9A-F]{4})(?:&SUBSYS_(?<subsystem>[0-9A-F]{8}))?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal sealed class Adapter
        {
            public string Name { get; set; } = "Unknown GPU";
            public string PnpDeviceId { get; set; } = "";
            public string VendorId { get; set; } = "";
            public string DeviceId { get; set; } = "";
            public string SubsystemId { get; set; } = "";
            public string DriverVersion { get; set; } = "";
            public string VideoProcessor { get; set; } = "";
            public ulong AdapterRamBytes { get; set; }
            public string Status { get; set; } = "";
            public string Luid { get; set; } = "";
            public ulong DedicatedVideoMemoryBytes { get; set; }
            public ulong SharedSystemMemoryBytes { get; set; }
            public uint DxgiFlags { get; set; }
            public bool IsSoftware { get; set; }
            public bool IsPci => !string.IsNullOrWhiteSpace(VendorId);

            public string StableKey()
            {
                string identity = !string.IsNullOrWhiteSpace(PnpDeviceId)
                    ? PnpDeviceId
                    : !string.IsNullOrWhiteSpace(Luid)
                    ? "LUID:" + Luid
                    : VendorId + ":" + DeviceId + ":" + SubsystemId + ":" + Name;
                return "gpu:windows:" + HardwareIdentity.Normalize(identity);
            }

            public bool HasDxgiIdentity => !string.IsNullOrWhiteSpace(Luid);
        }

        public IReadOnlyList<Adapter> Discover()
        {
            var result = new List<Adapter>();
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, PNPDeviceID, DriverVersion, VideoProcessor, AdapterRAM, Status " +
                    "FROM Win32_VideoController");
                using ManagementObjectCollection rows = searcher.Get();
                foreach (ManagementObject row in rows)
                {
                    string pnp = Text(row["PNPDeviceID"]);
                    Match match = PciId.Match(pnp);
                    result.Add(new Adapter
                    {
                        Name = Text(row["Name"], "Unknown GPU"),
                        PnpDeviceId = pnp,
                        VendorId = Hex(match, "vendor"),
                        DeviceId = Hex(match, "device"),
                        SubsystemId = Hex(match, "subsystem"),
                        DriverVersion = Text(row["DriverVersion"]),
                        VideoProcessor = Text(row["VideoProcessor"]),
                        AdapterRamBytes = Unsigned(row["AdapterRAM"]),
                        Status = Text(row["Status"])
                    });
                }
            }
            catch
            {
                // Discovery is optional. Vendor backends and LHM remain independent.
            }

            foreach (Adapter dxgi in DiscoverDxgi())
            {
                HardwareVendor vendor = VendorFromPci(dxgi.VendorId, dxgi.Name);
                var matches = result.FindAll(existing =>
                    WindowsGpuDiscovery.VendorFromPci(existing.VendorId, existing.Name) == vendor &&
                    HardwareIdentity.Normalize(existing.Name) == HardwareIdentity.Normalize(dxgi.Name));
                if (matches.Count == 1)
                {
                    Adapter existing = matches[0];
                    existing.Luid = dxgi.Luid;
                    existing.DedicatedVideoMemoryBytes = dxgi.DedicatedVideoMemoryBytes;
                    existing.SharedSystemMemoryBytes = dxgi.SharedSystemMemoryBytes;
                    existing.DxgiFlags = dxgi.DxgiFlags;
                    existing.IsSoftware = dxgi.IsSoftware;
                    if (existing.AdapterRamBytes == 0) existing.AdapterRamBytes = dxgi.AdapterRamBytes;
                }
                else
                {
                    result.Add(dxgi);
                }
            }

            return result;
        }

        private static IReadOnlyList<Adapter> DiscoverDxgi()
        {
            var result = new List<Adapter>();
            IntPtr factory = IntPtr.Zero;
            try
            {
                Guid iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                if (CreateDXGIFactory1(iidFactory1, out factory) < 0 || factory == IntPtr.Zero)
                    return result;
                IntPtr factoryVtable = Marshal.ReadIntPtr(factory);
                var enumAdapters = Marshal.GetDelegateForFunctionPointer<EnumAdapters1Delegate>(Marshal.ReadIntPtr(factoryVtable, 12 * IntPtr.Size));
                for (uint index = 0; ; index++)
                {
                    IntPtr adapter = IntPtr.Zero;
                    int hr = enumAdapters(factory, index, out adapter);
                    if (hr < 0 || adapter == IntPtr.Zero) break;
                    try
                    {
                        IntPtr vtable = Marshal.ReadIntPtr(adapter);
                        var getDesc = Marshal.GetDelegateForFunctionPointer<GetDesc1Delegate>(Marshal.ReadIntPtr(vtable, 12 * IntPtr.Size));
                        var desc = new DxgiAdapterDesc1();
                        if (getDesc(adapter, ref desc) >= 0)
                        {
                            string name = (desc.Description ?? "").TrimEnd('\0', ' ');
                            string vendor = desc.VendorId.ToString("X4");
                            string device = desc.DeviceId.ToString("X4");
                            result.Add(new Adapter
                            {
                                Name = string.IsNullOrWhiteSpace(name) ? "Unknown DXGI adapter" : name,
                                VendorId = vendor, DeviceId = device,
                                SubsystemId = desc.SubSysId.ToString("X8"),
                                Luid = desc.AdapterLuid.ToString("X16"),
                                DedicatedVideoMemoryBytes = desc.DedicatedVideoMemory,
                                SharedSystemMemoryBytes = desc.SharedSystemMemory,
                                AdapterRamBytes = desc.DedicatedVideoMemory,
                                DxgiFlags = desc.Flags,
                                IsSoftware = (desc.Flags & 2u) != 0,
                                Status = "DXGI"
                            });
                        }
                    }
                    finally { Marshal.Release(adapter); }
                }
            }
            catch
            {
                // DXGI is optional; WMI/PNP and vendor runtimes remain available.
            }
            finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
            return result;
        }

        [DllImport("dxgi.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int CreateDXGIFactory1([In] ref Guid riid, out IntPtr ppFactory);

        private static int CreateDXGIFactory1(Guid riid, out IntPtr factory) => CreateDXGIFactory1(ref riid, out factory);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumAdapters1Delegate(IntPtr factory, uint index, out IntPtr adapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDesc1Delegate(IntPtr adapter, ref DxgiAdapterDesc1 desc);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DxgiAdapterDesc1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public ulong DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags, GraphicsPreemptionGranularity, ComputePreemptionGranularity;
        }

        internal static HardwareVendor VendorFromPci(string vendorId, string name)
        {
            if (string.Equals(vendorId, "10DE", StringComparison.OrdinalIgnoreCase) ||
                Contains(name, "NVIDIA")) return HardwareVendor.Nvidia;
            if (string.Equals(vendorId, "1002", StringComparison.OrdinalIgnoreCase) ||
                Contains(name, "AMD") || Contains(name, "RADEON")) return HardwareVendor.Amd;
            if (string.Equals(vendorId, "8086", StringComparison.OrdinalIgnoreCase) ||
                Contains(name, "INTEL")) return HardwareVendor.Intel;
            return HardwareVendor.Unknown;
        }

        private static bool Contains(string value, string token) =>
            !string.IsNullOrWhiteSpace(value) && value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string Hex(Match match, string group) =>
            match.Success && match.Groups[group].Success ? match.Groups[group].Value.ToUpperInvariant() : "";

        private static string Text(object value, string fallback = "") =>
            value == null ? fallback : value.ToString().Trim();

        private static ulong Unsigned(object value)
        {
            try { return value == null ? 0UL : Convert.ToUInt64(value); }
            catch { return 0UL; }
        }
    }
}
