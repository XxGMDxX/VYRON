using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GPUControlLab
{
    /// <summary>
    /// Focused C# binding for the AMD ADLX runtime installed with Radeon Software.
    /// This phase is intentionally read-mostly: GPU enumeration, identity, performance
    /// monitoring and tuning-support discovery. Manual ADLX fan writes are NOT exposed
    /// yet because ADLX fan tuning is curve/state based and must preserve the original
    /// curve before Fan Center can offer a safe Auto/restore path.
    /// </summary>
    internal sealed class AmdAdlxNative : IDisposable
    {
        private const int ADLX_OK = 0;

        // SDK headers used for this binding: ADLX 1.5.0.124.
        // ADLX_MAKE_FULL_VER(1, 5, 0, 124)
        private const ulong SdkFullVersion = (1UL << 48) | (5UL << 32) | 124UL;
        private const ulong BaseCompatibleVersion = (1UL << 48); // ADLX 1.0 base interfaces used by this phase.

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int QueryVersionDelegate(out IntPtr version);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int QueryFullVersionDelegate(out ulong version);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int InitializeDelegate(ulong version, out IntPtr system);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void AdlMemoryFreeDelegate(ref IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int InitializeWithCallerAdlDelegate(ulong version, out IntPtr system, out IntPtr mapping, IntPtr adlContext, AdlMemoryFreeDelegate memoryFree);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int TerminateDelegate();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ReleaseDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ResultOutPtrDelegate(IntPtr self, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint SizeDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AtGpuDelegate(IntPtr self, uint index, out IntPtr gpu);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int StringDelegate(IntPtr self, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int UIntDelegate(IntPtr self, out uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int IntDelegate(IntPtr self, out int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BiosDelegate(IntPtr self, out IntPtr partNumber, out IntPtr version, out IntPtr date);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ServiceGpuOutPtrDelegate(IntPtr self, IntPtr gpu, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ServiceGpuBoolDelegate(IntPtr self, IntPtr gpu, out byte supported);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BoolDelegate(IntPtr self, out byte supported);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DoubleDelegate(IntPtr self, out double value);

        internal sealed class Adapter
        {
            internal IntPtr Handle;

            public int Ordinal { get; internal set; }
            public int UniqueId { get; internal set; }
            public string Name { get; internal set; } = "AMD Radeon GPU";
            public string VendorId { get; internal set; } = "";
            public string DeviceId { get; internal set; } = "";
            public string RevisionId { get; internal set; } = "";
            public string SubSystemId { get; internal set; } = "";
            public string SubSystemVendorId { get; internal set; } = "";
            public string PnpString { get; internal set; } = "";
            public string DriverPath { get; internal set; } = "";
            public uint TotalVramMb { get; internal set; }
            public string VramType { get; internal set; } = "";
            public string BiosPartNumber { get; internal set; } = "";
            public string BiosVersion { get; internal set; } = "";
            public string BiosDate { get; internal set; } = "";

            public bool CanReadUsage { get; internal set; }
            public bool CanReadCoreClock { get; internal set; }
            public bool CanReadMemoryClock { get; internal set; }
            public bool CanReadTemperature { get; internal set; }
            public bool CanReadHotspotTemperature { get; internal set; }
            public bool CanReadPower { get; internal set; }
            public bool CanReadTotalBoardPower { get; internal set; }
            public bool CanReadFanRpm { get; internal set; }
            public bool CanReadVram { get; internal set; }
            public bool CanReadVoltage { get; internal set; }
            public bool CanReadIntakeTemperature { get; internal set; }

            public bool SupportsManualFanTuning { get; internal set; }
            public bool SupportsManualGfxTuning { get; internal set; }
            public bool SupportsManualVramTuning { get; internal set; }
            public bool SupportsManualPowerTuning { get; internal set; }
        }

        internal sealed class MetricsSnapshot
        {
            public double? UsagePercent { get; internal set; }
            public int? CoreClockMhz { get; internal set; }
            public int? MemoryClockMhz { get; internal set; }
            public double? TemperatureC { get; internal set; }
            public double? HotspotTemperatureC { get; internal set; }
            public double? PowerW { get; internal set; }
            public double? TotalBoardPowerW { get; internal set; }
            public int? FanRpm { get; internal set; }
            public int? VramMb { get; internal set; }
            public int? VoltageMv { get; internal set; }
            public double? IntakeTemperatureC { get; internal set; }
        }

        private readonly List<Adapter> _adapters = new List<Adapter>();
        private IntPtr _library;
        private IntPtr _system;
        private IntPtr _performanceService;
        private IntPtr _tuningService;
        private TerminateDelegate _terminate;
        private AdlMemoryFreeDelegate _adlMemoryFree;
        private bool _terminated;
        private bool _initializedWithCallerAdl;
        private string _initializationPath = "";
        private ulong _requestedVersion;

        public IReadOnlyList<Adapter> Adapters => _adapters;
        public bool IsRuntimeAvailable { get; private set; }
        public bool IsInitialized { get; private set; }
        public string Version { get; private set; } = "--";
        public ulong RuntimeFullVersion { get; private set; }
        public string LastError { get; private set; } = "";
        public int LastResult { get; private set; }

        public bool Initialize(AmdAdlNative adl, out string message)
        {
            if (IsInitialized)
            {
                message = $"OK ({Version}, {_adapters.Count} GPU(s))";
                return true;
            }

            Dispose();
            _terminated = false;
            Version = "--";
            RuntimeFullVersion = 0;
            LastError = "";
            LastResult = 0;

            try
            {
                string dllName = Environment.Is64BitProcess ? "amdadlx64.dll" : "amdadlx32.dll";
                string systemPath = Path.Combine(Environment.SystemDirectory, dllName);

                if (!NativeLibrary.TryLoad(systemPath, out _library) &&
                    !NativeLibrary.TryLoad(dllName, out _library))
                {
                    LastError = dllName + " not found.";
                    message = LastError;
                    return false;
                }

                IsRuntimeAvailable = true;
                QueryRuntimeVersion();

                if (!TryGetExport("ADLXInitialize", out InitializeDelegate initialize) ||
                    !TryGetExport("ADLXTerminate", out _terminate))
                {
                    LastError = "ADLXInitialize/ADLXTerminate export not found.";
                    message = LastError;
                    Dispose();
                    return false;
                }

                _initializedWithCallerAdl = false;
                _initializationPath = "";
                LastResult = int.MinValue;
                bool sawBadVersion = false;

                // If the installed runtime is older than the SDK used to author this binding,
                // request the runtime's own version. The base interfaces used here are ADLX 1.0
                // interfaces and AMD documents reduced-functionality compatibility with older drivers.
                _requestedVersion = RuntimeFullVersion != 0 && RuntimeFullVersion < SdkFullVersion
                    ? RuntimeFullVersion
                    : SdkFullVersion;

                // VYRON also uses ADL as the legacy fan fallback. When an ADL2
                // context exists, prefer AMD's official coexistence entry point so ADLX
                // and ADL share the caller-owned ADL instance.
                if (adl != null && adl.IsAvailable && adl.Context != IntPtr.Zero &&
                    TryGetExport("ADLXInitializeWithCallerAdl", out InitializeWithCallerAdlDelegate initializeWithAdl))
                {
                    _adlMemoryFree = FreeAdlBuffer;
                    LastResult = initializeWithAdl(_requestedVersion, out _system, out IntPtr mapping, adl.Context, _adlMemoryFree);
                    sawBadVersion |= LastResult == 5;
                    if (Succeeded(LastResult) && _system != IntPtr.Zero)
                    {
                        _initializedWithCallerAdl = true;
                        _initializationPath = "ADLXInitializeWithCallerAdl (shared ADL2 context)";
                    }
                }

                // Fallback for systems where ADL is absent or the caller-ADL entry point
                // is unavailable. Do not use this fallback after a partial successful init.
                if (_system == IntPtr.Zero)
                {
                    LastResult = initialize(_requestedVersion, out _system);
                    sawBadVersion |= LastResult == 5;
                    if (Succeeded(LastResult) && _system != IntPtr.Zero)
                        _initializationPath = "ADLXInitialize";
                }

                // Some older Radeon drivers are intentionally rejected by the default entry point.
                // AMD exposes this alternate initializer for that compatibility case. This phase is
                // read-only on ADLX, so reduced functionality is acceptable and is discovered per GPU.
                if (_system == IntPtr.Zero &&
                    TryGetExport("ADLXInitializeWithIncompatibleDriver", out InitializeDelegate initializeLegacy))
                {
                    LastResult = initializeLegacy(_requestedVersion, out _system);
                    sawBadVersion |= LastResult == 5;
                    if (Succeeded(LastResult) && _system != IntPtr.Zero)
                        _initializationPath = "ADLXInitializeWithIncompatibleDriver";
                }

                // Last compatibility attempt: ask only for the ADLX 1.0 base ABI when an older
                // runtime cannot satisfy the requested full version.
                if (_system == IntPtr.Zero && sawBadVersion && _requestedVersion != BaseCompatibleVersion)
                {
                    _requestedVersion = BaseCompatibleVersion;
                    LastResult = initialize(_requestedVersion, out _system);
                    if (Succeeded(LastResult) && _system != IntPtr.Zero)
                        _initializationPath = "ADLXInitialize (1.0 compatibility request)";
                }

                if (!Succeeded(LastResult) || _system == IntPtr.Zero)
                {
                    LastError = "ADLX initialization failed: " + DescribeResult(LastResult) +
                                $". Runtime={Version}, requested=0x{_requestedVersion:X16}, SDK binding=1.5.0.124.";
                    message = LastError;
                    Dispose();
                    return false;
                }

                IsInitialized = true;
                LastError = "";

                OpenServices();
                EnumerateAdapters();
                message = $"OK ({Version}, {_adapters.Count} GPU(s))";
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.GetType().Name + ": " + ex.Message;
                message = LastError;
                Dispose();
                return false;
            }
        }

        private void QueryRuntimeVersion()
        {
            if (TryGetExport("ADLXQueryVersion", out QueryVersionDelegate queryVersion))
            {
                try
                {
                    int r = queryVersion(out IntPtr p);
                    if (r == ADLX_OK && p != IntPtr.Zero)
                        Version = PtrToAnsi(p, "--");
                }
                catch { }
            }

            if (TryGetExport("ADLXQueryFullVersion", out QueryFullVersionDelegate queryFull))
            {
                try
                {
                    if (queryFull(out ulong full) == ADLX_OK)
                        RuntimeFullVersion = full;
                }
                catch { }
            }
        }

        private void OpenServices()
        {
            // IADLXSystem is a singleton and its C ABI starts directly with system methods.
            // slot 8 = GetGPUTuningServices, slot 9 = GetPerformanceMonitoringServices.
            try
            {
                ResultOutPtrDelegate getTuning = Method<ResultOutPtrDelegate>(_system, 8);
                if (getTuning(_system, out IntPtr tuning) == ADLX_OK)
                    _tuningService = tuning;
            }
            catch { _tuningService = IntPtr.Zero; }

            try
            {
                ResultOutPtrDelegate getPerformance = Method<ResultOutPtrDelegate>(_system, 9);
                if (getPerformance(_system, out IntPtr perf) == ADLX_OK)
                    _performanceService = perf;
            }
            catch { _performanceService = IntPtr.Zero; }
        }

        private void EnumerateAdapters()
        {
            _adapters.Clear();
            IntPtr list = IntPtr.Zero;

            try
            {
                // IADLXSystem slot 1 = GetGPUs.
                ResultOutPtrDelegate getGpus = Method<ResultOutPtrDelegate>(_system, 1);
                int r = getGpus(_system, out list);
                if (r != ADLX_OK || list == IntPtr.Zero)
                {
                    LastError = "ADLX GetGPUs failed: " + DescribeResult(r);
                    return;
                }

                uint count = Method<SizeDelegate>(list, 3)(list);
                AtGpuDelegate at = Method<AtGpuDelegate>(list, 11);

                for (uint i = 0; i < count; i++)
                {
                    if (at(list, i, out IntPtr gpu) != ADLX_OK || gpu == IntPtr.Zero)
                        continue;

                    try
                    {
                        Adapter adapter = ReadAdapter(gpu, (int)i);
                        _adapters.Add(adapter);
                        // Keep the reference returned by At_GPUList until Dispose().
                        gpu = IntPtr.Zero;
                    }
                    finally
                    {
                        if (gpu != IntPtr.Zero)
                            Release(gpu);
                    }
                }
            }
            finally
            {
                if (list != IntPtr.Zero)
                    Release(list);
            }
        }

        private Adapter ReadAdapter(IntPtr gpu, int ordinal)
        {
            var a = new Adapter
            {
                Handle = gpu,
                Ordinal = ordinal,
                VendorId = ReadString(gpu, 3),
                Name = ReadString(gpu, 7, "AMD Radeon GPU"),
                DriverPath = ReadString(gpu, 8),
                PnpString = ReadString(gpu, 9),
                VramType = ReadString(gpu, 12),
                DeviceId = ReadString(gpu, 14),
                RevisionId = ReadString(gpu, 15),
                SubSystemId = ReadString(gpu, 16),
                SubSystemVendorId = ReadString(gpu, 17)
            };

            try
            {
                if (Method<UIntDelegate>(gpu, 11)(gpu, out uint vram) == ADLX_OK)
                    a.TotalVramMb = vram;
            }
            catch { }

            try
            {
                BiosDelegate bios = Method<BiosDelegate>(gpu, 13);
                if (bios(gpu, out IntPtr part, out IntPtr ver, out IntPtr date) == ADLX_OK)
                {
                    a.BiosPartNumber = PtrToAnsi(part, "");
                    a.BiosVersion = PtrToAnsi(ver, "");
                    a.BiosDate = PtrToAnsi(date, "");
                }
            }
            catch { }

            try
            {
                if (Method<IntDelegate>(gpu, 18)(gpu, out int unique) == ADLX_OK)
                    a.UniqueId = unique;
            }
            catch { }

            DiscoverMetricSupport(a);
            DiscoverTuningSupport(a);
            return a;
        }

        private void DiscoverMetricSupport(Adapter adapter)
        {
            if (_performanceService == IntPtr.Zero || adapter.Handle == IntPtr.Zero)
                return;

            IntPtr support = IntPtr.Zero;
            try
            {
                // IADLXPerformanceMonitoringServices slot 21 = GetSupportedGPUMetrics.
                ServiceGpuOutPtrDelegate getSupport = Method<ServiceGpuOutPtrDelegate>(_performanceService, 21);
                if (getSupport(_performanceService, adapter.Handle, out support) != ADLX_OK || support == IntPtr.Zero)
                    return;

                adapter.CanReadUsage = ReadSupported(support, 3);
                adapter.CanReadCoreClock = ReadSupported(support, 4);
                adapter.CanReadMemoryClock = ReadSupported(support, 5);
                adapter.CanReadTemperature = ReadSupported(support, 6);
                adapter.CanReadHotspotTemperature = ReadSupported(support, 7);
                adapter.CanReadPower = ReadSupported(support, 8);
                adapter.CanReadTotalBoardPower = ReadSupported(support, 9);
                adapter.CanReadFanRpm = ReadSupported(support, 10);
                adapter.CanReadVram = ReadSupported(support, 11);
                adapter.CanReadVoltage = ReadSupported(support, 12);
                adapter.CanReadIntakeTemperature = ReadSupported(support, 24);
            }
            catch { }
            finally
            {
                if (support != IntPtr.Zero)
                    Release(support);
            }
        }

        private void DiscoverTuningSupport(Adapter adapter)
        {
            if (_tuningService == IntPtr.Zero || adapter.Handle == IntPtr.Zero)
                return;

            adapter.SupportsManualGfxTuning = ReadGpuSupported(_tuningService, adapter.Handle, 8);
            adapter.SupportsManualVramTuning = ReadGpuSupported(_tuningService, adapter.Handle, 9);
            adapter.SupportsManualFanTuning = ReadGpuSupported(_tuningService, adapter.Handle, 10);
            adapter.SupportsManualPowerTuning = ReadGpuSupported(_tuningService, adapter.Handle, 11);
        }

        public bool TryGetMetrics(Adapter adapter, out MetricsSnapshot snapshot, out string error)
        {
            snapshot = null;
            error = "";

            if (!IsInitialized || _performanceService == IntPtr.Zero)
            {
                error = "ADLX performance monitoring is unavailable.";
                return false;
            }
            if (adapter == null || adapter.Handle == IntPtr.Zero)
            {
                error = "Invalid ADLX adapter.";
                return false;
            }

            IntPtr metrics = IntPtr.Zero;
            try
            {
                // IADLXPerformanceMonitoringServices slot 18 = GetCurrentGPUMetrics.
                ServiceGpuOutPtrDelegate getMetrics = Method<ServiceGpuOutPtrDelegate>(_performanceService, 18);
                int r = getMetrics(_performanceService, adapter.Handle, out metrics);
                if (r != ADLX_OK || metrics == IntPtr.Zero)
                {
                    error = "GetCurrentGPUMetrics: " + DescribeResult(r);
                    return false;
                }

                var s = new MetricsSnapshot();
                if (adapter.CanReadUsage && TryReadDouble(metrics, 4, out double usage)) s.UsagePercent = usage;
                if (adapter.CanReadCoreClock && TryReadInt(metrics, 5, out int core)) s.CoreClockMhz = core;
                if (adapter.CanReadMemoryClock && TryReadInt(metrics, 6, out int mem)) s.MemoryClockMhz = mem;
                if (adapter.CanReadTemperature && TryReadDouble(metrics, 7, out double temp)) s.TemperatureC = temp;
                if (adapter.CanReadHotspotTemperature && TryReadDouble(metrics, 8, out double hotspot)) s.HotspotTemperatureC = hotspot;
                if (adapter.CanReadPower && TryReadDouble(metrics, 9, out double power)) s.PowerW = power;
                if (adapter.CanReadTotalBoardPower && TryReadDouble(metrics, 10, out double boardPower)) s.TotalBoardPowerW = boardPower;
                if (adapter.CanReadFanRpm && TryReadInt(metrics, 11, out int rpm)) s.FanRpm = rpm;
                if (adapter.CanReadVram && TryReadInt(metrics, 12, out int vram)) s.VramMb = vram;
                if (adapter.CanReadVoltage && TryReadInt(metrics, 13, out int voltage)) s.VoltageMv = voltage;
                if (adapter.CanReadIntakeTemperature && TryReadDouble(metrics, 14, out double intake)) s.IntakeTemperatureC = intake;

                snapshot = s;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            finally
            {
                if (metrics != IntPtr.Zero)
                    Release(metrics);
            }
        }

        public string StatusText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("AMD ADLX");
            sb.AppendLine("========");
            sb.AppendLine("Runtime: " + (IsRuntimeAvailable ? "detected" : "unavailable"));
            sb.AppendLine("Version: " + Version);
            if (RuntimeFullVersion != 0)
                sb.AppendLine("Full version: 0x" + RuntimeFullVersion.ToString("X16"));
            sb.AppendLine("Initialized: " + IsInitialized);
            if (IsInitialized)
                sb.AppendLine("Initialization path: " + (string.IsNullOrWhiteSpace(_initializationPath) ? (_initializedWithCallerAdl ? "ADLXInitializeWithCallerAdl" : "ADLXInitialize") : _initializationPath));
            if (_requestedVersion != 0)
                sb.AppendLine("Requested ABI: 0x" + _requestedVersion.ToString("X16"));
            sb.AppendLine("GPUs: " + _adapters.Count);
            if (!string.IsNullOrWhiteSpace(LastError))
                sb.AppendLine("Last error: " + LastError);

            for (int i = 0; i < _adapters.Count; i++)
            {
                Adapter a = _adapters[i];
                sb.AppendLine();
                sb.AppendLine($"[{i}] {a.Name}");
                sb.AppendLine($"    Device={a.DeviceId} Revision={a.RevisionId} Subsystem={a.SubSystemVendorId}:{a.SubSystemId}");
                if (a.TotalVramMb > 0)
                    sb.AppendLine($"    VRAM={a.TotalVramMb} MB {a.VramType}".TrimEnd());
                if (!string.IsNullOrWhiteSpace(a.BiosVersion))
                    sb.AppendLine("    BIOS=" + a.BiosVersion);
                sb.AppendLine("    Metrics: " + MetricSupportSummary(a));
                sb.AppendLine($"    Tuning discovery: GFX={a.SupportsManualGfxTuning} VRAM={a.SupportsManualVramTuning} Fan={a.SupportsManualFanTuning} Power={a.SupportsManualPowerTuning}");

                if (TryGetMetrics(a, out MetricsSnapshot m, out string err))
                {
                    sb.Append("    Live:");
                    if (m.TemperatureC.HasValue) sb.Append($" Temp={m.TemperatureC.Value:0.0}C");
                    if (m.HotspotTemperatureC.HasValue) sb.Append($" Hotspot={m.HotspotTemperatureC.Value:0.0}C");
                    if (m.CoreClockMhz.HasValue) sb.Append($" Core={m.CoreClockMhz.Value}MHz");
                    if (m.MemoryClockMhz.HasValue) sb.Append($" Mem={m.MemoryClockMhz.Value}MHz");
                    if (m.UsagePercent.HasValue) sb.Append($" Load={m.UsagePercent.Value:0.#}%");
                    if (m.PowerW.HasValue) sb.Append($" Power={m.PowerW.Value:0.0}W");
                    if (m.TotalBoardPowerW.HasValue) sb.Append($" TBP={m.TotalBoardPowerW.Value:0.0}W");
                    if (m.FanRpm.HasValue) sb.Append($" Fan={m.FanRpm.Value}RPM");
                    sb.AppendLine();
                }
                else if (!string.IsNullOrWhiteSpace(err))
                {
                    sb.AppendLine("    Live metrics: " + err);
                }
            }

            sb.AppendLine();
            sb.AppendLine("ADLX manual fan tuning is detected but write control is intentionally not exposed in v3.7.0; ADL remains the safe fan-write fallback when it offers restore-to-default.");
            return sb.ToString().TrimEnd();
        }

        private static string MetricSupportSummary(Adapter a)
        {
            var names = new List<string>();
            if (a.CanReadTemperature) names.Add("Temp");
            if (a.CanReadHotspotTemperature) names.Add("Hotspot");
            if (a.CanReadCoreClock) names.Add("CoreClock");
            if (a.CanReadMemoryClock) names.Add("MemClock");
            if (a.CanReadUsage) names.Add("Usage");
            if (a.CanReadPower) names.Add("Power");
            if (a.CanReadTotalBoardPower) names.Add("TBP");
            if (a.CanReadFanRpm) names.Add("FanRPM");
            if (a.CanReadVram) names.Add("VRAM");
            if (a.CanReadVoltage) names.Add("Voltage");
            if (a.CanReadIntakeTemperature) names.Add("IntakeTemp");
            return names.Count > 0 ? string.Join(", ", names) : "none reported";
        }

        private static bool ReadSupported(IntPtr support, int slot)
        {
            try
            {
                BoolDelegate d = Method<BoolDelegate>(support, slot);
                return d(support, out byte value) == ADLX_OK && value != 0;
            }
            catch { return false; }
        }

        private static bool ReadGpuSupported(IntPtr service, IntPtr gpu, int slot)
        {
            try
            {
                ServiceGpuBoolDelegate d = Method<ServiceGpuBoolDelegate>(service, slot);
                return d(service, gpu, out byte value) == ADLX_OK && value != 0;
            }
            catch { return false; }
        }

        private static bool TryReadDouble(IntPtr iface, int slot, out double value)
        {
            value = 0;
            try { return Method<DoubleDelegate>(iface, slot)(iface, out value) == ADLX_OK; }
            catch { return false; }
        }

        private static bool TryReadInt(IntPtr iface, int slot, out int value)
        {
            value = 0;
            try { return Method<IntDelegate>(iface, slot)(iface, out value) == ADLX_OK; }
            catch { return false; }
        }

        private static string ReadString(IntPtr iface, int slot, string fallback = "")
        {
            try
            {
                StringDelegate d = Method<StringDelegate>(iface, slot);
                if (d(iface, out IntPtr value) == ADLX_OK && value != IntPtr.Zero)
                    return PtrToAnsi(value, fallback);
            }
            catch { }
            return fallback;
        }

        private static string PtrToAnsi(IntPtr ptr, string fallback)
        {
            if (ptr == IntPtr.Zero) return fallback;
            return Marshal.PtrToStringAnsi(ptr) ?? fallback;
        }

        private bool TryGetExport<T>(string name, out T del) where T : Delegate
        {
            del = null;
            if (_library == IntPtr.Zero || !NativeLibrary.TryGetExport(_library, name, out IntPtr proc) || proc == IntPtr.Zero)
                return false;

            del = Marshal.GetDelegateForFunctionPointer<T>(proc);
            return true;
        }

        private static T Method<T>(IntPtr iface, int slot) where T : Delegate
        {
            if (iface == IntPtr.Zero)
                throw new InvalidOperationException("Null ADLX interface.");

            IntPtr vtable = Marshal.ReadIntPtr(iface);
            if (vtable == IntPtr.Zero)
                throw new InvalidOperationException("Null ADLX vtable.");

            IntPtr proc = Marshal.ReadIntPtr(vtable, checked(slot * IntPtr.Size));
            if (proc == IntPtr.Zero)
                throw new MissingMethodException("ADLX vtable slot " + slot + " is null.");

            return Marshal.GetDelegateForFunctionPointer<T>(proc);
        }

        private static void Release(IntPtr iface)
        {
            if (iface == IntPtr.Zero) return;
            try { Method<ReleaseDelegate>(iface, 1)(iface); } catch { }
        }


        private static void FreeAdlBuffer(ref IntPtr buffer)
        {
            if (buffer == IntPtr.Zero) return;
            try { Marshal.FreeHGlobal(buffer); } catch { }
            buffer = IntPtr.Zero;
        }

        private static bool Succeeded(int result)
        {
            return result == 0 || result == 1 || result == 2;
        }

        private static string DescribeResult(int result)
        {
            return result switch
            {
                0 => "ADLX_OK",
                1 => "ADLX_ALREADY_ENABLED",
                2 => "ADLX_ALREADY_INITIALIZED",
                3 => "ADLX_FAIL",
                4 => "ADLX_INVALID_ARGS",
                5 => "ADLX_BAD_VER",
                6 => "ADLX_UNKNOWN_INTERFACE",
                7 => "ADLX_TERMINATED",
                8 => "ADLX_ADL_INIT_ERROR",
                9 => "ADLX_NOT_FOUND",
                10 => "ADLX_INVALID_OBJECT",
                11 => "ADLX_ORPHAN_OBJECTS",
                12 => "ADLX_NOT_SUPPORTED",
                13 => "ADLX_PENDING_OPERATION",
                14 => "ADLX_GPU_INACTIVE",
                15 => "ADLX_GPU_IN_USE",
                16 => "ADLX_TIMEOUT_OPERATION",
                17 => "ADLX_NOT_ACTIVE",
                18 => "ADLX_RESET_NEEDED",
                _ => "ADLX_RESULT(" + result + ")"
            };
        }

        public void Dispose()
        {
            foreach (Adapter adapter in _adapters)
            {
                if (adapter.Handle != IntPtr.Zero)
                {
                    Release(adapter.Handle);
                    adapter.Handle = IntPtr.Zero;
                }
            }
            _adapters.Clear();

            if (_performanceService != IntPtr.Zero)
            {
                Release(_performanceService);
                _performanceService = IntPtr.Zero;
            }
            if (_tuningService != IntPtr.Zero)
            {
                Release(_tuningService);
                _tuningService = IntPtr.Zero;
            }

            if (IsInitialized && !_terminated && _terminate != null)
            {
                try { _terminate(); } catch { }
                _terminated = true;
            }

            _system = IntPtr.Zero;
            IsInitialized = false;
            _terminate = null;
            _adlMemoryFree = null;
            _initializedWithCallerAdl = false;
            _initializationPath = "";
            _requestedVersion = 0;

            if (_library != IntPtr.Zero)
            {
                try { NativeLibrary.Free(_library); } catch { }
                _library = IntPtr.Zero;
            }

            IsRuntimeAvailable = false;
        }
    }
}
