using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GPUControlLab
{
    internal sealed class NvmlNative : IDisposable
    {
        public const int Success = 0;
        public const int ErrorUninitialized = 1;
        public const int ErrorInvalidArgument = 2;
        public const int ErrorNotSupported = 3;
        public const int ErrorNoPermission = 4;

        private IntPtr _lib;
        private bool _initialized;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Utilization
        {
            public uint gpu;
            public uint memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MemoryInfo
        {
            public ulong total;
            public ulong free;
            public ulong used;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int InitDelegate();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ShutdownDelegate();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ErrorStringDelegate(int result);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetCountDelegate(out uint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetHandleByIndexDelegate(uint index, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetStringDelegate(IntPtr device, IntPtr buffer, uint length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SystemStringDelegate(IntPtr buffer, uint length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetUIntDelegate(IntPtr device, out uint value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetClockDelegate(IntPtr device, uint clockType, out uint mhz);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetTemperatureDelegate(IntPtr device, uint sensorType, out uint temperature);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetUtilizationDelegate(IntPtr device, out Utilization utilization);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetMemoryInfoDelegate(IntPtr device, out MemoryInfo memory);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetFanSpeedV2Delegate(IntPtr device, uint fan, out uint speed);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetTargetFanSpeedDelegate(IntPtr device, uint fan, out uint speed);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetMinMaxFanSpeedDelegate(IntPtr device, out uint min, out uint max);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SetFanSpeedV2Delegate(IntPtr device, uint fan, uint speed);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SetDefaultFanSpeedV2Delegate(IntPtr device, uint fan);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetIntDelegate(IntPtr device, out int value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetMinMaxIntDelegate(IntPtr device, out int min, out int max);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SetIntDelegate(IntPtr device, int value);

        private InitDelegate _init;
        private ShutdownDelegate _shutdown;
        private ErrorStringDelegate _errorString;
        private GetCountDelegate _getCount;
        private GetHandleByIndexDelegate _getHandle;
        private GetStringDelegate _getName;
        private GetStringDelegate _getVbios;
        private SystemStringDelegate _getDriverVersion;
        private GetTemperatureDelegate _getTemperature;
        private GetClockDelegate _getClock;
        private GetUtilizationDelegate _getUtil;
        private GetMemoryInfoDelegate _getMemory;
        private GetUIntDelegate _getPower;
        private GetUIntDelegate _getPowerLimit;
        private GetUIntDelegate _getCurrPcieLinkGeneration;
        private GetUIntDelegate _getMaxPcieLinkGeneration;
        private GetUIntDelegate _getCurrPcieLinkWidth;
        private GetUIntDelegate _getMaxPcieLinkWidth;
        private GetUIntDelegate _getNumFans;
        private GetFanSpeedV2Delegate _getFanSpeedV2;
        private GetTargetFanSpeedDelegate _getTargetFanSpeed;
        private GetMinMaxFanSpeedDelegate _getMinMaxFanSpeed;
        private SetFanSpeedV2Delegate _setFanSpeedV2;
        private SetDefaultFanSpeedV2Delegate _setDefaultFanSpeedV2;

        private GetIntDelegate _getCoreOffset;
        private GetIntDelegate _getMemOffset;
        private GetMinMaxIntDelegate _getCoreOffsetRange;
        private GetMinMaxIntDelegate _getMemOffsetRange;
        private SetIntDelegate _setCoreOffset;
        private SetIntDelegate _setMemOffset;

        public bool IsAvailable => _initialized;
        public string LoadedPath { get; private set; } = "";

        // Capability introspection used by the modular hardware inventory.
        // These properties only report whether the corresponding NVML export exists;
        // they never perform a write while detecting capabilities.
        public bool CanReadPcieLink => _getCurrPcieLinkGeneration != null || _getCurrPcieLinkWidth != null;
        public bool CanReadFanSpeed => _getFanSpeedV2 != null;
        public bool CanWriteFanSpeed => _setFanSpeedV2 != null;
        public bool CanRestoreFanDefault => _setDefaultFanSpeedV2 != null;
        public bool CanReadCoreOffset => _getCoreOffset != null || _getCoreOffsetRange != null;
        public bool CanWriteCoreOffset => _setCoreOffset != null;
        public bool CanReadMemoryOffset => _getMemOffset != null || _getMemOffsetRange != null;
        public bool CanWriteMemoryOffset => _setMemOffset != null;

        public bool Initialize(out string error)
        {
            error = "";
            if (_initialized) return true;

            var candidates = new List<string>
            {
                "nvml.dll",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "nvml.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll")
            };

            foreach (string c in candidates)
            {
                try
                {
                    if (NativeLibrary.TryLoad(c, out _lib))
                    {
                        LoadedPath = c;
                        break;
                    }
                }
                catch { }
            }

            if (_lib == IntPtr.Zero)
            {
                error = "nvml.dll no encontrada.";
                return false;
            }

            try
            {
                _init = Req<InitDelegate>("nvmlInit_v2");
                _shutdown = Opt<ShutdownDelegate>("nvmlShutdown");
                _errorString = Opt<ErrorStringDelegate>("nvmlErrorString");
                _getCount = Req<GetCountDelegate>("nvmlDeviceGetCount_v2");
                _getHandle = Req<GetHandleByIndexDelegate>("nvmlDeviceGetHandleByIndex_v2");
                _getName = Req<GetStringDelegate>("nvmlDeviceGetName");
                _getVbios = Opt<GetStringDelegate>("nvmlDeviceGetVbiosVersion");
                _getDriverVersion = Opt<SystemStringDelegate>("nvmlSystemGetDriverVersion");
                _getTemperature = Opt<GetTemperatureDelegate>("nvmlDeviceGetTemperature");
                _getClock = Opt<GetClockDelegate>("nvmlDeviceGetClockInfo");
                _getUtil = Opt<GetUtilizationDelegate>("nvmlDeviceGetUtilizationRates");
                _getMemory = Opt<GetMemoryInfoDelegate>("nvmlDeviceGetMemoryInfo");
                _getPower = Opt<GetUIntDelegate>("nvmlDeviceGetPowerUsage");
                _getPowerLimit = Opt<GetUIntDelegate>("nvmlDeviceGetPowerManagementLimit");
                _getCurrPcieLinkGeneration = Opt<GetUIntDelegate>("nvmlDeviceGetCurrPcieLinkGeneration");
                _getMaxPcieLinkGeneration = Opt<GetUIntDelegate>("nvmlDeviceGetMaxPcieLinkGeneration");
                _getCurrPcieLinkWidth = Opt<GetUIntDelegate>("nvmlDeviceGetCurrPcieLinkWidth");
                _getMaxPcieLinkWidth = Opt<GetUIntDelegate>("nvmlDeviceGetMaxPcieLinkWidth");
                _getNumFans = Opt<GetUIntDelegate>("nvmlDeviceGetNumFans");

                _getFanSpeedV2 = Opt<GetFanSpeedV2Delegate>("nvmlDeviceGetFanSpeed_v2");
                _getTargetFanSpeed = Opt<GetTargetFanSpeedDelegate>("nvmlDeviceGetTargetFanSpeed");
                _getMinMaxFanSpeed = Opt<GetMinMaxFanSpeedDelegate>("nvmlDeviceGetMinMaxFanSpeed");
                _setFanSpeedV2 = Opt<SetFanSpeedV2Delegate>("nvmlDeviceSetFanSpeed_v2");
                _setDefaultFanSpeedV2 = Opt<SetDefaultFanSpeedV2Delegate>("nvmlDeviceSetDefaultFanSpeed_v2");

                _getCoreOffset = Opt<GetIntDelegate>("nvmlDeviceGetGpcClkVfOffset");
                _getMemOffset = Opt<GetIntDelegate>("nvmlDeviceGetMemClkVfOffset");
                _getCoreOffsetRange = Opt<GetMinMaxIntDelegate>("nvmlDeviceGetGpcClkMinMaxVfOffset");
                _getMemOffsetRange = Opt<GetMinMaxIntDelegate>("nvmlDeviceGetMemClkMinMaxVfOffset");
                _setCoreOffset = Opt<SetIntDelegate>("nvmlDeviceSetGpcClkVfOffset");
                _setMemOffset = Opt<SetIntDelegate>("nvmlDeviceSetMemClkVfOffset");

                int r = _init();
                if (r != Success)
                {
                    error = "nvmlInit_v2: " + Describe(r);
                    return false;
                }

                _initialized = true;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Dispose();
                return false;
            }
        }

        private T Req<T>(string name) where T : Delegate
        {
            if (!NativeLibrary.TryGetExport(_lib, name, out IntPtr p) || p == IntPtr.Zero)
                throw new MissingMethodException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }

        private T Opt<T>(string name) where T : Delegate
        {
            if (!NativeLibrary.TryGetExport(_lib, name, out IntPtr p) || p == IntPtr.Zero)
                return null;
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }

        public string Describe(int r)
        {
            if (_errorString != null)
            {
                try
                {
                    string s = Marshal.PtrToStringAnsi(_errorString(r));
                    if (!string.IsNullOrWhiteSpace(s))
                        return $"{s} ({r})";
                }
                catch { }
            }
            return "NVML status " + r;
        }

        private string ReadString(GetStringDelegate fn, IntPtr device, uint length, out int status)
        {
            status = ErrorNotSupported;
            if (fn == null) return "--";
            IntPtr p = Marshal.AllocHGlobal((int)length);
            try
            {
                for (int i = 0; i < length; i++) Marshal.WriteByte(p, i, 0);
                status = fn(device, p, length);
                return status == Success ? (Marshal.PtrToStringAnsi(p) ?? "--") : "--";
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        public string GetDriverVersion()
        {
            if (_getDriverVersion == null) return "--";
            IntPtr p = Marshal.AllocHGlobal(96);
            try
            {
                for (int i = 0; i < 96; i++) Marshal.WriteByte(p, i, 0);
                int r = _getDriverVersion(p, 96);
                return r == Success ? (Marshal.PtrToStringAnsi(p) ?? "--") : Describe(r);
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        public uint GetDeviceCount(out int status)
        {
            status = ErrorUninitialized;
            if (!_initialized) return 0;
            uint c;
            status = _getCount(out c);
            return status == Success ? c : 0;
        }

        public IntPtr GetDevice(uint index, out int status)
        {
            status = ErrorUninitialized;
            if (!_initialized) return IntPtr.Zero;
            IntPtr d;
            status = _getHandle(index, out d);
            return status == Success ? d : IntPtr.Zero;
        }

        public string GetName(IntPtr d, out int status) => ReadString(_getName, d, 128, out status);
        public string GetVbiosVersion(IntPtr d, out int status) => ReadString(_getVbios, d, 64, out status);

        public bool TryGetTemperature(IntPtr d, out uint v, out int s)
        {
            v = 0; if (_getTemperature == null) { s = ErrorNotSupported; return false; }
            s = _getTemperature(d, 0, out v); return s == Success;
        }

        public bool TryGetClock(IntPtr d, uint type, out uint v, out int s)
        {
            v = 0; if (_getClock == null) { s = ErrorNotSupported; return false; }
            s = _getClock(d, type, out v); return s == Success;
        }

        public bool TryGetUtil(IntPtr d, out Utilization v, out int s)
        {
            v = default; if (_getUtil == null) { s = ErrorNotSupported; return false; }
            s = _getUtil(d, out v); return s == Success;
        }

        public bool TryGetMemory(IntPtr d, out MemoryInfo v, out int s)
        {
            v = default; if (_getMemory == null) { s = ErrorNotSupported; return false; }
            s = _getMemory(d, out v); return s == Success;
        }

        public bool TryGetPower(IntPtr d, out uint v, out int s)
        {
            v = 0; if (_getPower == null) { s = ErrorNotSupported; return false; }
            s = _getPower(d, out v); return s == Success;
        }

        public bool TryGetPowerLimit(IntPtr d, out uint v, out int s)
        {
            v = 0; if (_getPowerLimit == null) { s = ErrorNotSupported; return false; }
            s = _getPowerLimit(d, out v); return s == Success;
        }

        public bool TryGetPcieLink(IntPtr d, out uint? currentGeneration, out uint? currentWidth, out uint? maxGeneration, out uint? maxWidth)
        {
            currentGeneration = null;
            currentWidth = null;
            maxGeneration = null;
            maxWidth = null;
            if (!_initialized || d == IntPtr.Zero) return false;

            if (_getCurrPcieLinkGeneration != null && _getCurrPcieLinkGeneration(d, out uint cg) == Success)
                currentGeneration = cg;
            if (_getCurrPcieLinkWidth != null && _getCurrPcieLinkWidth(d, out uint cw) == Success)
                currentWidth = cw;
            if (_getMaxPcieLinkGeneration != null && _getMaxPcieLinkGeneration(d, out uint mg) == Success)
                maxGeneration = mg;
            if (_getMaxPcieLinkWidth != null && _getMaxPcieLinkWidth(d, out uint mw) == Success)
                maxWidth = mw;

            return currentGeneration.HasValue || currentWidth.HasValue || maxGeneration.HasValue || maxWidth.HasValue;
        }

        public bool TryGetNumFans(IntPtr d, out uint v, out int s)
        {
            v = 0; if (_getNumFans == null) { s = ErrorNotSupported; return false; }
            s = _getNumFans(d, out v); return s == Success;
        }

        public bool TryGetFanSpeed(IntPtr d, uint fan, out uint v, out int s)
        {
            v = 0; if (_getFanSpeedV2 == null) { s = ErrorNotSupported; return false; }
            s = _getFanSpeedV2(d, fan, out v); return s == Success;
        }

        public bool TryGetTargetFanSpeed(IntPtr d, uint fan, out uint v, out int s)
        {
            v = 0; if (_getTargetFanSpeed == null) { s = ErrorNotSupported; return false; }
            s = _getTargetFanSpeed(d, fan, out v); return s == Success;
        }

        public bool TryGetFanRange(IntPtr d, out uint min, out uint max, out int s)
        {
            min = 0; max = 100;
            if (_getMinMaxFanSpeed == null) { s = ErrorNotSupported; return false; }
            s = _getMinMaxFanSpeed(d, out min, out max); return s == Success;
        }

        public int SetFanSpeed(IntPtr d, uint fan, uint speed)
        {
            if (_setFanSpeedV2 == null) return ErrorNotSupported;
            return _setFanSpeedV2(d, fan, Math.Min(speed, 100u));
        }

        public int RestoreFan(IntPtr d, uint fan)
        {
            if (_setDefaultFanSpeedV2 == null) return ErrorNotSupported;
            return _setDefaultFanSpeedV2(d, fan);
        }

        public bool TryGetCoreOffset(IntPtr d, out int v, out int s)
        {
            v = 0; if (_getCoreOffset == null) { s = ErrorNotSupported; return false; }
            s = _getCoreOffset(d, out v); return s == Success;
        }

        public bool TryGetMemOffset(IntPtr d, out int v, out int s)
        {
            v = 0; if (_getMemOffset == null) { s = ErrorNotSupported; return false; }
            s = _getMemOffset(d, out v); return s == Success;
        }

        public bool TryGetCoreOffsetRange(IntPtr d, out int min, out int max, out int s)
        {
            min = max = 0; if (_getCoreOffsetRange == null) { s = ErrorNotSupported; return false; }
            s = _getCoreOffsetRange(d, out min, out max); return s == Success;
        }

        public bool TryGetMemOffsetRange(IntPtr d, out int min, out int max, out int s)
        {
            min = max = 0; if (_getMemOffsetRange == null) { s = ErrorNotSupported; return false; }
            s = _getMemOffsetRange(d, out min, out max); return s == Success;
        }

        public int SetCoreOffset(IntPtr d, int v) => _setCoreOffset == null ? ErrorNotSupported : _setCoreOffset(d, v);
        public int SetMemOffset(IntPtr d, int v) => _setMemOffset == null ? ErrorNotSupported : _setMemOffset(d, v);

        public string Capabilities()
        {
            var sb = new StringBuilder();
            sb.AppendLine("NVML exports:");
            sb.AppendLine($" fan get v2:        {(_getFanSpeedV2 != null ? "YES" : "NO")}");
            sb.AppendLine($" fan target:        {(_getTargetFanSpeed != null ? "YES" : "NO")}");
            sb.AppendLine($" fan min/max:       {(_getMinMaxFanSpeed != null ? "YES" : "NO")}");
            sb.AppendLine($" fan set v2:        {(_setFanSpeedV2 != null ? "YES" : "NO")}");
            sb.AppendLine($" fan restore:       {(_setDefaultFanSpeedV2 != null ? "YES" : "NO")}");
            sb.AppendLine($" core offset set:   {(_setCoreOffset != null ? "YES" : "NO")}");
            sb.AppendLine($" memory offset set: {(_setMemOffset != null ? "YES" : "NO")}");
            sb.AppendLine($" VBIOS version:     {(_getVbios != null ? "YES" : "NO")}");
            return sb.ToString();
        }

        public void Dispose()
        {
            if (_initialized && _shutdown != null)
            {
                try { _shutdown(); } catch { }
            }
            _initialized = false;
            if (_lib != IntPtr.Zero)
            {
                try { NativeLibrary.Free(_lib); } catch { }
                _lib = IntPtr.Zero;
            }
        }
    }
}
