using System;
using System.Runtime.InteropServices;

namespace GPUControlLab
{
    internal sealed class CpuSmbiosSnapshot
    {
        public string Manufacturer = "N/A";
        public string Name = "N/A";
        public string Socket = "N/A";
        public string Status = "NotAvailable";
        public string Error = "";
    }

    internal static class CpuSmbiosBackend
    {
        private const uint RawSmbiosProvider = 0x52534D42;

        public static CpuSmbiosSnapshot Read()
        {
            var result = new CpuSmbiosSnapshot();
            if (!OperatingSystem.IsWindows())
            {
                result.Status = "Unsupported";
                result.Error = "Raw SMBIOS firmware tables require Windows.";
                return result;
            }

            try
            {
                uint size = GetSystemFirmwareTable(RawSmbiosProvider, 0, IntPtr.Zero, 0);
                if (size < 8 || size > int.MaxValue)
                {
                    result.Status = "NotAvailable";
                    result.Error = "Windows returned no usable raw SMBIOS table.";
                    return result;
                }

                IntPtr buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    uint written = GetSystemFirmwareTable(RawSmbiosProvider, 0, buffer, size);
                    if (written < 8 || written > size)
                    {
                        result.Status = "ReadError";
                        result.Error = "Raw SMBIOS table size changed or was incomplete.";
                        return result;
                    }

                    byte[] bytes = new byte[(int)written];
                    Marshal.Copy(buffer, bytes, 0, bytes.Length);
                    CpuSmbiosSnapshot parsed = Parse(bytes);
                    parsed.Status = parsed.Status == "Available" ? "Available" : "NotAvailable";
                    return parsed;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch (Exception ex)
            {
                result.Status = "ReadError";
                result.Error = ex.GetType().Name + ": " + ex.Message;
                return result;
            }
        }

        internal static CpuSmbiosSnapshot Parse(byte[] raw)
        {
            var result = new CpuSmbiosSnapshot();
            if (raw == null || raw.Length < 8)
            {
                result.Error = "SMBIOS wrapper is truncated.";
                return result;
            }

            uint declaredLength = BitConverter.ToUInt32(raw, 4);
            int tableStart = 8;
            int tableLength = (int)Math.Min(declaredLength, (uint)(raw.Length - tableStart));
            int tableEnd = tableStart + tableLength;
            for (int offset = tableStart; offset + 4 <= tableEnd;)
            {
                byte type = raw[offset];
                byte formattedLength = raw[offset + 1];
                if (formattedLength < 4 || offset + formattedLength > tableEnd)
                    break;

                int stringStart = offset + formattedLength;
                int next = FindStringAreaEnd(raw, stringStart, tableEnd);
                if (type == 4)
                {
                    result.Socket = ReadString(raw, stringStart, tableEnd, ReadIndex(raw, offset, 4, formattedLength));
                    result.Manufacturer = ReadString(raw, stringStart, tableEnd, ReadIndex(raw, offset, 7, formattedLength));
                    result.Name = ReadString(raw, stringStart, tableEnd, ReadIndex(raw, offset, 16, formattedLength));
                    if (result.Socket != "N/A" || result.Manufacturer != "N/A" || result.Name != "N/A")
                    {
                        result.Status = "Available";
                        return result;
                    }
                }

                if (next <= offset) break;
                offset = next;
                if (type == 127) break;
            }

            result.Error = "No SMBIOS Processor Information structure (type 4) supplied usable strings.";
            return result;
        }

        private static byte ReadIndex(byte[] raw, int structureOffset, int relativeOffset, int formattedLength)
        {
            return relativeOffset >= 4 && relativeOffset < formattedLength &&
                structureOffset >= 0 && structureOffset + relativeOffset < raw.Length
                ? raw[structureOffset + relativeOffset]
                : (byte)0;
        }

        private static int FindStringAreaEnd(byte[] raw, int start, int end)
        {
            for (int i = start; i + 1 < end; i++)
                if (raw[i] == 0 && raw[i + 1] == 0)
                    return i + 2;
            return end;
        }

        private static string ReadString(byte[] raw, int start, int end, byte index)
        {
            if (index == 0) return "N/A";
            int current = 1;
            int offset = start;
            while (offset < end)
            {
                int terminator = offset;
                while (terminator < end && raw[terminator] != 0) terminator++;
                if (current == index)
                {
                    string value = System.Text.Encoding.ASCII.GetString(raw, offset, terminator - offset).Trim();
                    return string.IsNullOrWhiteSpace(value) ? "N/A" : value;
                }
                current++;
                if (terminator >= end || terminator + 1 >= end || raw[terminator + 1] == 0) break;
                offset = terminator + 1;
            }
            return "N/A";
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetSystemFirmwareTable(
            uint firmwareTableProviderSignature,
            uint firmwareTableId,
            IntPtr firmwareTableBuffer,
            uint bufferSize);
    }
}
