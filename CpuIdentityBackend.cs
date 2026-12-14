using System;
using System.Collections.Generic;
using System.Management;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace GPUControlLab
{
    internal sealed class CpuPropertyEvidence
    {
        public string Value = "N/A";
        public string Source = "N/A";
        public string Status = "NotAvailable";
        public string Confidence = "Unknown";
        public string Reason = "No provider returned a value.";
        public DateTimeOffset CapturedAtUtc = DateTimeOffset.UtcNow;
    }

    internal sealed class CpuIdentityInfo
    {
        public string Manufacturer = "N/A";
        public string Name = "N/A";
        public string Architecture = "N/A";
        public string ProcessArchitecture = "N/A";
        public string OsArchitecture = "N/A";
        public string NativeArchitecture = "N/A";
        public string Emulation = "N/A";
        public string Microarchitecture = "N/A";
        public string Codename = "N/A";
        public string Family = "N/A";
        public string Model = "N/A";
        public string Stepping = "N/A";
        public string PhysicalCores = "N/A";
        public string LogicalProcessors = "N/A";
        public string ProcessorGroups = "N/A";
        public string LogicalProcessorsByGroup = "N/A";
        public string NumaNodes = "N/A";
        public string BaseFrequency = "N/A";
        public string TurboFrequency = "N/A";
        public string MaxWmiFrequency = "N/A";
        public string Socket = "N/A";
        public string Packages = "N/A";
        public string CacheTopology = "N/A";
        public string CacheL1 = "N/A";
        public string CacheL1Instructions = "N/A";
        public string CacheL1Data = "N/A";
        public string CacheL2 = "N/A";
        public string CacheL3 = "N/A";
        public string Instructions = "N/A";
        public string HybridFlag = "N/A";
        public string CoreType = "N/A";
        public string HybridCores = "N/A";
        public string Tdp = "N/A";
        public string Virtualization = "N/A";
        public string WmiError = "";
        public string CpuidError = "";
        public string SmbiosError = "";
        public string WmiStatus = "NotAvailable";
        public string CpuidStatus = "NotAvailable";
        public string SmbiosStatus = "NotAvailable";
        public string ArchitectureStatus = "NotAvailable";
        public string ArchitectureError = "";
        public string TopologyStatus = "NotAvailable";
        public string Source = "N/A";
        public Dictionary<string, CpuPropertyEvidence> Evidence = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Conflicts = new();
    }

    internal sealed class CpuWmiSnapshot
    {
        public string Manufacturer = "N/A";
        public string Name = "N/A";
        public string Architecture = "N/A";
        public string Family = "N/A";
        public string Model = "N/A";
        public string Stepping = "N/A";
        public string PhysicalCores = "N/A";
        public string LogicalProcessors = "N/A";
        public string MaxFrequency = "N/A";
        public string Socket = "N/A";
        public string CacheL2 = "N/A";
        public string CacheL3 = "N/A";
    }

    internal sealed class CpuIdentityBackend
    {
        private readonly Func<CpuWmiSnapshot> _wmiReader;

        public CpuIdentityBackend() { }

        internal CpuIdentityBackend(Func<CpuWmiSnapshot> wmiReader)
        {
            _wmiReader = wmiReader ?? throw new ArgumentNullException(nameof(wmiReader));
        }

        public CpuIdentityInfo Read()
        {
            var result = new CpuIdentityInfo();
            CpuArchitectureSnapshot architecture = CpuArchitectureBackend.Read();
            try
            {
                if (_wmiReader != null)
                {
                    ApplyWmiSnapshot(result, _wmiReader());
                }
                else
                {
                    using var searcher = new ManagementObjectSearcher(
                        "SELECT Name, Manufacturer, Architecture, Family, Model, Stepping, " +
                        "NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed, " +
                        "SocketDesignation, L2CacheSize, L3CacheSize, AddressWidth, DataWidth " +
                        "FROM Win32_Processor");
                    using ManagementObjectCollection rows = searcher.Get();
                    foreach (ManagementObject cpu in rows)
                    {
                        ApplyWmiSnapshot(result, new CpuWmiSnapshot
                        {
                            Manufacturer = Text(Get(cpu, "Manufacturer")),
                            Name = Text(Get(cpu, "Name")),
                            Architecture = ArchitectureName(Get(cpu, "Architecture"), Get(cpu, "DataWidth"), Get(cpu, "AddressWidth")),
                            Family = Text(Get(cpu, "Family")),
                            Model = Text(Get(cpu, "Model")),
                            Stepping = Text(Get(cpu, "Stepping")),
                            PhysicalCores = Number(Get(cpu, "NumberOfCores")),
                            LogicalProcessors = Number(Get(cpu, "NumberOfLogicalProcessors")),
                            MaxFrequency = Mhz(Get(cpu, "MaxClockSpeed")),
                            Socket = Text(Get(cpu, "SocketDesignation")),
                            CacheL2 = CacheKb(Get(cpu, "L2CacheSize")),
                            CacheL3 = CacheKb(Get(cpu, "L3CacheSize"))
                        });
                        break;
                    }
                }

                ApplyLocalFallback(result);
                MergeCpuid(result, CpuCpuidBackend.Read());
                CpuTopologySnapshot topology = CpuTopologyBackend.Read();
                MergeTopology(result, topology);
                CpuSmbiosSnapshot smbios = CpuSmbiosBackend.Read();
                MergeSmbios(result, smbios);
                MergeArchitecture(result, architecture);
                result.Instructions = DetectInstructions();
                result.Source = AppendSource("Win32_Processor + CPUID + local fallback", topology.IsAvailable ? "Windows topology" : null);
                if (smbios.Status == "Available") result.Source = AppendSource(result.Source, "SMBIOS");
                if (architecture.Status == "Available") result.Source = AppendSource(result.Source, "Windows architecture APIs");
            }
            catch (Exception ex)
            {
                ApplyLocalFallback(result);
                result.WmiError = ex.GetType().Name + ": " + ex.Message;
                result.WmiStatus = "ReadError";
                if (_wmiReader == null)
                    TryReadMinimalWmi(result);
                MergeCpuid(result, CpuCpuidBackend.Read());
                CpuTopologySnapshot topology = CpuTopologyBackend.Read();
                MergeTopology(result, topology);
                CpuSmbiosSnapshot smbios = CpuSmbiosBackend.Read();
                MergeSmbios(result, smbios);
                MergeArchitecture(result, architecture);
                result.Source = "Local fallback (WMI: " + ex.GetType().Name + ")";
                if (topology.IsAvailable) result.Source = AppendSource(result.Source, "Windows topology");
                if (smbios.Status == "Available") result.Source = AppendSource(result.Source, "SMBIOS");
                if (architecture.Status == "Available") result.Source = AppendSource(result.Source, "Windows architecture APIs");
                result.Instructions = DetectInstructions();
            }

            PopulateEvidence(result);
            return result;
        }

        private static void ApplyWmiSnapshot(CpuIdentityInfo result, CpuWmiSnapshot snapshot)
        {
            if (snapshot == null) return;
            result.Manufacturer = snapshot.Manufacturer;
            result.Name = snapshot.Name;
            result.Architecture = snapshot.Architecture;
            result.Family = snapshot.Family;
            result.Model = snapshot.Model;
            result.Stepping = snapshot.Stepping;
            result.PhysicalCores = snapshot.PhysicalCores;
            result.LogicalProcessors = snapshot.LogicalProcessors;
            result.MaxWmiFrequency = snapshot.MaxFrequency;
            result.Socket = snapshot.Socket;
            result.CacheL2 = snapshot.CacheL2;
            result.CacheL3 = snapshot.CacheL3;
            result.WmiStatus = "Available";
        }

        private static void PopulateEvidence(CpuIdentityInfo result)
        {
            result.Evidence.Clear();
            AddEvidence(result, "Manufacturer", result.Manufacturer, "CPUID/WMI/local fallback (merged)");
            AddEvidence(result, "Name", result.Name, "CPUID/WMI/local fallback (merged)");
            AddEvidence(result, "Architecture", result.Architecture, "CPUID/WMI/runtime architecture (merged)");
            AddEvidence(result, "ProcessArchitecture", result.ProcessArchitecture, "RuntimeInformation");
            AddEvidence(result, "OsArchitecture", result.OsArchitecture, "RuntimeInformation");
            AddEvidence(result, "NativeArchitecture", result.NativeArchitecture, "Windows architecture APIs", result.ArchitectureStatus);
            AddEvidence(result, "Emulation", result.Emulation, "Windows architecture APIs", result.ArchitectureStatus);
            AddEvidence(result, "Family", result.Family, "CPUID/WMI (merged)");
            AddEvidence(result, "Model", result.Model, "CPUID/WMI (merged)");
            AddEvidence(result, "Stepping", result.Stepping, "CPUID/WMI (merged)");
            AddEvidence(result, "PhysicalCores", result.PhysicalCores, "Windows topology", result.TopologyStatus);
            AddEvidence(result, "LogicalProcessors", result.LogicalProcessors, "Windows topology", result.TopologyStatus);
            AddEvidence(result, "ProcessorGroups", result.ProcessorGroups, "Windows topology", result.TopologyStatus);
            AddEvidence(result, "LogicalProcessorsByGroup", result.LogicalProcessorsByGroup, "Windows topology", result.TopologyStatus);
            AddEvidence(result, "Packages", result.Packages, "Windows topology", result.TopologyStatus);
            AddEvidence(result, "NumaNodes", result.NumaNodes, "Windows topology", result.TopologyStatus);
            AddEvidence(result, "CacheTopology", result.CacheTopology, "Windows cache topology", result.TopologyStatus);
            AddEvidence(result, "BaseFrequency", result.BaseFrequency, "CPUID/WMI (merged)");
            AddEvidence(result, "MaxWmiFrequency", result.MaxWmiFrequency, "Win32_Processor/local fallback (merged)", result.WmiStatus);
            AddEvidence(result, "Socket", result.Socket, "Win32_Processor/SMBIOS (merged)");
            AddEvidence(result, "CacheL1Instructions", result.CacheL1Instructions, "CPUID");
            AddEvidence(result, "CacheL1Data", result.CacheL1Data, "CPUID");
            AddEvidence(result, "CacheL2", result.CacheL2, "CPUID/WMI (merged)");
            AddEvidence(result, "CacheL3", result.CacheL3, "CPUID/WMI (merged)");
            AddEvidence(result, "Instructions", result.Instructions, "Runtime feature detection");
            AddEvidence(result, "Virtualization", result.Virtualization, "CPUID");
            AddEvidence(result, "HybridFlag", result.HybridFlag, "CPUID");
            AddEvidence(result, "CoreType", result.CoreType, "CPUID");
            AddEvidence(result, "HybridCores", result.HybridCores, "CPUID/Windows topology (merged)");
        }

        private static void AddEvidence(CpuIdentityInfo result, string property, string value, string source, string providerStatus = null)
        {
            bool available = !string.IsNullOrWhiteSpace(value) && !string.Equals(value, "N/A", StringComparison.OrdinalIgnoreCase);
            string status = available
                ? "Available"
                : providerStatus == "ReadError" ? "ReadError"
                : providerStatus == "Unsupported" ? "Unsupported"
                : "NotAvailable";
            result.Evidence[property] = new CpuPropertyEvidence
            {
                Value = string.IsNullOrWhiteSpace(value) ? "N/A" : value,
                Source = available ? source : "N/A",
                Status = status,
                Confidence = available ? "Detected" : "Unknown",
                Reason = available ? "Value returned by the declared runtime provider set." : "No reliable value was returned."
            };
        }

        private void MergeCpuid(CpuIdentityInfo result, CpuCpuidSnapshot cpuid)
        {
            Prefer(ref result.Manufacturer, cpuid.Vendor, "CPUID", "Manufacturer", result.Conflicts);
            Prefer(ref result.Name, cpuid.Name, "CPUID", "Name", result.Conflicts);
            Prefer(ref result.Architecture, cpuid.Architecture, "CPUID", "Architecture", result.Conflicts);
            Prefer(ref result.Family, cpuid.Family, "CPUID", "Family", result.Conflicts);
            Prefer(ref result.Model, cpuid.Model, "CPUID", "Model", result.Conflicts);
            Prefer(ref result.Stepping, cpuid.Stepping, "CPUID", "Stepping", result.Conflicts);
            Use(ref result.BaseFrequency, cpuid.BaseFrequency, "CPUID", "BaseFrequency", result.Conflicts);
            Prefer(ref result.MaxWmiFrequency, cpuid.MaxCpuidFrequency, "CPUID", "MaxFrequency", result.Conflicts);
            Prefer(ref result.CacheL1Instructions, cpuid.CacheL1Instructions, "CPUID", "CacheL1Instructions", result.Conflicts);
            Prefer(ref result.CacheL1Data, cpuid.CacheL1Data, "CPUID", "CacheL1Data", result.Conflicts);
            Prefer(ref result.CacheL2, cpuid.CacheL2, "CPUID", "CacheL2", result.Conflicts);
            Prefer(ref result.CacheL3, cpuid.CacheL3, "CPUID", "CacheL3", result.Conflicts);
            result.Virtualization = cpuid.Virtualization;
            result.HybridFlag = cpuid.HybridFlag;
            result.CoreType = cpuid.CoreType;
            Use(ref result.HybridCores, cpuid.HybridCores);
            result.CpuidError = cpuid.Error;
            result.CpuidStatus = !string.IsNullOrWhiteSpace(cpuid.Error)
                ? "ReadError"
                : cpuid.Architecture == "N/A" ? "Unsupported" : "Available";
            if (!string.IsNullOrWhiteSpace(cpuid.Error)) result.Source = "CPUID: " + cpuid.Error;
        }

        private static void MergeTopology(CpuIdentityInfo result, CpuTopologySnapshot topology)
        {
            if (!topology.IsAvailable)
            {
                result.TopologyStatus = OperatingSystem.IsWindows() ? "ReadError" : "Unsupported";
                return;
            }
            result.TopologyStatus = "Available";
            result.ProcessorGroups = topology.ProcessorGroups;
            result.LogicalProcessorsByGroup = topology.LogicalProcessorsByGroup;
            result.LogicalProcessors = topology.TotalLogicalProcessors;
            if (topology.PhysicalCores != "N/A") result.PhysicalCores = topology.PhysicalCores;
            result.Packages = topology.Packages;
            result.NumaNodes = topology.NumaNodes;
            result.CacheTopology = topology.CacheTopology;
        }

        private static void MergeSmbios(CpuIdentityInfo result, CpuSmbiosSnapshot smbios)
        {
            if (smbios == null) return;
            result.SmbiosStatus = smbios.Status;
            result.SmbiosError = smbios.Error ?? "";
            Use(ref result.Manufacturer, smbios.Manufacturer, "SMBIOS", "Manufacturer", result.Conflicts);
            Use(ref result.Name, smbios.Name, "SMBIOS", "Name", result.Conflicts);
            Use(ref result.Socket, smbios.Socket, "SMBIOS", "Socket", result.Conflicts);
        }

        private static void MergeArchitecture(CpuIdentityInfo result, CpuArchitectureSnapshot architecture)
        {
            if (architecture == null) return;
            result.ProcessArchitecture = architecture.ProcessArchitecture;
            result.OsArchitecture = architecture.OsArchitecture;
            result.NativeArchitecture = architecture.NativeArchitecture;
            result.Emulation = architecture.Emulation;
            result.ArchitectureStatus = architecture.Status;
            result.ArchitectureError = architecture.Error ?? "";
            if (result.Architecture == "N/A" && architecture.NativeArchitecture != "N/A")
                result.Architecture = architecture.NativeArchitecture;
        }

        private static string AppendSource(string source, string addition)
        {
            if (string.IsNullOrWhiteSpace(addition)) return source;
            return string.IsNullOrWhiteSpace(source) || source == "N/A"
                ? addition
                : source + " + " + addition;
        }

        private static void Use(ref string target, string candidate)
        {
            if (target == "N/A" && !string.IsNullOrWhiteSpace(candidate) && candidate != "N/A")
                target = candidate;
        }

        private static void Use(ref string target, string candidate, string provider, string property, List<string> conflicts)
        {
            target = CpuValueResolver.Select(target, candidate, provider, property, conflicts);
        }

        private static void Prefer(ref string target, string candidate, string provider, string property, List<string> conflicts)
        {
            target = CpuValueResolver.Prefer(target, candidate, provider, property, conflicts);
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

            if (name == "N/A")
                name = RuntimeInformation.OSArchitecture.ToString();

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

    internal static class CpuValueResolver
    {
        public static string Select(string existing, string candidate, string provider, string property, List<string> conflicts)
        {
            string current = string.IsNullOrWhiteSpace(existing) ? "N/A" : existing;
            if (string.IsNullOrWhiteSpace(candidate) || candidate == "N/A") return current;
            if (current != "N/A" && !string.Equals(current, candidate, StringComparison.OrdinalIgnoreCase))
            {
                conflicts?.Add(provider + " conflict for " + property + ": kept '" + current + "', candidate '" + candidate + "'.");
                return current;
            }
            return candidate;
        }

        public static string Prefer(string existing, string candidate, string provider, string property, List<string> conflicts)
        {
            string current = string.IsNullOrWhiteSpace(existing) ? "N/A" : existing;
            if (string.IsNullOrWhiteSpace(candidate) || candidate == "N/A") return current;
            if (current != "N/A" && !string.Equals(current, candidate, StringComparison.OrdinalIgnoreCase))
                conflicts?.Add(provider + " preferred for " + property + ": replaced '" + current + "' with '" + candidate + "'.");
            return candidate;
        }
    }
}
