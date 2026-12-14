using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GPUControlLab
{
    internal sealed class CpuTopologySnapshot
    {
        public string ProcessorGroups = "N/A";
        public string TotalLogicalProcessors = "N/A";
        public string LogicalProcessorsByGroup = "N/A";
        public string PhysicalCores = "N/A";
        public string Packages = "N/A";
        public string NumaNodes = "N/A";
        public string CacheTopology = "N/A";
        public string Error = "";

        public bool IsAvailable => ProcessorGroups != "N/A" && TotalLogicalProcessors != "N/A";
    }

    internal static class CpuTopologyBackend
    {
        private const ushort AllProcessorGroups = 0xFFFF;

        public static CpuTopologySnapshot Read()
        {
            var result = new CpuTopologySnapshot();
            if (!OperatingSystem.IsWindows())
            {
                result.Error = "Windows processor-group APIs are unavailable on this operating system.";
                return result;
            }

            try
            {
                ushort groups = GetActiveProcessorGroupCount();
                if (groups == 0)
                {
                    result.Error = "GetActiveProcessorGroupCount returned zero.";
                    return result;
                }

                var counts = new string[groups];
                uint total = 0;
                for (ushort group = 0; group < groups; group++)
                {
                    uint count = GetActiveProcessorCount(group);
                    counts[group] = count.ToString();
                    total += count;
                }

                uint aggregate = total > 0 ? total : GetActiveProcessorCount(AllProcessorGroups);
                if (aggregate == 0)
                {
                    result.Error = "Windows reported zero active logical processors.";
                    return result;
                }

                result.ProcessorGroups = groups.ToString();
                result.TotalLogicalProcessors = aggregate.ToString();
                result.LogicalProcessorsByGroup = string.Join(", ", counts);
                result.PhysicalCores = CountRelationshipRecords(RelationProcessorCore);
                result.Packages = CountRelationshipRecords(RelationProcessorPackage);
                result.NumaNodes = CountRelationshipRecords(RelationNumaNodeEx);
                if (result.NumaNodes == "N/A")
                    result.NumaNodes = CountRelationshipRecords(RelationNumaNode);
                result.CacheTopology = ReadCacheTopology();
            }
            catch (Exception ex)
            {
                result.Error = ex.GetType().Name + ": " + ex.Message;
            }

            return result;
        }

        private static string CountRelationshipRecords(int relationship)
        {
            uint length = 0;
            GetLogicalProcessorInformationEx(relationship, IntPtr.Zero, ref length);
            if (length == 0 || length > int.MaxValue) return "N/A";

            IntPtr buffer = Marshal.AllocHGlobal((int)length);
            try
            {
                if (!GetLogicalProcessorInformationEx(relationship, buffer, ref length))
                    return "N/A";

                byte[] bytes = new byte[(int)length];
                Marshal.Copy(buffer, bytes, 0, (int)length);
                int count = CpuTopologyRecordParser.CountRecords(bytes);
                return count > 0 ? count.ToString() : "N/A";
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static string ReadCacheTopology()
        {
            uint length = 0;
            GetLogicalProcessorInformationEx(RelationCache, IntPtr.Zero, ref length);
            if (length == 0 || length > int.MaxValue) return "N/A";

            IntPtr buffer = Marshal.AllocHGlobal((int)length);
            try
            {
                if (!GetLogicalProcessorInformationEx(RelationCache, buffer, ref length))
                    return "N/A";

                byte[] bytes = new byte[(int)length];
                Marshal.Copy(buffer, bytes, 0, (int)length);
                return CpuTopologyRecordParser.DescribeCacheRecords(bytes);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private const int RelationProcessorCore = 0;
        private const int RelationNumaNode = 1;
        private const int RelationProcessorPackage = 3;
        private const int RelationCache = 2;
        private const int RelationNumaNodeEx = 6;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern ushort GetActiveProcessorGroupCount();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetActiveProcessorCount(ushort groupNumber);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformationEx(
            int relationshipType,
            IntPtr buffer,
            ref uint returnedLength);
    }

    internal static class CpuTopologyRecordParser
    {
        public static int CountRecords(byte[] buffer)
        {
            if (buffer == null) return 0;

            int count = 0;
            int offset = 0;
            while (offset + 8 <= buffer.Length)
            {
                uint size = BitConverter.ToUInt32(buffer, offset + 4);
                if (size < 8 || size > buffer.Length - offset) break;
                count++;
                offset += checked((int)size);
            }

            return count;
        }

        public static string DescribeCacheRecords(byte[] buffer)
        {
            if (buffer == null) return "N/A";

            var entries = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int offset = 0;
            while (offset + 20 <= buffer.Length)
            {
                uint size = BitConverter.ToUInt32(buffer, offset + 4);
                if (size < 20 || size > buffer.Length - offset) break;

                byte level = buffer[offset + 8];
                ushort lineSize = BitConverter.ToUInt16(buffer, offset + 10);
                uint cacheSize = BitConverter.ToUInt32(buffer, offset + 12);
                byte type = buffer[offset + 16];
                if (level > 0 && cacheSize > 0)
                {
                    string typeName = type switch
                    {
                        1 => "Instruction",
                        2 => "Data",
                        3 => "Trace",
                        _ => "Unified"
                    };
                    string key = "L" + level + " " + typeName + " " + FormatBytes(cacheSize) +
                                 (lineSize > 0 ? " line " + lineSize + " B" : "");
                    entries[key] = entries.TryGetValue(key, out int current) ? current + 1 : 1;
                }

                offset += checked((int)size);
            }

            if (entries.Count == 0) return "N/A";
            var parts = new List<string>();
            foreach (var entry in entries)
                parts.Add(entry.Key + " x" + entry.Value);
            return string.Join(", ", parts);
        }

        private static string FormatBytes(uint bytes)
        {
            if (bytes >= 1024 * 1024 && bytes % (1024 * 1024) == 0)
                return (bytes / (1024 * 1024)) + " MB";
            if (bytes >= 1024 && bytes % 1024 == 0)
                return (bytes / 1024) + " KB";
            return bytes + " B";
        }
    }
}
