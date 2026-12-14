using System;
using System.Collections.Generic;
using System.Linq;

namespace GPUControlLab
{
    internal static class CpuIdentityPresentation
    {
        public static List<string[]> BuildIdentityRows(CpuIdentityInfo info)
        {
            info ??= new CpuIdentityInfo();
            return new List<string[]>
            {
                new[] { "Manufacturer", info.Manufacturer },
                new[] { "Model", info.Name },
                new[] { "Architecture", info.Architecture },
                new[] { "Process / OS / native architecture", info.ProcessArchitecture + " / " + info.OsArchitecture + " / " + info.NativeArchitecture },
                new[] { "Architecture emulation", info.Emulation },
                new[] { "Microarchitecture / codename", info.Microarchitecture + " / " + info.Codename },
                new[] { "Family / model / stepping", info.Family + " / " + info.Model + " / " + info.Stepping },
                new[] { "Physical cores", info.PhysicalCores },
                new[] { "Logical processors", info.LogicalProcessors },
                new[] { "Processor groups", info.ProcessorGroups },
                new[] { "Logical processors / group", info.LogicalProcessorsByGroup },
                new[] { "NUMA nodes", info.NumaNodes },
                new[] { "Base frequency", info.BaseFrequency },
                new[] { "Turbo max", info.TurboFrequency },
                new[] { "Max frequency (WMI)", info.MaxWmiFrequency },
                new[] { "Socket", info.Socket },
                new[] { "CPU packages", info.Packages },
                new[] { "Cache topology", info.CacheTopology },
                new[] { "Cache L1I / L1D", info.CacheL1Instructions + " / " + info.CacheL1Data },
                new[] { "Cache L1 / L2 / L3", info.CacheL1 + " / " + info.CacheL2 + " / " + info.CacheL3 },
                new[] { "Instructions", info.Instructions },
                new[] { "Virtualization", info.Virtualization },
                new[] { "Hybrid flag", info.HybridFlag },
                new[] { "CPUID core type (raw)", info.CoreType },
                new[] { "Core type / efficiency classes", info.HybridCores },
                new[] { "TDP", info.Tdp },
                new[] { "WMI error", None(info.WmiError) },
                new[] { "CPUID error", None(info.CpuidError) },
                new[] { "SMBIOS error", None(info.SmbiosError) },
                new[] { "WMI status", info.WmiStatus },
                new[] { "CPUID status", info.CpuidStatus },
                new[] { "SMBIOS status", info.SmbiosStatus },
                new[] { "Architecture status", info.ArchitectureStatus },
                new[] { "Architecture error", None(info.ArchitectureError) },
                new[] { "Provider conflicts", info.Conflicts.Count == 0 ? "None" : string.Join(" | ", info.Conflicts) },
                new[] { "Topology status", info.TopologyStatus },
                new[] { "Source", info.Source },
                new[] { "Evidence", string.Join("; ", info.Evidence.Select(e => e.Key + "=" + e.Value.Status + " (" + e.Value.Source + ")")) }
            };
        }

        public static List<string[]> BuildTelemetryIdentityRows(CpuIdentityInfo info)
        {
            info ??= new CpuIdentityInfo();
            var rows = new List<string[]>();
            void Add(string name, string value) => rows.Add(new[] { "Identity / " + name, value ?? "N/A" });
            Add("Manufacturer", info.Manufacturer);
            Add("Process / OS / native architecture", info.ProcessArchitecture + " / " + info.OsArchitecture + " / " + info.NativeArchitecture);
            Add("Architecture emulation", info.Emulation);
            Add("Microarchitecture / codename", info.Microarchitecture + " / " + info.Codename);
            Add("Family / model / stepping", info.Family + " / " + info.Model + " / " + info.Stepping);
            Add("Processor groups", info.ProcessorGroups);
            Add("Logical processors / group", info.LogicalProcessorsByGroup);
            Add("NUMA nodes", info.NumaNodes);
            Add("Max frequency (WMI)", info.MaxWmiFrequency);
            Add("CPU packages", info.Packages);
            Add("Cache topology", info.CacheTopology);
            Add("Cache L1I / L1D", info.CacheL1Instructions + " / " + info.CacheL1Data);
            Add("Cache L1 / L2", info.CacheL1 + " / " + info.CacheL2);
            Add("Instructions", info.Instructions);
            Add("Virtualization", info.Virtualization);
            Add("CPUID core type (raw)", info.CoreType);
            Add("WMI error", None(info.WmiError));
            Add("CPUID error", None(info.CpuidError));
            Add("SMBIOS error", None(info.SmbiosError));
            Add("WMI status", info.WmiStatus);
            Add("CPUID status", info.CpuidStatus);
            Add("SMBIOS status", info.SmbiosStatus);
            Add("Architecture status", info.ArchitectureStatus);
            Add("Architecture error", None(info.ArchitectureError));
            Add("Provider conflicts", info.Conflicts.Count == 0 ? "None" : string.Join(" | ", info.Conflicts));
            Add("Topology status", info.TopologyStatus);
            Add("Evidence", string.Join("; ", info.Evidence.Select(e => e.Key + "=" + e.Value.Status + " (" + e.Value.Source + ")")));
            Add("Hybrid flag", info.HybridFlag);
            Add("Core type / efficiency classes", info.HybridCores);
            Add("TDP", info.Tdp);
            Add("Source", info.Source);
            return rows;
        }

        private static string None(string value) => string.IsNullOrWhiteSpace(value) ? "None" : value;
    }
}
