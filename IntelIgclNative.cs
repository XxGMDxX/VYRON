using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GPUControlLab
{
    /// <summary>
    /// Optional Intel Graphics Control Library binding. This phase performs only
    /// driver loading, adapter enumeration, telemetry and capability-gated fan control.
    /// </summary>
    internal sealed class IntelIgclNative : IDisposable
    {
        private const uint Success = 0;
        private const uint UseLevelZero = 1;
        private const uint ApiVersion = (1u << 16) | 1u;
        private const uint LegacyApiVersion = (1u << 16);
        private const int MaxDeviceName = 100;
        private const int ReservedSize = 108;
        private const int FanCount = 5;
        private const int PsuCount = 5;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint CtlInitDelegate(ref CtlInitArgs args, out IntPtr api);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint CtlCloseDelegate(IntPtr api);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint CtlEnumerateDevicesDelegate(IntPtr api, ref uint count, IntPtr[] devices);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint CtlGetDevicePropertiesDelegate(IntPtr device, ref CtlDeviceAdapterProperties properties);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint CtlPowerTelemetryGetDelegate(IntPtr device, ref CtlPowerTelemetry telemetry);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint CtlEnumFansDelegate(IntPtr device, ref uint count, IntPtr[] fans);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint CtlFanGetPropertiesDelegate(IntPtr fan, ref CtlFanProperties properties);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint CtlFanGetStateDelegate(IntPtr fan, uint units, out int speed);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint CtlFanSetDefaultModeDelegate(IntPtr fan);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint CtlFanSetFixedSpeedModeDelegate(IntPtr fan, ref CtlFanSpeed speed);

        [StructLayout(LayoutKind.Sequential)]
        private struct CtlApplicationId
        {
            public uint Data1; public ushort Data2; public ushort Data3;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] Data4;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CtlInitArgs
        {
            public uint Size; public byte Version; public uint AppVersion; public uint Flags;
            public uint SupportedVersion; public CtlApplicationId ApplicationUid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CtlFirmwareVersion
        {
            public ulong Major; public ulong Minor; public ulong Build;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CtlAdapterBdf
        {
            public byte Bus; public byte Device; public byte Function;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct CtlDeviceAdapterProperties
        {
            public uint Size; public byte Version; public IntPtr DeviceId; public uint DeviceIdSize;
            public uint DeviceType; public uint SupportedFunctions; public ulong DriverVersion;
            public CtlFirmwareVersion FirmwareVersion; public uint PciVendorId; public uint PciDeviceId;
            public uint RevisionId; public uint EusPerSubSlice; public uint SubSlicesPerSlice;
            public uint Slices;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxDeviceName)] public byte[] Name;
            public uint GraphicsAdapterProperties; public uint Frequency; public ushort PciSubsystemId;
            public ushort PciSubsystemVendorId; public CtlAdapterBdf Bdf; public uint XeCores;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = ReservedSize)] public byte[] Reserved;
        }

        [StructLayout(LayoutKind.Explicit)] private struct CtlDataValue
        {
            [FieldOffset(0)] public long I64; [FieldOffset(0)] public ulong U64;
            [FieldOffset(0)] public double Double; [FieldOffset(0)] public float Float;
            [FieldOffset(0)] public int I32; [FieldOffset(0)] public uint U32;
        }
        [StructLayout(LayoutKind.Sequential)] private struct CtlTelemetryItem
        {
            [MarshalAs(UnmanagedType.I1)] public bool Supported; public uint Units; public uint Type; public CtlDataValue Value;
        }
        [StructLayout(LayoutKind.Sequential)] private struct CtlFanSpeed { public uint Size; public byte Version; public int Speed; public uint Units; }
        [StructLayout(LayoutKind.Sequential)] private struct CtlPsuInfo
        {
            [MarshalAs(UnmanagedType.I1)] public bool Supported; public uint PsuType;
            public CtlTelemetryItem EnergyCounter; public CtlTelemetryItem Voltage;
        }
        [StructLayout(LayoutKind.Sequential)] private struct CtlFanProperties
        {
            public uint Size; public byte Version; [MarshalAs(UnmanagedType.I1)] public bool CanControl;
            public uint SupportedModes; public uint SupportedUnits; public int MaxRpm; public int MaxPoints;
        }
        [StructLayout(LayoutKind.Sequential)] private struct CtlPowerTelemetry
        {
            public uint Size; public byte Version; public CtlTelemetryItem TimeStamp, GpuEnergyCounter, GpuVoltage,
                GpuCurrentClockFrequency, GpuCurrentTemperature, GlobalActivityCounter, RenderComputeActivityCounter, MediaActivityCounter;
            [MarshalAs(UnmanagedType.I1)] public bool GpuPowerLimited, GpuTemperatureLimited, GpuCurrentLimited, GpuVoltageLimited, GpuUtilizationLimited;
            public CtlTelemetryItem VramEnergyCounter, VramVoltage, VramCurrentClockFrequency, VramCurrentEffectiveFrequency,
                VramReadBandwidthCounter, VramWriteBandwidthCounter, VramCurrentTemperature;
            [MarshalAs(UnmanagedType.I1)] public bool VramPowerLimited, VramTemperatureLimited, VramCurrentLimited, VramVoltageLimited, VramUtilizationLimited;
            public CtlTelemetryItem TotalCardEnergyCounter;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = PsuCount)] public CtlPsuInfo[] Psu;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = FanCount)] public CtlTelemetryItem[] FanSpeed;
        }

        public sealed class Adapter
        {
            public string Name { get; internal set; } = "Intel GPU";
            public uint VendorId { get; internal set; }
            public uint DeviceId { get; internal set; }
            public uint RevisionId { get; internal set; }
            public ushort SubsystemId { get; internal set; }
            public ushort SubsystemVendorId { get; internal set; }
            public ulong DriverVersion { get; internal set; }
            public bool IsIntegrated { get; internal set; }
            public byte Bus { get; internal set; }
            public byte Device { get; internal set; }
            public byte Function { get; internal set; }
            internal IntPtr Handle { get; set; }
            public IReadOnlyList<Fan> Fans { get; internal set; } = Array.Empty<Fan>();
        }

        public sealed class TelemetrySnapshot
        {
            public double? TemperatureC, VramTemperatureC, VoltageV, CoreClockMhz, MemoryClockMhz;
            public double? EnergyJoules, TotalCardEnergyJoules;
            public double? TimestampSeconds, GlobalActivitySeconds, RenderActivitySeconds, MediaActivitySeconds;
            public bool PowerLimited, TemperatureLimited, CurrentLimited, VoltageLimited, UtilizationLimited;
            public IReadOnlyList<double> FanRpm { get; internal set; } = Array.Empty<double>();
        }

        public sealed class Fan
        {
            internal IntPtr Handle { get; set; }
            public int Index { get; internal set; }
            public int MaxRpm { get; internal set; }
            public bool CanControl { get; internal set; }
            public bool SupportsPercent { get; internal set; }
            public bool SupportsDefault { get; internal set; }
        }

        private IntPtr _library;
        private IntPtr _api;
        private CtlCloseDelegate _close;
        private CtlEnumerateDevicesDelegate _enumerate;
        private CtlGetDevicePropertiesDelegate _getProperties;
        private CtlPowerTelemetryGetDelegate _getPowerTelemetry;
        private CtlEnumFansDelegate _enumFans;
        private CtlFanGetPropertiesDelegate _getFanProperties;
        private CtlFanGetStateDelegate _getFanState;
        private CtlFanSetDefaultModeDelegate _setFanDefault;
        private CtlFanSetFixedSpeedModeDelegate _setFanFixed;
        private readonly List<Adapter> _adapters = new List<Adapter>();

        public IReadOnlyList<Adapter> Adapters => _adapters;
        public bool IsRuntimeAvailable { get; private set; }
        public bool IsInitialized { get; private set; }
        public uint Version { get; private set; }
        public string LastError { get; private set; } = "";

        public bool Initialize(out string message)
        {
            if (IsInitialized) { message = $"OK ({_adapters.Count} Intel adapter(s))"; return true; }
            Dispose();
            if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            {
                message = "IGCL telemetry backend requires an x64 process.";
                LastError = message;
                return false;
            }

            try
            {
                string path = System.IO.Path.Combine(Environment.SystemDirectory, "ControlLib.dll");
                if (!NativeLibrary.TryLoad(path, out _library))
                {
                    LastError = "Intel ControlLib.dll not found in the Windows system directory.";
                    message = LastError;
                    return false;
                }
                IsRuntimeAvailable = true;
                var init = Resolve<CtlInitDelegate>("ctlInit");
                _close = Resolve<CtlCloseDelegate>("ctlClose");
                _enumerate = Resolve<CtlEnumerateDevicesDelegate>("ctlEnumerateDevices");
                _getProperties = Resolve<CtlGetDevicePropertiesDelegate>("ctlGetDeviceProperties");
                _getPowerTelemetry = TryResolve<CtlPowerTelemetryGetDelegate>("ctlPowerTelemetryGet");
                _enumFans = TryResolve<CtlEnumFansDelegate>("ctlEnumFans");
                _getFanProperties = TryResolve<CtlFanGetPropertiesDelegate>("ctlFanGetProperties");
                _getFanState = TryResolve<CtlFanGetStateDelegate>("ctlFanGetState");
                _setFanDefault = TryResolve<CtlFanSetDefaultModeDelegate>("ctlFanSetDefaultMode");
                _setFanFixed = TryResolve<CtlFanSetFixedSpeedModeDelegate>("ctlFanSetFixedSpeedMode");
                CtlInitArgs args = CreateInitArgs(ApiVersion, UseLevelZero);
                uint result = init(ref args, out _api);
                if (result == 0x40000009)
                {
                    // Older Intel drivers ship ControlLib.dll with the IGCL 1.0 ABI.
                    // Retry only the documented read-only initialization path; do not
                    // enable any tuning or firmware flag as a compatibility probe.
                    args = CreateInitArgs(LegacyApiVersion, UseLevelZero);
                    result = init(ref args, out _api);
                    if (result == 0x40000009)
                    {
                        args = CreateInitArgs(LegacyApiVersion, 0);
                        result = init(ref args, out _api);
                    }
                }
                if (result != Success || _api == IntPtr.Zero)
                {
                    LastError = $"ctlInit failed: 0x{result:X8}";
                    message = LastError;
                    Dispose();
                    return false;
                }
                Version = args.SupportedVersion;
                IsInitialized = true;
                Enumerate();
                message = $"OK (IGCL {Version >> 16}.{Version & 0xFFFF}, {_adapters.Count} Intel adapter(s))";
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

        private static CtlInitArgs CreateInitArgs(uint appVersion, uint flags) => new CtlInitArgs
        {
            Size = (uint)Marshal.SizeOf<CtlInitArgs>(), Version = 0,
            AppVersion = appVersion, Flags = flags,
            ApplicationUid = new CtlApplicationId { Data4 = new byte[8] }
        };

        private void Enumerate()
        {
            _adapters.Clear();
            uint count = 0;
            if (_enumerate(_api, ref count, null) != Success || count == 0) return;
            var handles = new IntPtr[count];
            if (_enumerate(_api, ref count, handles) != Success) return;
            foreach (IntPtr handle in handles)
            {
                if (handle == IntPtr.Zero) continue;
                var p = new CtlDeviceAdapterProperties
                {
                    Size = (uint)Marshal.SizeOf<CtlDeviceAdapterProperties>(), Version = 2,
                    Name = new byte[MaxDeviceName], Reserved = new byte[ReservedSize]
                };
                if (_getProperties(handle, ref p) != Success) continue;
                _adapters.Add(new Adapter
                {
                    Handle = handle, Name = ReadAnsi(p.Name, "Intel GPU"), VendorId = p.PciVendorId, DeviceId = p.PciDeviceId,
                    RevisionId = p.RevisionId, SubsystemId = p.PciSubsystemId, SubsystemVendorId = p.PciSubsystemVendorId,
                    DriverVersion = p.DriverVersion, IsIntegrated = (p.GraphicsAdapterProperties & 1) != 0,
                    Bus = p.Bdf.Bus, Device = p.Bdf.Device, Function = p.Bdf.Function
                });
                _adapters[_adapters.Count - 1].Fans = EnumerateFans(handle);
            }
        }

        private T Resolve<T>(string name) where T : Delegate
        {
            if (!NativeLibrary.TryGetExport(_library, name, out IntPtr p) || p == IntPtr.Zero)
                throw new MissingMethodException("ControlLib.dll export not found: " + name);
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }
        private T TryResolve<T>(string name) where T : Delegate
            => NativeLibrary.TryGetExport(_library, name, out IntPtr p) && p != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<T>(p) : null;

        private static string ReadAnsi(byte[] value, string fallback)
        {
            if (value == null) return fallback;
            int length = Array.IndexOf(value, (byte)0);
            if (length < 0) length = value.Length;
            string text = System.Text.Encoding.ASCII.GetString(value, 0, length).Trim();
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }

        private IReadOnlyList<Fan> EnumerateFans(IntPtr adapter)
        {
            if (_enumFans == null || _getFanProperties == null || _getFanState == null)
                return Array.Empty<Fan>();
            uint count = 0;
            if (_enumFans(adapter, ref count, null) != Success || count == 0)
                return Array.Empty<Fan>();
            var handles = new IntPtr[count];
            if (_enumFans(adapter, ref count, handles) != Success)
                return Array.Empty<Fan>();
            var result = new List<Fan>();
            int index = 0;
            foreach (IntPtr handle in handles)
            {
                int fanIndex = index++;
                if (handle == IntPtr.Zero) continue;
                var p = new CtlFanProperties { Size = (uint)Marshal.SizeOf<CtlFanProperties>(), Version = 0 };
                if (_getFanProperties(handle, ref p) != Success) continue;
                bool percent = (p.SupportedUnits & (1u << 1)) != 0;
                bool defaultMode = (p.SupportedModes & (1u << 0)) != 0 && _setFanDefault != null;
                bool fixedMode = (p.SupportedModes & (1u << 1)) != 0 && _setFanFixed != null;
                if (_getFanState(handle, percent ? 1u : 0u, out int speed) != Success || speed < 0)
                    continue;
                result.Add(new Fan { Handle = handle, Index = fanIndex, MaxRpm = p.MaxRpm, CanControl = p.CanControl && fixedMode && defaultMode,
                    SupportsPercent = percent, SupportsDefault = defaultMode });
            }
            return result;
        }

        public bool TryGetTelemetry(Adapter adapter, out TelemetrySnapshot snapshot, out string message)
        {
            snapshot = null;
            if (!IsInitialized || adapter == null || adapter.Handle == IntPtr.Zero || _getPowerTelemetry == null)
            { message = "IGCL power telemetry is unavailable."; return false; }
            var p = new CtlPowerTelemetry { Size = (uint)Marshal.SizeOf<CtlPowerTelemetry>(), Version = 0,
                Psu = new CtlPsuInfo[PsuCount], FanSpeed = new CtlTelemetryItem[FanCount] };
            uint result = _getPowerTelemetry(adapter.Handle, ref p);
            if (result != Success) { message = $"ctlPowerTelemetryGet failed: 0x{result:X8}"; return false; }
            snapshot = new TelemetrySnapshot {
                TemperatureC = Value(p.GpuCurrentTemperature, 5), VramTemperatureC = Value(p.VramCurrentTemperature, 5),
                VoltageV = Voltage(p.GpuVoltage), CoreClockMhz = Value(p.GpuCurrentClockFrequency, 0),
                MemoryClockMhz = Value(p.VramCurrentClockFrequency, 0), EnergyJoules = Value(p.GpuEnergyCounter, 6),
                TotalCardEnergyJoules = Value(p.TotalCardEnergyCounter, 6), TimestampSeconds = Value(p.TimeStamp, 7),
                GlobalActivitySeconds = Value(p.GlobalActivityCounter, 7),
                RenderActivitySeconds = Value(p.RenderComputeActivityCounter, 7), MediaActivitySeconds = Value(p.MediaActivityCounter, 7),
                PowerLimited = p.GpuPowerLimited, TemperatureLimited = p.GpuTemperatureLimited,
                CurrentLimited = p.GpuCurrentLimited, VoltageLimited = p.GpuVoltageLimited, UtilizationLimited = p.GpuUtilizationLimited
            };
            var fans = new List<double>();
            if (p.FanSpeed != null) foreach (var fan in p.FanSpeed)
            {
                double? rpm = Value(fan, 9);
                fans.Add(rpm.HasValue && rpm.Value >= 0 ? rpm.Value : -1);
            }
            snapshot.FanRpm = fans;
            message = "OK"; return true;
        }

        private static double? Voltage(CtlTelemetryItem item)
        {
            if (!item.Supported) return null;
            if (item.Units == 3) return Number(item);
            if (item.Units == 13) { double? value = Number(item); return value / 1000.0; }
            return null;
        }
        private static double? Value(CtlTelemetryItem item, uint units)
            => item.Supported && item.Units == units ? Number(item) : (double?)null;
        private static double? Number(CtlTelemetryItem item)
        {
            double value = item.Type == 9 ? item.Value.Double : item.Type == 8 ? item.Value.Float :
                item.Type == 7 ? item.Value.U64 : item.Type == 6 ? item.Value.I64 :
                item.Type == 5 ? item.Value.U32 : item.Type == 4 ? item.Value.I32 : double.NaN;
            return double.IsFinite(value) ? value : (double?)null;
        }

        public static bool TryCalculatePowerWatts(TelemetrySnapshot previous, TelemetrySnapshot current, out double watts)
        {
            watts = 0;
            if (previous == null || current == null || !previous.EnergyJoules.HasValue || !current.EnergyJoules.HasValue)
                return false;
            double elapsed = Delta(previous.TimestampSeconds, current.TimestampSeconds);
            double energy = Delta(previous.EnergyJoules, current.EnergyJoules);
            if (elapsed <= 0 || energy < 0) return false;
            watts = energy / elapsed;
            return double.IsFinite(watts) && watts >= 0 && watts <= 100000;
        }

        public static bool TryCalculateActivityPercent(TelemetrySnapshot previous, TelemetrySnapshot current, out double percent)
        {
            percent = 0;
            if (previous == null || current == null || !previous.GlobalActivitySeconds.HasValue || !current.GlobalActivitySeconds.HasValue)
                return false;
            double elapsed = Delta(previous.TimestampSeconds, current.TimestampSeconds);
            double active = Delta(previous.GlobalActivitySeconds, current.GlobalActivitySeconds);
            if (elapsed <= 0 || active < 0) return false;
            percent = Math.Clamp(active / elapsed * 100.0, 0, 100);
            return double.IsFinite(percent);
        }

        private static double Delta(double? before, double? after)
            => before.HasValue && after.HasValue ? after.Value - before.Value : double.NaN;

        public bool TrySetFanPercent(Adapter adapter, Fan fan, int percent, out string message)
        {
            if (!IsInitialized || adapter == null || fan == null || !fan.CanControl || !fan.SupportsPercent || _setFanFixed == null)
            { message = "Intel fan control is not verified for this fan."; return false; }
            percent = Math.Clamp(percent, 0, 100);
            var speed = new CtlFanSpeed { Size = (uint)Marshal.SizeOf<CtlFanSpeed>(), Version = 0, Speed = percent, Units = 1 };
            uint result = _setFanFixed(fan.Handle, ref speed);
            message = result == Success ? "OK" : $"ctlFanSetFixedSpeedMode failed: 0x{result:X8}";
            return result == Success;
        }

        public bool TrySetFanDefault(Adapter adapter, Fan fan, out string message)
        {
            if (!IsInitialized || adapter == null || fan == null || !fan.SupportsDefault || _setFanDefault == null)
            { message = "Intel fan automatic mode is not available."; return false; }
            uint result = _setFanDefault(fan.Handle);
            message = result == Success ? "OK" : $"ctlFanSetDefaultMode failed: 0x{result:X8}";
            return result == Success;
        }

        public string StatusText() => !IsRuntimeAvailable
            ? "Intel IGCL: unavailable -> " + (string.IsNullOrWhiteSpace(LastError) ? "ControlLib.dll not loaded" : LastError)
            : $"Intel IGCL: {(IsInitialized ? "initialized" : "loaded")}, adapters={_adapters.Count}, version={Version >> 16}.{Version & 0xFFFF}";

        public void Dispose()
        {
            try { if (_api != IntPtr.Zero && _close != null) _close(_api); } catch { }
            _api = IntPtr.Zero; _close = null; _enumerate = null; _getProperties = null;
            _getPowerTelemetry = null; _enumFans = null; _getFanProperties = null; _getFanState = null; _setFanDefault = null; _setFanFixed = null;
            if (_library != IntPtr.Zero) { try { NativeLibrary.Free(_library); } catch { } }
            _library = IntPtr.Zero; _adapters.Clear(); IsInitialized = false; IsRuntimeAvailable = false;
        }
    }
}
