using System;
using System.Collections.Generic;
using System.Linq;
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
        public string HybridFlag = "N/A";
        public string CoreType = "N/A";
        public string HybridCores = "N/A";
        public string Error = "";
    }

    internal static class CpuCpuidBackend
    {
        internal readonly struct CpuRegisters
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
            if (!X86Base.IsSupported)
                return new CpuCpuidSnapshot { Error = "CPUID intrinsics are not supported by this process." };

            return ReadCore(CpuId);
        }

        internal static CpuCpuidSnapshot ReadForTest(Func<int, int, CpuRegisters> reader)
        {
            return ReadCore(reader ?? throw new ArgumentNullException(nameof(reader)));
        }

        private static CpuCpuidSnapshot ReadCore(Func<int, int, CpuRegisters> reader)
        {
            var result = new CpuCpuidSnapshot();
            try
            {
                uint maxStandard = U(reader(0, 0), 0);
                uint maxExtended = U(reader(unchecked((int)0x80000000), 0), 0);
                result.Vendor = ReadVendor(reader);
                result.SupportedLeaves = "0x00000000..0x" + maxStandard.ToString("X8") +
                    "; extended 0x80000000..0x" + maxExtended.ToString("X8");

                if (maxStandard >= 1)
                {
                    CpuRegisters leaf1 = reader(1, 0);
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

                bool hybridFlag = false;
                if (maxStandard >= 7)
                {
                    hybridFlag = (U(reader(7, 0), 3) & (1u << 15)) != 0;
                    result.HybridFlag = hybridFlag ? "Reported by CPUID.07H:EDX[15]" : "Not reported by CPUID";
                }

                if (maxExtended >= 0x80000001)
                {
                    uint ecx = U(reader(unchecked((int)0x80000001), 0), 2);
                    if ((ecx & (1u << 2)) != 0)
                        result.Virtualization = "AMD-V";
                }

                if (maxExtended >= 0x80000004)
                    result.Name = ReadBrandString(reader);

                if (maxStandard >= 0x16)
                {
                    CpuRegisters leaf16 = reader(0x16, 0);
                    result.BaseFrequency = Mhz(U(leaf16, 0));
                    result.MaxCpuidFrequency = Mhz(U(leaf16, 1));
                }

                if (maxStandard >= 0x1A)
                {
                    uint coreType = U(reader(0x1A, 0), 0) >> 24;
                    result.CoreType = "CPUID.1A core type: 0x" + coreType.ToString("X2") +
                                      (coreType == 0 ? " (no non-zero type reported)" : " (raw value; vendor semantics not relabeled)");
                    if (coreType != 0)
                        result.HybridCores = ReadCpuSetCoreTypes(hybridFlag);
                }
                else if (hybridFlag)
                    result.HybridCores = "Hybrid flag reported; core-type leaf unavailable";

                if (maxStandard >= 4 && result.Vendor.IndexOf("GenuineIntel", StringComparison.OrdinalIgnoreCase) >= 0)
                    ReadDeterministicCaches(result, 4, reader);
                else if (maxExtended >= 0x8000001D)
                    ReadDeterministicCaches(result, unchecked((int)0x8000001D), reader);
            }
            catch (Exception ex)
            {
                result.Error = ex.GetType().Name + ": " + ex.Message;
            }

            return result;
        }

        private static void ReadDeterministicCaches(CpuCpuidSnapshot result, int leaf, Func<int, int, CpuRegisters> reader)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int subLeaf = 0; subLeaf < 32; subLeaf++)
            {
                CpuRegisters data = reader(leaf, subLeaf);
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

        private static string ReadVendor(Func<int, int, CpuRegisters> reader)
        {
            CpuRegisters leaf = reader(0, 0);
            uint ebx = U(leaf, 1), edx = U(leaf, 3), ecx = U(leaf, 2);
            return Bytes(ebx) + Bytes(edx) + Bytes(ecx);
        }

        private static string ReadBrandString(Func<int, int, CpuRegisters> reader)
        {
            var chars = new List<byte>(48);
            for (int leaf = unchecked((int)0x80000002); leaf <= unchecked((int)0x80000004); leaf++)
            {
                CpuRegisters data = reader(leaf, 0);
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
        private static uint U(CpuRegisters value, int index) => index switch
        {
            0 => value.Eax,
            1 => value.Ebx,
            2 => value.Ecx,
            3 => value.Edx,
            _ => 0
        };
        private static string Bytes(uint value) => new string(new[] { (char)(value & 0xFF), (char)((value >> 8) & 0xFF), (char)((value >> 16) & 0xFF), (char)((value >> 24) & 0xFF) });

        private static string ReadCpuSetCoreTypes(bool hybridFlag)
        {
            string prefix = hybridFlag ? "Hybrid CPUID flag reported; " : "CPUID core-type leaf exposed; ";
            if (!OperatingSystem.IsWindows()) return prefix + "Windows CPU sets unavailable";
            if (GetSystemCpuSetInformation(IntPtr.Zero, 0, out uint required, IntPtr.Zero, 0) || required == 0)
                return prefix + "CPU set size unavailable";
            if (required > int.MaxValue)
                return prefix + "CPU set data is too large";

            IntPtr buffer = Marshal.AllocHGlobal((int)required);
            try
            {
                if (!GetSystemCpuSetInformation(buffer, required, out uint returned, IntPtr.Zero, 0))
                    return prefix + "CPU set query failed (" + Marshal.GetLastWin32Error() + ")";
                if (returned > required || returned > int.MaxValue)
                    return prefix + "CPU set returned an invalid size";

                byte[] bytes = new byte[(int)returned];
                Marshal.Copy(buffer, bytes, 0, (int)returned);
                return prefix + CpuSetRecordParser.DescribeEfficiencyClasses(bytes);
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

    internal static class CpuSetRecordParser
    {
        public static string DescribeEfficiencyClasses(byte[] buffer)
        {
            if (buffer == null) return "Hybrid CPUID exposed; CPU set data unavailable";

            var counts = new Dictionary<byte, int>();
            int offset = 0;
            while (offset + 8 <= buffer.Length)
            {
                uint size = BitConverter.ToUInt32(buffer, offset);
                uint type = BitConverter.ToUInt32(buffer, offset + 4);
                if (size < 8 || size > buffer.Length - offset) break;
                if (type == 0 && size >= 20)
                {
                    byte efficiencyClass = buffer[offset + 18];
                    counts[efficiencyClass] = counts.TryGetValue(efficiencyClass, out int count) ? count + 1 : 1;
                }
                offset += checked((int)size);
            }

            if (counts.Count == 0)
                return "Hybrid CPUID exposed; efficiency classes unavailable";

            return "Efficiency classes: " + string.Join(", ", counts.OrderBy(pair => pair.Key)
                .Select(pair => pair.Key + "=" + pair.Value)) + " (Windows CPU sets)";
        }
    }
}
