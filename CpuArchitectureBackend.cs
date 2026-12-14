using System;
using System.Runtime.InteropServices;

namespace GPUControlLab
{
    internal sealed class CpuArchitectureSnapshot
    {
        public string ProcessArchitecture = "N/A";
        public string OsArchitecture = "N/A";
        public string NativeArchitecture = "N/A";
        public string Emulation = "N/A";
        public string Status = "NotAvailable";
        public string Error = "";
    }

    internal static class CpuArchitectureBackend
    {
        private const ushort MachineUnknown = 0x0000;
        private const ushort MachineI386 = 0x014C;
        private const ushort MachineArm = 0x01C0;
        private const ushort MachineAmd64 = 0x8664;
        private const ushort MachineArm64 = 0xAA64;

        public static CpuArchitectureSnapshot Read()
        {
            var result = new CpuArchitectureSnapshot
            {
                ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
                OsArchitecture = RuntimeInformation.OSArchitecture.ToString(),
                NativeArchitecture = RuntimeInformation.OSArchitecture.ToString(),
                Emulation = "Unknown",
                Status = "Available"
            };

            if (!OperatingSystem.IsWindows())
            {
                result.Emulation = "NotApplicable";
                return result;
            }

            try
            {
                GetNativeSystemInfo(out NativeSystemInfo native);
                string systemNative = MapMachine(native.ProcessorArchitecture);
                if (systemNative != "N/A") result.NativeArchitecture = systemNative;

                if (IsWow64Process2(GetCurrentProcess(), out ushort processMachine, out ushort nativeMachine))
                {
                    string wowNative = MapMachine(nativeMachine);
                    if (wowNative != "N/A") result.NativeArchitecture = wowNative;
                    result.Emulation = processMachine == MachineUnknown ||
                        string.Equals(result.ProcessArchitecture, result.NativeArchitecture, StringComparison.OrdinalIgnoreCase)
                        ? "None"
                        : "Process emulation or compatibility layer detected";
                }
                else
                {
                    result.Emulation = string.Equals(result.ProcessArchitecture, result.NativeArchitecture, StringComparison.OrdinalIgnoreCase)
                        ? "None"
                        : "Unknown compatibility layer";
                }
            }
            catch (EntryPointNotFoundException)
            {
                result.Status = "Unsupported";
                result.Error = "IsWow64Process2 is unavailable on this Windows version.";
                result.Emulation = "Unknown";
            }
            catch (Exception ex)
            {
                result.Status = "ReadError";
                result.Error = ex.GetType().Name + ": " + ex.Message;
                result.Emulation = "Unknown";
            }

            return result;
        }

        internal static string MapMachine(ushort machine) => machine switch
        {
            MachineI386 => "X86",
            MachineAmd64 => "X64",
            MachineArm => "ARM",
            MachineArm64 => "ARM64",
            _ => "N/A"
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeSystemInfo
        {
            public ushort ProcessorArchitecture;
            public ushort Reserved;
            public uint PageSize;
            public IntPtr MinimumApplicationAddress;
            public IntPtr MaximumApplicationAddress;
            public IntPtr ActiveProcessorMask;
            public uint NumberOfProcessors;
            public uint ProcessorType;
            public uint AllocationGranularity;
            public ushort ProcessorLevel;
            public ushort ProcessorRevision;
        }

        [DllImport("kernel32.dll")]
        private static extern void GetNativeSystemInfo(out NativeSystemInfo systemInfo);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();
    }
}
