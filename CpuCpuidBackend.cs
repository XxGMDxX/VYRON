using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace GPUControlLab
{
    internal sealed class CpuCpuidSnapshot
    {
        public string Vendor = "N/A";
        public string Name = "N/A";
        public string Architecture = "N/A";
        public string Family = "N/A";
        public string Model = "N/A";
        public string Stepping = "N/A";
        public string BaseFrequency = "N/A";
        public string MaxCpuidFrequency = "N/A";
        public string CacheL1Instructions = "N/A";
        public string CacheL1Data = "N/A";
        public string CacheL2 = "N/A";
        public string CacheL3 = "N/A";
        public string SupportedLeaves = "N/A";
        public string Virtualization = "N/A";
        public string HybridCores = "N/A";
        public string Error = "";
    }

    internal static class CpuCpuidBackend
    {
        private readonly struct CpuRegisters
        {
            public readonly uint Eax;
            public readonly uint Ebx;
            public readonly uint Ecx;
            public readonly uint Edx;

            public CpuRegisters(uint eax, uint ebx, uint ecx, uint edx)
            {
                Eax = eax;
                Ebx = ebx;
                Ecx = ecx;
                Edx = edx;
            }
        }

        public static CpuCpuidSnapshot Read()
        {
            var result = new CpuCpuidSnapshot();
            if (!X86Base.IsSupported)
            {
                result.Error = "CPUID intrinsics are not supported by this process.";
                return result;
            }

            try
            {
                uint maxStandard = Eax(0, 0);
                uint maxExtended = Eax(unchecked((int)0x80000000), 0);
                result.Vendor = ReadVendor();
                result.SupportedLeaves = "0x00000000..0x" + maxStandard.ToString("X8") +
                    "; extended 0x80000000..0x" + maxExtended.ToString("X8");

                if (maxStandard >= 1)
                {
                    CpuRegisters leaf1 = CpuId(1, 0);
                    uint eax = U(leaf1, 0);
                    uint ecx = U(leaf1, 2);
                    uint family = (eax >> 8) & 0xF;
                    uint model = (eax >> 4) & 0xF;
                    uint extFamily = (eax >> 20) & 0xFF;
                    uint extModel = (eax >> 16) & 0xF;
                    uint displayFamily = family == 0xF ? family + extFamily : family;
                    uint displayModel = family == 0x6 || family == 0xF ? (extModel << 4) | model : model;
                    result.Family = displayFamily.ToString();
                    result.Model = displayModel.ToString();
                    result.Stepping = (eax & 0xF).ToString();
                    result.Architecture = Environment.Is64BitProcess ? "x86-64" : "x86";
                    bool vmx = (ecx & (1u << 5)) != 0;
                    result.Virtualization = vmx ? "Intel VT-x" : "Not reported by CPUID";
                }

                if (maxExtended >= 0x80000001)
                {
                    uint ecx = U(CpuId(unchecked((int)0x80000001), 0), 2);
                    if ((ecx & (1u << 2)) != 0)
                        result.Virtualization = "AMD-V";
                }

                if (maxExtended >= 0x80000004)
                    result.Name = ReadBrandString();

                if (maxStandard >= 0x16)
                {
                    CpuRegisters leaf16 = CpuId(0x16, 0);
                    result.BaseFrequency = Mhz(U(leaf16, 0));
                    result.MaxCpuidFrequency = Mhz(U(leaf16, 1));
                }

                if (maxStandard >= 0x1A)
                {
                    uint coreType = U(CpuId(0x1A, 0), 0) >> 24;
                    if (coreType != 0)
                        result.HybridCores = ReadCpuSetCoreTypes();
                }

                if (maxStandard >= 4 && result.Vendor.IndexOf("GenuineIntel", StringComparison.OrdinalIgnoreCase) >= 0)
                    ReadDeterministicCaches(result, 4);
                else if (maxExtended >= 0x8000001D)
                    ReadDeterministicCaches(result, unchecked((int)0x8000001D));
            }
            catch (Exception ex)
            {
                result.Error = ex.GetType().Name + ": " + ex.Message;
            }

            return result;
        }

        private static void ReadDeterministicCaches(CpuCpuidSnapshot result, int leaf)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int subLeaf = 0; subLeaf < 32; subLeaf++)
            {
                CpuRegisters data = CpuId(leaf, subLeaf);
                uint eax = U(data, 0);
                uint type = eax & 0x1F;
                if (type == 0) break;

                uint level = (eax >> 5) & 0x7;
                uint lineSize = (U(data, 1) & 0xFFF) + 1;
                uint partitions = ((U(data, 1) >> 12) & 0x3FF) + 1;
                uint ways = ((U(data, 1) >> 22) & 0x3FF) + 1;
                uint sets = U(data, 2) + 1;
                ulong size = (ulong)lineSize * partitions * ways * sets;
                string key = level + ":" + type + ":" + size;
                if (!seen.Add(key)) continue;

                string value = size >= 1024 * 1024
                    ? (size / (1024 * 1024)) + " MB"
                    : (size / 1024) + " KB";
                if (level == 1 && type == 1) result.CacheL1Data = value;
                else if (level == 1 && type == 2) result.CacheL1Instructions = value;
                else if (level == 2 && type == 3) result.CacheL2 = value;
                else if (level == 3 && type == 3) result.CacheL3 = value;
            }
        }

        private static string ReadVendor()
        {
            CpuRegisters leaf = CpuId(0, 0);
            uint ebx = U(leaf, 1), edx = U(leaf, 3), ecx = U(leaf, 2);
            return Bytes(ebx) + Bytes(edx) + Bytes(ecx);
        }

        private static string ReadBrandString()
        {
            var chars = new List<byte>(48);
            for (int leaf = unchecked((int)0x80000002); leaf <= unchecked((int)0x80000004); leaf++)
            {
                CpuRegisters data = CpuId(leaf, 0);
                for (int register = 0; register < 4; register++)
                {
                    uint value = U(data, register);
                    chars.Add((byte)(value & 0xFF));
                    chars.Add((byte)((value >> 8) & 0xFF));
                    chars.Add((byte)((value >> 16) & 0xFF));
                    chars.Add((byte)((value >> 24) & 0xFF));
                }
            }
            return System.Text.Encoding.ASCII.GetString(chars.ToArray()).Trim();
        }

        private static string Mhz(uint value) => value == 0 ? "N/A" : value + " MHz";
        private static CpuRegisters CpuId(int leaf, int subLeaf)
        {
            (int Eax, int Ebx, int Ecx, int Edx) value = X86Base.CpuId(leaf, subLeaf);
            return new CpuRegisters(
                unchecked((uint)value.Eax), unchecked((uint)value.Ebx),
                unchecked((uint)value.Ecx), unchecked((uint)value.Edx));
        }
        private static uint Eax(int leaf, int subLeaf) => U(CpuId(leaf, subLeaf), 0);
        private static uint U(CpuRegisters value, int index) => index switch
        {
            0 => value.Eax,
            1 => value.Ebx,
            2 => value.Ecx,
            3 => value.Edx,
            _ => 0
        };
        private static string Bytes(uint value) => new string(new[] { (char)(value & 0xFF), (char)((value >> 8) & 0xFF), (char)((value >> 16) & 0xFF), (char)((value >> 24) & 0xFF) });

        private static string ReadCpuSetCoreTypes()
        {
            if (!OperatingSystem.IsWindows()) return "Hybrid CPUID exposed; Windows CPU sets unavailable";
            if (GetSystemCpuSetInformation(IntPtr.Zero, 0, out uint required, IntPtr.Zero, 0) || required == 0)
                return "Hybrid CPUID exposed; CPU set size unavailable";

            IntPtr buffer = Marshal.AllocHGlobal((int)required);
            try
            {
                if (!GetSystemCpuSetInformation(buffer, required, out uint returned, IntPtr.Zero, 0))
                    return "Hybrid CPUID exposed; CPU set query failed (" + Marshal.GetLastWin32Error() + ")";

                int pCores = 0, eCores = 0;
                for (uint offset = 0; offset + 8 <= returned;)
                {
                    IntPtr current = IntPtr.Add(buffer, (int)offset);
                    uint size = unchecked((uint)Marshal.ReadInt32(current, 0));
                    uint type = unchecked((uint)Marshal.ReadInt32(current, 4));
                    if (size < 8 || offset + size > returned) break;
                    if (type == 0 && size >= 20)
                    {
                        byte efficiencyClass = Marshal.ReadByte(current, 18);
                        if (efficiencyClass == 0) pCores++; else eCores++;
                    }
                    offset += size;
                }

                return pCores > 0 && eCores > 0 ? $"P={pCores}, E={eCores} (Windows CPU sets)" :
                    "Hybrid CPUID exposed; P/E counts unavailable";
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemCpuSetInformation(
            IntPtr information,
            uint informationLength,
            out uint returnedLength,
            IntPtr process,
            uint flags);
    }
}
