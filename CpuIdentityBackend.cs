using System;
using System.Collections.Generic;
using System.Management;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace GPUControlLab
{
    internal sealed class CpuIdentityInfo
    {
        public string Manufacturer = "N/A";
        public string Name = "N/A";
        public string Architecture = "N/A";
        public string Microarchitecture = "N/A";
        public string Codename = "N/A";
        public string Family = "N/A";
        public string Model = "N/A";
        public string Stepping = "N/A";
        public string PhysicalCores = "N/A";
        public string LogicalProcessors = "N/A";
        public string BaseFrequency = "N/A";
        public string TurboFrequency = "N/A";
        public string MaxWmiFrequency = "N/A";
        public string Socket = "N/A";
        public string CacheL1 = "N/A";
        public string CacheL1Instructions = "N/A";
        public string CacheL1Data = "N/A";
        public string CacheL2 = "N/A";
        public string CacheL3 = "N/A";
        public string Instructions = "N/A";
        public string HybridCores = "N/A";
        public string Tdp = "N/A";
        public string Virtualization = "N/A";
        public string WmiError = "";
        public string CpuidError = "";
        public string Source = "N/A";
    }

    internal sealed class CpuIdentityBackend
    {
        private readonly CpuSpecsCatalog _catalog = CpuSpecsCatalog.Load();

        public CpuIdentityInfo Read()
        {
            var result = new CpuIdentityInfo();
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, Manufacturer, Architecture, Family, Model, Stepping, " +
                    "NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed, " +
                    "SocketDesignation, L2CacheSize, L3CacheSize, AddressWidth, DataWidth " +
                    "FROM Win32_Processor");
                using ManagementObjectCollection rows = searcher.Get();
                foreach (ManagementObject cpu in rows)
                {
                    result.Manufacturer = Text(Get(cpu, "Manufacturer"));
                    result.Name = Text(Get(cpu, "Name"));
                    result.Architecture = ArchitectureName(Get(cpu, "Architecture"), Get(cpu, "DataWidth"), Get(cpu, "AddressWidth"));
                    result.Family = Text(Get(cpu, "Family"));
                    result.Model = Text(Get(cpu, "Model"));
                    result.Stepping = Text(Get(cpu, "Stepping"));
                    result.PhysicalCores = Number(Get(cpu, "NumberOfCores"));
                    result.LogicalProcessors = Number(Get(cpu, "NumberOfLogicalProcessors"));
                    result.MaxWmiFrequency = Mhz(Get(cpu, "MaxClockSpeed"));
                    result.Socket = Text(Get(cpu, "SocketDesignation"));
                    result.CacheL2 = CacheKb(Get(cpu, "L2CacheSize"));
                    result.CacheL3 = CacheKb(Get(cpu, "L3CacheSize"));
                    break;
                }

                ApplyLocalFallback(result);
                MergeCpuid(result, CpuCpuidBackend.Read());
                ApplyCatalog(result);
                result.Instructions = DetectInstructions();
                result.Source = "Win32_Processor + CPUID + local catalog";
            }
            catch (Exception ex)
            {
                ApplyLocalFallback(result);
                result.WmiError = ex.GetType().Name + ": " + ex.Message;
                TryReadMinimalWmi(result);
                MergeCpuid(result, CpuCpuidBackend.Read());
                ApplyCatalog(result);
                result.Source = "Local fallback (WMI: " + ex.GetType().Name + ")";
                result.Instructions = DetectInstructions();
            }

            return result;
        }

        private void MergeCpuid(CpuIdentityInfo result, CpuCpuidSnapshot cpuid)
        {
            Use(ref result.Manufacturer, cpuid.Vendor);
            Use(ref result.Name, cpuid.Name);
            Use(ref result.Architecture, cpuid.Architecture);
            Use(ref result.Family, cpuid.Family);
            Use(ref result.Model, cpuid.Model);
            Use(ref result.Stepping, cpuid.Stepping);
            Use(ref result.BaseFrequency, cpuid.BaseFrequency);
            if (result.MaxWmiFrequency == "N/A") result.MaxWmiFrequency = cpuid.MaxCpuidFrequency;
            Use(ref result.CacheL1Instructions, cpuid.CacheL1Instructions);
            Use(ref result.CacheL1Data, cpuid.CacheL1Data);
            Use(ref result.CacheL2, cpuid.CacheL2);
            Use(ref result.CacheL3, cpuid.CacheL3);
            result.Virtualization = cpuid.Virtualization;
            Use(ref result.HybridCores, cpuid.HybridCores);
            result.CpuidError = cpuid.Error;
            if (!string.IsNullOrWhiteSpace(cpuid.Error)) result.Source = "CPUID: " + cpuid.Error;
        }

        private void ApplyCatalog(CpuIdentityInfo result)
        {
            CpuSpecEntry spec = _catalog.FindExact(result.Name);
            if (spec == null) return;

            Use(ref result.Microarchitecture, spec.Microarchitecture);
            Use(ref result.Codename, spec.Codename);
            Use(ref result.Socket, spec.Socket);
            Use(ref result.BaseFrequency, spec.BaseFrequency);
            Use(ref result.TurboFrequency, spec.TurboMaximum);
            Use(ref result.Tdp, spec.Tdp);
            Use(ref result.CacheL1, spec.CacheL1);
            Use(ref result.CacheL2, spec.CacheL2);
            Use(ref result.CacheL3, spec.CacheL3);
            if (result.PhysicalCores == "N/A") result.PhysicalCores = spec.NominalCores;
            if (result.LogicalProcessors == "N/A") result.LogicalProcessors = spec.NominalThreads;
            result.Source += " + catalog: " + spec.Source;
        }

        private static void Use(ref string target, string candidate)
        {
            if (target == "N/A" && !string.IsNullOrWhiteSpace(candidate) && candidate != "N/A")
                target = candidate;
        }

        private static object Get(ManagementObject cpu, string property)
        {
            try { return cpu[property]; } catch { return null; }
        }

        private static void ApplyLocalFallback(CpuIdentityInfo result)
        {
            try
            {
                using RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    @"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                if (key != null)
                {
                    if (result.Name == "N/A") result.Name = Text(key.GetValue("ProcessorNameString"));
                    if (result.Manufacturer == "N/A") result.Manufacturer = Text(key.GetValue("VendorIdentifier"));
                    if (result.MaxWmiFrequency == "N/A") result.MaxWmiFrequency = Mhz(key.GetValue("~MHz"));
                }
            }
            catch { }

            if (result.LogicalProcessors == "N/A")
            {
                try
                {
                    uint active = GetActiveProcessorCount(ushort.MaxValue);
                    result.LogicalProcessors = active > 0 ? active.ToString() : Environment.ProcessorCount.ToString();
                }
                catch { result.LogicalProcessors = Environment.ProcessorCount.ToString(); }
            }
            if (result.Architecture == "N/A")
                result.Architecture = Environment.Is64BitProcess ? "x64" : "x86";
        }

        private static void TryReadMinimalWmi(CpuIdentityInfo result)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, " +
                    "MaxClockSpeed, Architecture, AddressWidth, DataWidth FROM Win32_Processor");
                using ManagementObjectCollection rows = searcher.Get();
                foreach (ManagementObject cpu in rows)
                {
                    Use(ref result.Name, Text(Get(cpu, "Name")));
                    Use(ref result.Manufacturer, Text(Get(cpu, "Manufacturer")));
                    Use(ref result.PhysicalCores, Number(Get(cpu, "NumberOfCores")));
                    Use(ref result.LogicalProcessors, Number(Get(cpu, "NumberOfLogicalProcessors")));
                    Use(ref result.MaxWmiFrequency, Mhz(Get(cpu, "MaxClockSpeed")));
                    Use(ref result.Architecture, ArchitectureName(Get(cpu, "Architecture"), Get(cpu, "DataWidth"), Get(cpu, "AddressWidth")));
                    break;
                }
            }
            catch (Exception ex)
            {
                if (string.IsNullOrWhiteSpace(result.WmiError))
                    result.WmiError = ex.GetType().Name + ": " + ex.Message;
            }
        }

        private static string Text(object value)
        {
            return value == null || string.IsNullOrWhiteSpace(value.ToString()) ? "N/A" : value.ToString().Trim();
        }

        private static string Number(object value)
        {
            return value == null ? "N/A" : value.ToString();
        }

        private static string Mhz(object value)
        {
            return value == null || string.IsNullOrWhiteSpace(value.ToString()) ? "N/A" : value + " MHz";
        }

        private static string CacheKb(object value)
        {
            return value == null ? "N/A" : value + " KB";
        }

        private static string ArchitectureName(object architecture, object dataWidth, object addressWidth)
        {
            string code = architecture?.ToString();
            string name = code switch
            {
                "0" => "x86",
                "1" => "MIPS",
                "2" => "Alpha",
                "3" => "PowerPC",
                "5" => "ARM",
                "6" => "Itanium",
                "9" => "x64",
                "12" => "ARM64",
                _ => "N/A"
            };

            if (name == "N/A" && dataWidth != null)
                name = dataWidth + "-bit";

            return name + (addressWidth != null ? " / address " + addressWidth + "-bit" : "");
        }

        private static string DetectInstructions()
        {
            var flags = new List<string>();
            if (Sse.IsSupported) flags.Add("SSE");
            if (Sse2.IsSupported) flags.Add("SSE2");
            if (Sse3.IsSupported) flags.Add("SSE3");
            if (Ssse3.IsSupported) flags.Add("SSSE3");
            if (Sse41.IsSupported) flags.Add("SSE4.1");
            if (Sse42.IsSupported) flags.Add("SSE4.2");
            if (Aes.IsSupported) flags.Add("AES");
            if (Avx.IsSupported) flags.Add("AVX");
            if (Avx2.IsSupported) flags.Add("AVX2");
            if (Fma.IsSupported) flags.Add("FMA");
            if (Bmi1.IsSupported) flags.Add("BMI1");
            if (Bmi2.IsSupported) flags.Add("BMI2");
            return flags.Count == 0 ? "N/A" : string.Join(", ", flags);
        }

        [DllImport("kernel32.dll")]
        private static extern uint GetActiveProcessorCount(ushort groupNumber);
    }
}
