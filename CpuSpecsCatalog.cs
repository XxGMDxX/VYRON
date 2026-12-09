using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GPUControlLab
{
    internal sealed class CpuSpecEntry
    {
        public string MatchName { get; set; }
        public string Microarchitecture { get; set; }
        public string Codename { get; set; }
        public string Socket { get; set; }
        public string BaseFrequency { get; set; }
        public string TurboMaximum { get; set; }
        public string Tdp { get; set; }
        public string Lithography { get; set; }
        public string CacheL1 { get; set; }
        public string CacheL2 { get; set; }
        public string CacheL3 { get; set; }
        public string NominalCores { get; set; }
        public string NominalThreads { get; set; }
        public string Source { get; set; }
    }

    internal sealed class CpuSpecsCatalog
    {
        private readonly List<CpuSpecEntry> _entries;
        private CpuSpecsCatalog(List<CpuSpecEntry> entries) { _entries = entries; }

        public static CpuSpecsCatalog Load()
        {
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "CpuSpecsCatalog.json");
                if (File.Exists(path))
                {
                    var entries = JsonSerializer.Deserialize<List<CpuSpecEntry>>(File.ReadAllText(path));
                    return new CpuSpecsCatalog(entries ?? new List<CpuSpecEntry>());
                }
            }
            catch { }
            return new CpuSpecsCatalog(new List<CpuSpecEntry>());
        }

        public CpuSpecEntry FindExact(string processorName)
        {
            string normalized = Normalize(processorName);
            return _entries.FirstOrDefault(x => Normalize(x.MatchName) == normalized);
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            return new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        }
    }
}
