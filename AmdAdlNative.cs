using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace GPUControlLab
{
    /// <summary>
    /// Minimal AMD ADL2 backend used as a compatibility fallback for Radeon GPUs.
    /// It dynamically loads the ADL runtime shipped with the AMD display driver and
    /// only exposes operations whose entry points/capability flags are actually present.
    /// Capability probing is read-only; no test writes are performed.
    /// </summary>
    internal sealed class AmdAdlNative : IDisposable
    {
        public const int AdlOk = 0;
        public const int FanSpeedTypePercent = 1;
        public const int FanSpeedTypeRpm = 2;
        public const int FanFlagUserDefined = 1;
        public const int FanSupportsPercentRead = 1;
        public const int FanSupportsPercentWrite = 2;
        public const int FanSupportsRpmRead = 4;
        public const int FanSupportsRpmWrite = 8;
        private const int AmdVendorId = 0x1002;
        private const int MaxPath = 256;

        internal sealed class Adapter
        {
            public int AdapterIndex;
            public string Name = "AMD Radeon GPU";
            public string PnpString = "";
            public int BusNumber;
            public int DeviceNumber;
            public int FunctionNumber;
            public bool OverdriveSupported;
            public bool OverdriveEnabled;
            public int OverdriveVersion;
            public bool CanReadTemperature;
            public bool CanReadActivity;
            public bool CanReadFanPercent;
            public bool CanWriteFanPercent;
            public bool CanReadFanRpm;
            public bool CanRestoreFanDefault;

            public string PciLocation => BusNumber >= 0
                ? $"PCI {BusNumber}:{DeviceNumber}:{FunctionNumber}"
                : "PCI location unavailable";
        }

        internal readonly struct ActivitySnapshot
        {
            public readonly float CoreClockMhz;
            public readonly float MemoryClockMhz;
            public readonly int UtilizationPercent;

            public ActivitySnapshot(float coreClockMhz, float memoryClockMhz, int utilizationPercent)
            {
                CoreClockMhz = coreClockMhz;
                MemoryClockMhz = memoryClockMhz;
                UtilizationPercent = utilizationPercent;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct AdapterInfo
        {
            public int Size;
            public int AdapterIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string Udid;
            public int BusNumber;
            public int DeviceNumber;
            public int FunctionNumber;
            public int VendorId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string AdapterName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string DisplayName;
            public int Present;
            public int Exist;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string DriverPath;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string DriverPathExt;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string PnpString;
            public int OsDisplayIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlPmActivity
        {
            public int Size;
            public int EngineClock;
            public int MemoryClock;
            public int Vddc;
            public int ActivityPercent;
            public int CurrentPerformanceLevel;
            public int CurrentBusSpeed;
            public int CurrentBusLanes;
            public int MaximumBusLanes;
            public int Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlTemperature
        {
            public int Size;
            public int Temperature;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlFanSpeedValue
        {
            public int Size;
            public int SpeedType;
            public int FanSpeed;
            public int Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlFanSpeedInfo
        {
            public int Size;
            public int Flags;
            public int MinPercent;
            public int MaxPercent;
            public int MinRpm;
            public int MaxRpm;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr MemoryAllocDelegate(int size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int MainControlCreateDelegate(MemoryAllocDelegate callback, int connectedAdapters, ref IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int MainControlDestroyDelegate(IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdapterNumberDelegate(IntPtr context, ref int numberOfAdapters);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdapterInfoDelegate(IntPtr context, IntPtr adapterInfo, int inputSize);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int OverdriveCapsDelegate(IntPtr context, int adapterIndex, ref int supported, ref int enabled, ref int version);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CurrentActivityDelegate(IntPtr context, int adapterIndex, ref AdlPmActivity activity);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int TemperatureGetDelegate(IntPtr context, int adapterIndex, int thermalControllerIndex, ref AdlTemperature temperature);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FanSpeedInfoGetDelegate(IntPtr context, int adapterIndex, int thermalControllerIndex, ref AdlFanSpeedInfo fanSpeedInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FanSpeedGetDelegate(IntPtr context, int adapterIndex, int thermalControllerIndex, ref AdlFanSpeedValue fanSpeedValue);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FanSpeedSetDelegate(IntPtr context, int adapterIndex, int thermalControllerIndex, ref AdlFanSpeedValue fanSpeedValue);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FanSpeedDefaultDelegate(IntPtr context, int adapterIndex, int thermalControllerIndex);

        private readonly object _sync = new object();
        private readonly List<Adapter> _adapters = new List<Adapter>();
        private IntPtr _library;
        private IntPtr _context;
        private MemoryAllocDelegate _memoryAlloc;
        private MainControlCreateDelegate _mainCreate;
        private MainControlDestroyDelegate _mainDestroy;
        private AdapterNumberDelegate _adapterNumber;
        private AdapterInfoDelegate _adapterInfo;
        private OverdriveCapsDelegate _overdriveCaps;
        private CurrentActivityDelegate _currentActivity;
        private TemperatureGetDelegate _temperatureGet;
        private FanSpeedInfoGetDelegate _fanInfoGet;
        private FanSpeedGetDelegate _fanGet;
        private FanSpeedSetDelegate _fanSet;
        private FanSpeedDefaultDelegate _fanDefault;

        public bool IsAvailable { get; private set; }
        public string LastError { get; private set; } = "";
        public IReadOnlyList<Adapter> Adapters => _adapters;
        internal IntPtr Context => _context;

        public bool Initialize(out string message)
        {
            lock (_sync)
            {
                if (IsAvailable)
                {
                    message = $"OK ({_adapters.Count} AMD adapters)";
                    return true;
                }

                try
                {
                    string dllName = Environment.Is64BitProcess ? "atiadlxx.dll" : "atiadlxy.dll";
                    string dllPath = Path.Combine(Environment.SystemDirectory, dllName);
                    if (!NativeLibrary.TryLoad(dllPath, out _library) && !NativeLibrary.TryLoad(dllName, out _library))
                    {
                        LastError = "AMD ADL runtime not found.";
                        message = LastError;
                        return false;
                    }

                    if (!TryGetExport("ADL2_Main_Control_Create", out _mainCreate) ||
                        !TryGetExport("ADL2_Main_Control_Destroy", out _mainDestroy) ||
                        !TryGetExport("ADL2_Adapter_NumberOfAdapters_Get", out _adapterNumber) ||
                        !TryGetExport("ADL2_Adapter_AdapterInfo_Get", out _adapterInfo))
                    {
                        LastError = "AMD ADL runtime is present but required ADL2 entry points are missing.";
                        message = LastError;
                        DisposeNative();
                        return false;
                    }

                    TryGetExport("ADL2_Overdrive_Caps", out _overdriveCaps);
                    TryGetExport("ADL2_Overdrive5_CurrentActivity_Get", out _currentActivity);
                    TryGetExport("ADL2_Overdrive5_Temperature_Get", out _temperatureGet);
                    TryGetExport("ADL2_Overdrive5_FanSpeedInfo_Get", out _fanInfoGet);
                    TryGetExport("ADL2_Overdrive5_FanSpeed_Get", out _fanGet);
                    TryGetExport("ADL2_Overdrive5_FanSpeed_Set", out _fanSet);
                    TryGetExport("ADL2_Overdrive5_FanSpeedToDefault_Set", out _fanDefault);

                    _memoryAlloc = delegate(int size) { return Marshal.AllocHGlobal(size); };
                    int createStatus = _mainCreate(_memoryAlloc, 1, ref _context);
                    if (!Succeeded(createStatus) || _context == IntPtr.Zero)
                    {
                        LastError = "ADL2_Main_Control_Create failed: " + Describe(createStatus);
                        message = LastError;
                        DisposeNative();
                        return false;
                    }

                    EnumerateAdapters();
                    IsAvailable = true;
                    LastError = "";
                    message = $"OK ({_adapters.Count} AMD adapters)";
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    message = LastError;
                    DisposeNative();
                    return false;
                }
            }
        }

        private void EnumerateAdapters()
        {
            _adapters.Clear();

            int count = 0;
            int status = _adapterNumber(_context, ref count);
            if (!Succeeded(status) || count <= 0)
                return;

            int elementSize = Marshal.SizeOf<AdapterInfo>();
            IntPtr buffer = Marshal.AllocHGlobal(elementSize * count);
            try
            {
                status = _adapterInfo(_context, buffer, elementSize * count);
                if (!Succeeded(status))
                    return;

                var physicalKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < count; i++)
                {
                    IntPtr current = IntPtr.Add(buffer, i * elementSize);
                    AdapterInfo info = Marshal.PtrToStructure<AdapterInfo>(current);
                    if (!IsAmdAdapter(info) || (info.Present == 0 && info.Exist == 0))
                        continue;

                    string name = string.IsNullOrWhiteSpace(info.AdapterName)
                        ? "AMD Radeon GPU " + info.AdapterIndex
                        : info.AdapterName.Trim();

                    string physicalKey = info.BusNumber >= 0
                        ? $"{info.BusNumber}:{info.DeviceNumber}:{info.FunctionNumber}"
                        : name + ":" + info.OsDisplayIndex;

                    if (!physicalKeys.Add(physicalKey))
                        continue;

                    var adapter = new Adapter
                    {
                        AdapterIndex = info.AdapterIndex,
                        Name = name,
                        PnpString = info.PnpString ?? "",
                        BusNumber = info.BusNumber,
                        DeviceNumber = info.DeviceNumber,
                        FunctionNumber = info.FunctionNumber
                    };

                    ProbeReadOnlyCapabilities(adapter);
                    _adapters.Add(adapter);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static bool IsAmdAdapter(AdapterInfo info)
        {
            if (info.VendorId == AmdVendorId)
                return true;

            string text = (info.PnpString ?? "") + " " + (info.AdapterName ?? "") + " " + (info.Udid ?? "");
            return text.IndexOf("VEN_1002", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ProbeReadOnlyCapabilities(Adapter adapter)
        {
            if (_overdriveCaps != null)
            {
                int supported = 0;
                int enabled = 0;
                int version = 0;
                int status = _overdriveCaps(_context, adapter.AdapterIndex, ref supported, ref enabled, ref version);
                if (Succeeded(status))
                {
                    adapter.OverdriveSupported = supported != 0;
                    adapter.OverdriveEnabled = enabled != 0;
                    adapter.OverdriveVersion = version;
                }
            }

            adapter.CanReadTemperature = TryGetTemperature(adapter, out _, out _);
            adapter.CanReadActivity = TryGetActivity(adapter, out _, out _);

            if (_fanInfoGet != null)
            {
                var info = new AdlFanSpeedInfo { Size = Marshal.SizeOf<AdlFanSpeedInfo>() };
                int status = _fanInfoGet(_context, adapter.AdapterIndex, 0, ref info);
                if (Succeeded(status))
                {
                    adapter.CanReadFanPercent = (info.Flags & FanSupportsPercentRead) != 0;
                    adapter.CanWriteFanPercent = (info.Flags & FanSupportsPercentWrite) != 0 &&
                                                 _fanSet != null && adapter.OverdriveEnabled;
                    adapter.CanReadFanRpm = (info.Flags & FanSupportsRpmRead) != 0;
                    adapter.CanRestoreFanDefault = adapter.CanWriteFanPercent && _fanDefault != null;
                }
            }

            // Some driver branches report incomplete flags but still permit readback.
            // Read-only probes are safe and improve detection without changing device state.
            if (!adapter.CanReadFanPercent)
                adapter.CanReadFanPercent = TryGetFanPercent(adapter, out _, out _);
            if (!adapter.CanReadFanRpm)
                adapter.CanReadFanRpm = TryGetFanRpm(adapter, out _, out _);
        }

        public bool TryGetTemperature(Adapter adapter, out float temperatureC, out string message)
        {
            lock (_sync)
            {
                temperatureC = 0;
                if (_temperatureGet == null || adapter == null || _context == IntPtr.Zero)
                {
                    message = "ADL temperature API unavailable.";
                    return false;
                }

                var value = new AdlTemperature { Size = Marshal.SizeOf<AdlTemperature>() };
                int status = _temperatureGet(_context, adapter.AdapterIndex, 0, ref value);
                message = Describe(status);
                if (!Succeeded(status))
                    return false;

                temperatureC = value.Temperature / 1000f;
                return temperatureC > -50f && temperatureC < 200f;
            }
        }

        public bool TryGetActivity(Adapter adapter, out ActivitySnapshot snapshot, out string message)
        {
            lock (_sync)
            {
                snapshot = default;
                if (_currentActivity == null || adapter == null || _context == IntPtr.Zero)
                {
                    message = "ADL activity API unavailable.";
                    return false;
                }

                var activity = new AdlPmActivity { Size = Marshal.SizeOf<AdlPmActivity>() };
                int status = _currentActivity(_context, adapter.AdapterIndex, ref activity);
                message = Describe(status);
                if (!Succeeded(status))
                    return false;

                // ADL OD5 clock values are reported in 10 kHz units.
                snapshot = new ActivitySnapshot(
                    activity.EngineClock / 100f,
                    activity.MemoryClock / 100f,
                    Math.Clamp(activity.ActivityPercent, 0, 100));
                return true;
            }
        }

        public bool TryGetFanPercent(Adapter adapter, out float percent, out string message)
        {
            lock (_sync)
            {
                percent = 0;
                if (_fanGet == null || adapter == null || _context == IntPtr.Zero)
                {
                    message = "ADL fan read API unavailable.";
                    return false;
                }

                var value = new AdlFanSpeedValue
                {
                    Size = Marshal.SizeOf<AdlFanSpeedValue>(),
                    SpeedType = FanSpeedTypePercent
                };
                int status = _fanGet(_context, adapter.AdapterIndex, 0, ref value);
                message = Describe(status);
                if (!Succeeded(status))
                    return false;

                percent = Math.Clamp(value.FanSpeed, 0, 100);
                return true;
            }
        }

        public bool TryGetFanRpm(Adapter adapter, out float rpm, out string message)
        {
            lock (_sync)
            {
                rpm = 0;
                if (_fanGet == null || adapter == null || _context == IntPtr.Zero)
                {
                    message = "ADL fan read API unavailable.";
                    return false;
                }

                var value = new AdlFanSpeedValue
                {
                    Size = Marshal.SizeOf<AdlFanSpeedValue>(),
                    SpeedType = FanSpeedTypeRpm
                };
                int status = _fanGet(_context, adapter.AdapterIndex, 0, ref value);
                message = Describe(status);
                if (!Succeeded(status))
                    return false;

                rpm = Math.Max(0, value.FanSpeed);
                return true;
            }
        }

        public bool SetFanPercent(Adapter adapter, int percent, out string message)
        {
            lock (_sync)
            {
                if (adapter == null || !adapter.CanWriteFanPercent || _fanSet == null || _context == IntPtr.Zero)
                {
                    message = "AMD ADL fan PWM write is not supported by this adapter/driver.";
                    return false;
                }

                var value = new AdlFanSpeedValue
                {
                    Size = Marshal.SizeOf<AdlFanSpeedValue>(),
                    SpeedType = FanSpeedTypePercent,
                    FanSpeed = Math.Clamp(percent, 0, 100),
                    Flags = FanFlagUserDefined
                };
                int status = _fanSet(_context, adapter.AdapterIndex, 0, ref value);
                message = Describe(status);
                return Succeeded(status);
            }
        }

        public bool RestoreFanDefault(Adapter adapter, out string message)
        {
            lock (_sync)
            {
                if (adapter == null || !adapter.CanRestoreFanDefault || _fanDefault == null || _context == IntPtr.Zero)
                {
                    message = "AMD ADL fan default restore is not supported by this adapter/driver.";
                    return false;
                }

                int status = _fanDefault(_context, adapter.AdapterIndex, 0);
                message = Describe(status);
                return Succeeded(status);
            }
        }

        public string StatusText()
        {
            if (!IsAvailable)
                return "AMD ADL: unavailable -> " + (string.IsNullOrWhiteSpace(LastError) ? "not initialized" : LastError);

            var lines = new List<string> { $"AMD ADL: OK ({_adapters.Count} adapters)" };
            for (int i = 0; i < _adapters.Count; i++)
            {
                Adapter a = _adapters[i];
                lines.Add($"[{i}] ADL index={a.AdapterIndex} {a.Name} | {a.PciLocation} | OD={a.OverdriveVersion} enabled={a.OverdriveEnabled} | temp={a.CanReadTemperature} clocks={a.CanReadActivity} fanPWMread={a.CanReadFanPercent} fanPWMwrite={a.CanWriteFanPercent} fanRPM={a.CanReadFanRpm}");
            }
            return string.Join(Environment.NewLine, lines);
        }

        public static bool Succeeded(int status) => status >= 0;

        public static string Describe(int status)
        {
            return status switch
            {
                4 => "ADL_OK_WAIT",
                3 => "ADL_OK_RESTART",
                2 => "ADL_OK_MODE_CHANGE",
                1 => "ADL_OK_WARNING",
                0 => "ADL_OK",
                -1 => "ADL_ERR",
                -2 => "ADL_ERR_NOT_INIT",
                -3 => "ADL_ERR_INVALID_PARAM",
                -4 => "ADL_ERR_INVALID_PARAM_SIZE",
                -5 => "ADL_ERR_INVALID_ADL_IDX",
                -6 => "ADL_ERR_INVALID_CONTROLLER_IDX",
                -8 => "ADL_ERR_NOT_SUPPORTED",
                -9 => "ADL_ERR_NULL_POINTER",
                -10 => "ADL_ERR_DISABLED_ADAPTER",
                -11 => "ADL_ERR_INVALID_CALLBACK",
                -12 => "ADL_ERR_RESOURCE_CONFLICT",
                -20 => "ADL_ERR_SET_INCOMPLETE",
                _ => "ADL status " + status
            };
        }

        private bool TryGetExport<T>(string name, out T function) where T : Delegate
        {
            function = null;
            if (_library == IntPtr.Zero || !NativeLibrary.TryGetExport(_library, name, out IntPtr ptr) || ptr == IntPtr.Zero)
                return false;

            function = Marshal.GetDelegateForFunctionPointer<T>(ptr);
            return function != null;
        }

        private void DisposeNative()
        {
            if (_context != IntPtr.Zero && _mainDestroy != null)
            {
                try { _mainDestroy(_context); } catch { }
            }
            _context = IntPtr.Zero;
            _adapters.Clear();
            IsAvailable = false;

            if (_library != IntPtr.Zero)
            {
                try { NativeLibrary.Free(_library); } catch { }
            }
            _library = IntPtr.Zero;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                DisposeNative();
            }
        }
    }
}
