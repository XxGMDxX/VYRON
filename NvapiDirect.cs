using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace GPUControlLab
{
    internal sealed class NvapiDirect : IDisposable
    {
        public const int Ok = 0;

        private const uint ID_Initialize = 0x0150E828;
        private const uint ID_Unload = 0xD22BDD7E;
        private const uint ID_GetErrorMessage = 0x6C2D048C;
        private const uint ID_EnumPhysicalGPUs = 0xE5AC921F;
        private const uint ID_GPU_GetFullName = 0xCEEE8E9F;
        private const uint ID_GetTachReading = 0x5F608315;
        private const uint ID_GPU_GetThermalSettings = 0xE3640A56;
        private const uint ID_GPU_GetDynamicPstatesInfoEx = 0x60DED2ED;

        private const uint ID_GetInfo = 0xFB85B01E;
        private const uint ID_GetStatus = 0x35AED5E8;
        private const uint ID_GetControl = 0x814B209F;
        private const uint ID_SetControl = 0xA58971A5;
        private const uint ID_GetCoolerSettings = 0xDA141340;
        private const uint ID_SetCoolerLevels = 0x891FA0AE;

        private const int INFO_SIZE = 1580;
        private const int STATUS_SIZE = 1704;
        private const int CONTROL_SIZE = 1452;
        private const int INFO_COUNT = 8, INFO_START = 44, INFO_STRIDE = 48;
        private const int STATUS_COUNT = 4, STATUS_START = 40, STATUS_STRIDE = 52;
        private const int CONTROL_COUNT = 8, CONTROL_START = 44, CONTROL_STRIDE = 44;

        private IntPtr _lib;
        private QueryDelegate _query;
        private InitDelegate _init;
        private UnloadDelegate _unload;
        private ErrorDelegate _error;
        private EnumDelegate _enum;
        private NameDelegate _name;
        private TachDelegate _tach;
        private ThermalDelegate _getThermalSettings;
        private BufferDelegate _getDynamicPstates;
        private BufferDelegate _getInfo, _getStatus, _getControl, _setControl;
        private CoolerSettingsDelegate _getCoolerSettings;
        private CoolerLevelsDelegate _setCoolerLevels;
        private readonly List<IntPtr> _gpus = new List<IntPtr>();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr QueryDelegate(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int InitDelegate();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int UnloadDelegate();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ErrorDelegate(int status, StringBuilder message);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int EnumDelegate([Out] IntPtr[] handles, ref uint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NameDelegate(IntPtr gpu, StringBuilder name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int TachDelegate(IntPtr gpu, out uint rpm);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int BufferDelegate(IntPtr gpu, IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ThermalDelegate(IntPtr gpu, uint sensorIndex, IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CoolerSettingsDelegate(IntPtr gpu, uint target, IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CoolerLevelsDelegate(IntPtr gpu, uint target, IntPtr buffer);

        public sealed class FanState
        {
            public uint Count, Id, MaxRpm, Rpm, MinLevel, MaxLevel, CurrentLevel, ControlLevel, Mode;
        }

        public bool IsAvailable { get; private set; }
        public int GpuCount => _gpus.Count;
        public bool CanReadLegacyTach => _tach != null;
        public bool CanWriteFanControl => _getControl != null && _setControl != null;

        public bool Initialize(out string error)
        {
            error = "";
            try
            {
                if (!NativeLibrary.TryLoad("nvapi64.dll", out _lib))
                {
                    error = "nvapi64.dll no encontrada.";
                    return false;
                }

                _query = Marshal.GetDelegateForFunctionPointer<QueryDelegate>(
                    NativeLibrary.GetExport(_lib, "nvapi_QueryInterface"));

                _init = Resolve<InitDelegate>(ID_Initialize, true);
                _unload = Resolve<UnloadDelegate>(ID_Unload, false);
                _error = Resolve<ErrorDelegate>(ID_GetErrorMessage, false);
                _enum = Resolve<EnumDelegate>(ID_EnumPhysicalGPUs, true);
                _name = Resolve<NameDelegate>(ID_GPU_GetFullName, false);
                _tach = Resolve<TachDelegate>(ID_GetTachReading, false);
                _getThermalSettings = Resolve<ThermalDelegate>(ID_GPU_GetThermalSettings, false);
                _getDynamicPstates = Resolve<BufferDelegate>(ID_GPU_GetDynamicPstatesInfoEx, false);
                _getInfo = Resolve<BufferDelegate>(ID_GetInfo, false);
                _getStatus = Resolve<BufferDelegate>(ID_GetStatus, false);
                _getControl = Resolve<BufferDelegate>(ID_GetControl, false);
                _setControl = Resolve<BufferDelegate>(ID_SetControl, false);
                _getCoolerSettings = Resolve<CoolerSettingsDelegate>(ID_GetCoolerSettings, false);
                _setCoolerLevels = Resolve<CoolerLevelsDelegate>(ID_SetCoolerLevels, false);

                int r = _init();
                if (r != Ok)
                {
                    error = "NvAPI_Initialize: " + Describe(r);
                    return false;
                }

                IntPtr[] arr = new IntPtr[64];
                uint count = 0;
                r = _enum(arr, ref count);
                if (r != Ok)
                {
                    error = "NvAPI_EnumPhysicalGPUs: " + Describe(r);
                    return false;
                }

                _gpus.Clear();
                for (int i = 0; i < count; i++) _gpus.Add(arr[i]);
                IsAvailable = true;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Dispose();
                return false;
            }
        }

        private T Resolve<T>(uint id, bool required) where T : Delegate
        {
            IntPtr p = _query(id);
            if (p == IntPtr.Zero)
            {
                if (required) throw new MissingMethodException($"NVAPI 0x{id:X8}");
                return null;
            }
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }

        public string Describe(int r)
        {
            if (_error != null)
            {
                try
                {
                    var sb = new StringBuilder(64);
                    if (_error(r, sb) == Ok && sb.Length > 0) return $"{sb} ({r})";
                }
                catch { }
            }
            return "NVAPI status " + r;
        }

        public string GetName(int index)
        {
            if (index < 0 || index >= _gpus.Count || _name == null) return "--";
            var sb = new StringBuilder(64);
            return _name(_gpus[index], sb) == Ok ? sb.ToString() : "--";
        }

        public bool TryGetTemperature(int index, out uint temperature, out string error)
        {
            temperature = 0;
            error = "";
            if (_getThermalSettings == null || index < 0 || index >= _gpus.Count)
            {
                error = "NVAPI thermal settings unavailable.";
                return false;
            }

            const int sensorSize = 20;
            const int sensorCount = 3;
            IntPtr p = Alloc(8 + sensorSize * sensorCount);
            try
            {
                uint[] sensorRequests = { 15, 0, 1, 2 };
                foreach (uint sensorRequest in sensorRequests)
                {
                    Write(p, 4, 0);
                    int status = _getThermalSettings(_gpus[index], sensorRequest, p);
                    if (status != Ok)
                    {
                        error = Describe(status);
                        continue;
                    }

                    int count = Math.Min((int)Read(p, 4), sensorCount);
                    for (int i = 0; i < count; i++)
                    {
                        int offset = 8 + i * sensorSize;
                        uint current = Read(p, offset + 12);
                        uint target = Read(p, offset + 16);
                        if (current > 0 && current <= 200 && (target == 1 || temperature == 0))
                            temperature = current;
                        if (target == 1 && current > 0 && current <= 200) break;
                    }

                    if (temperature > 0) return true;
                }
                return false;
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        public bool TryGetDynamicPstates(int index, out uint gpuLoad, out uint memoryLoad)
        {
            gpuLoad = 0;
            memoryLoad = 0;
            if (_getDynamicPstates == null || index < 0 || index >= _gpus.Count) return false;

            IntPtr p = Alloc(40);
            try
            {
                if (_getDynamicPstates(_gpus[index], p) != Ok) return false;
                bool gpuPresent = (Read(p, 8) & 1) != 0;
                bool memoryPresent = (Read(p, 16) & 1) != 0;
                gpuLoad = Read(p, 12);
                memoryLoad = Read(p, 20);
                return gpuPresent || memoryPresent;
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        private static uint Version(int size) => unchecked((uint)(size | (1 << 16)));
        private static IntPtr Alloc(int size)
        {
            IntPtr p = Marshal.AllocHGlobal(size);
            byte[] z = new byte[size];
            Marshal.Copy(z, 0, p, size);
            Write(p, 0, Version(size));
            return p;
        }
        private static uint Read(IntPtr p, int o) => unchecked((uint)Marshal.ReadInt32(p, o));
        private static void Write(IntPtr p, int o, uint v) => Marshal.WriteInt32(p, o, unchecked((int)v));

        public int ProbeLegacyTach(int index, out uint rpm)
        {
            rpm = 0;
            if (_tach == null || index < 0 || index >= _gpus.Count) return -1;
            return _tach(_gpus[index], out rpm);
        }

        public bool TryGetFanState(int index, out FanState s, out string error)
        {
            s = new FanState(); error = "";
            if (index < 0 || index >= _gpus.Count) { error = "GPU NVAPI inválida."; return false; }
            if (_getInfo == null || _getStatus == null || _getControl == null)
            { error = "ClientFanCoolers no disponible."; return false; }

            IntPtr i = Alloc(INFO_SIZE), st = Alloc(STATUS_SIZE), c = Alloc(CONTROL_SIZE);
            try
            {
                int ri = _getInfo(_gpus[index], i);
                int rs = _getStatus(_gpus[index], st);
                int rc = _getControl(_gpus[index], c);
                if (ri != Ok || rs != Ok || rc != Ok)
                {
                    error = $"GetInfo={Describe(ri)} GetStatus={Describe(rs)} GetControl={Describe(rc)}";
                    return false;
                }

                s.Count = Math.Min(Read(i, INFO_COUNT), Math.Min(Read(st, STATUS_COUNT), Read(c, CONTROL_COUNT)));
                if (s.Count == 0) { error = "0 coolers."; return false; }

                s.Id = Read(c, CONTROL_START);
                s.MaxRpm = Read(i, INFO_START + 12);
                s.Rpm = Read(st, STATUS_START + 4);
                s.MinLevel = Read(st, STATUS_START + 8);
                s.MaxLevel = Read(st, STATUS_START + 12);
                s.CurrentLevel = Read(st, STATUS_START + 16);
                s.ControlLevel = Read(c, CONTROL_START + 4);
                s.Mode = Read(c, CONTROL_START + 8);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(i); Marshal.FreeHGlobal(st); Marshal.FreeHGlobal(c);
            }
        }

        public bool CanUseFanControl(int index, out string error)
        {
            error = "";
            if (index < 0 || index >= _gpus.Count || _getControl == null || _setControl == null)
            {
                if (!CanUseLegacyCoolerControl(index, out error))
                    return false;
                return true;
            }

            IntPtr c = Alloc(CONTROL_SIZE);
            try
            {
                int r = _getControl(_gpus[index], c);
                if (r != Ok)
                {
                    return CanUseLegacyCoolerControl(index, out error);
                }

                uint count = Read(c, CONTROL_COUNT);
                if (count == 0 || count > 32)
                {
                    error = "No hay coolers controlables.";
                    return false;
                }

                return true;
            }
            finally { Marshal.FreeHGlobal(c); }
        }

        private bool CanUseLegacyCoolerControl(int index, out string error)
        {
            error = "";
            if (index < 0 || index >= _gpus.Count || _getCoolerSettings == null || _setCoolerLevels == null)
            {
                error = "NVAPI SetCoolerLevels no disponible.";
                return false;
            }

            const int settingsSize = 1288; // version + count + 20 NV_COOLER entries (64 bytes each)
            IntPtr settings = Alloc(settingsSize);
            Write(settings, 0, unchecked((uint)(settingsSize | (3 << 16))));
            try
            {
                int r = _getCoolerSettings(_gpus[index], 7, settings);
                if (r != Ok)
                {
                    error = Describe(r);
                    return false;
                }

                uint count = Read(settings, 4);
                if (count == 0 || count > 20)
                {
                    error = "NVAPI no reporta coolers controlables.";
                    return false;
                }

                return true;
            }
            finally { Marshal.FreeHGlobal(settings); }
        }

        public int SetFan(int index, bool automatic, uint level, out string details)
        {
            details = "";
            if (index < 0 || index >= _gpus.Count)
            { details = "GPU NVAPI inválida."; return -1; }

            if (_setCoolerLevels != null)
            {
                const int levelsSize = 164; // version + 20 x (level, policy)
                IntPtr levels = Alloc(levelsSize);
                try
                {
                    uint policy = automatic ? 32u : 1u; // DEFAULT or MANUAL
                    for (int x = 0; x < 20; x++)
                    {
                        Write(levels, 4 + x * 8, automatic ? 0u : Math.Min(level, 100u));
                        Write(levels, 8 + x * 8, policy);
                    }

                    int legacyStatus = _setCoolerLevels(_gpus[index], 7, levels);
                    details = Describe(legacyStatus);
                    if (legacyStatus == Ok)
                        return legacyStatus;
                }
                finally { Marshal.FreeHGlobal(levels); }
            }

            if (_getControl == null || _setControl == null)
            { details = "NVAPI no expone control de ventilador compatible."; return -1; }

            IntPtr c = Alloc(CONTROL_SIZE);
            try
            {
                int r = _getControl(_gpus[index], c);
                if (r != Ok) { details = Describe(r); return r; }

                uint count = Read(c, CONTROL_COUNT);
                if (count == 0 || count > 32) { details = "count inválido."; return -2; }

                level = Math.Min(level, 100u);
                for (int x = 0; x < count; x++)
                {
                    int o = CONTROL_START + x * CONTROL_STRIDE;
                    Write(c, o + 8, automatic ? 0u : 1u);
                    Write(c, o + 4, automatic ? 0u : level);
                }

                r = _setControl(_gpus[index], c);
                details = Describe(r);
                return r;
            }
            finally { Marshal.FreeHGlobal(c); }
        }

        public string RawSnapshot(int index)
        {
            if (index < 0 || index >= _gpus.Count) return "GPU NVAPI inválida.";
            var sb = new StringBuilder();
            sb.AppendLine("=== NVAPI DIRECT RAW ===");
            sb.AppendLine("GPU: " + GetName(index));

            if (_getInfo == null || _getStatus == null || _getControl == null)
            {
                sb.AppendLine("ClientFanCoolers no disponible.");
                return sb.ToString();
            }

            IntPtr i = Alloc(INFO_SIZE), st = Alloc(STATUS_SIZE), c = Alloc(CONTROL_SIZE);
            try
            {
                int ri = _getInfo(_gpus[index], i);
                int rs = _getStatus(_gpus[index], st);
                int rc = _getControl(_gpus[index], c);

                sb.AppendLine("GetInfo: " + Describe(ri));
                sb.AppendLine("GetStatus: " + Describe(rs));
                sb.AppendLine("GetControl: " + Describe(rc));

                if (ri == Ok)
                {
                    sb.AppendLine($"INFO v=0x{Read(i,0):X8} count={Read(i,INFO_COUNT)}");
                    sb.AppendLine($" ID={Read(i,INFO_START)} MaxRPM={Read(i,INFO_START+12)} U3={Read(i,INFO_START+4)} U4={Read(i,INFO_START+8)}");
                    sb.AppendLine(Hex("INFO", i, INFO_SIZE));
                }
                if (rs == Ok)
                {
                    sb.AppendLine($"STATUS v=0x{Read(st,0):X8} count={Read(st,STATUS_COUNT)}");
                    sb.AppendLine($" ID={Read(st,STATUS_START)} RPM={Read(st,STATUS_START+4)} Min={Read(st,STATUS_START+8)} Max={Read(st,STATUS_START+12)} Current={Read(st,STATUS_START+16)}");
                    sb.AppendLine(Hex("STATUS", st, STATUS_SIZE));
                }
                if (rc == Ok)
                {
                    sb.AppendLine($"CONTROL v=0x{Read(c,0):X8} count={Read(c,CONTROL_COUNT)}");
                    sb.AppendLine($" ID={Read(c,CONTROL_START)} Level={Read(c,CONTROL_START+4)} Mode={Read(c,CONTROL_START+8)}");
                    sb.AppendLine(Hex("CONTROL", c, CONTROL_SIZE));
                }

                uint rpm; int tr = ProbeLegacyTach(index, out rpm);
                sb.AppendLine($"Legacy GetTachReading: {Describe(tr)} RPM={rpm}");
                return sb.ToString();
            }
            finally
            {
                Marshal.FreeHGlobal(i); Marshal.FreeHGlobal(st); Marshal.FreeHGlobal(c);
            }
        }

        public string ApiScan(int index)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== NVIDIA API SCAN ===");
            sb.AppendLine("GPU: " + GetName(index));
            sb.AppendLine($"NVAPI initialized: {IsAvailable}");
            sb.AppendLine($"Tachometer delegate: {_tach != null}");
            sb.AppendLine($"ClientFanCoolers GetInfo/Status/GetControl/SetControl: {_getInfo != null}/{_getStatus != null}/{_getControl != null}/{_setControl != null}");
            sb.AppendLine($"Legacy CoolerSettings/SetCoolerLevels: {_getCoolerSettings != null}/{_setCoolerLevels != null}");
            sb.AppendLine($"Thermal/P-state delegates: {_getThermalSettings != null}/{_getDynamicPstates != null}");

            if (index < 0 || index >= _gpus.Count)
            {
                sb.AppendLine("GPU index inválido.");
                return sb.ToString();
            }

            if (_getCoolerSettings != null)
            {
                const int settingsSize = 1288;
                IntPtr settings = Alloc(settingsSize);
                Write(settings, 0, unchecked((uint)(settingsSize | (3 << 16))));
                try
                {
                    int status = _getCoolerSettings(_gpus[index], 7, settings);
                    sb.AppendLine("GetCoolerSettings(target=ALL): " + Describe(status));
                    if (status == Ok)
                    {
                        uint count = Read(settings, 4);
                        sb.AppendLine("Cooler count: " + count);
                        if (count > 0 && count <= 20)
                        {
                            sb.AppendLine($"Cooler[0]: type={Read(settings, 8)} controller={Read(settings, 12)} min={Read(settings, 24)} max={Read(settings, 28)} current={Read(settings, 32)} policy={Read(settings, 36)} active={Read(settings, 52)}");
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(settings); }
            }

            if (_tach != null)
            {
                int status = ProbeLegacyTach(index, out uint rpm);
                sb.AppendLine($"GetTachReading: {Describe(status)} RPM={rpm}");
            }

            if (TryGetTemperature(index, out uint temperature, out string thermalError))
                sb.AppendLine($"Thermal settings: OK temperature={temperature} °C");
            else
                sb.AppendLine("Thermal settings: " + thermalError);

            if (TryGetDynamicPstates(index, out uint gpuLoad, out uint memoryLoad))
                sb.AppendLine($"Dynamic P-states: OK GPU={gpuLoad}% memory={memoryLoad}%");
            else
                sb.AppendLine("Dynamic P-states: unavailable");

            if (TryGetFanState(index, out FanState state, out string fanError))
                sb.AppendLine($"ClientFanCoolers state: OK count={state.Count} level={state.CurrentLevel}% mode={state.Mode}");
            else
                sb.AppendLine("ClientFanCoolers state: " + fanError);

            sb.AppendLine("Control candidate: " + (CanUseFanControl(index, out string controlError) ? "YES" : "NO - " + controlError));
            sb.AppendLine("No write was issued by this scan.");
            return sb.ToString();
        }

        private static string Hex(string title, IntPtr p, int size)
        {
            var sb = new StringBuilder();
            int n = Math.Min(size, 256);
            byte[] b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            sb.AppendLine($"RAW {title} ({n} bytes):");
            for (int x = 0; x < n; x += 16)
            {
                sb.Append(x.ToString("X4")).Append("  ");
                for (int j = 0; j < 16; j++)
                    sb.Append(x + j < n ? b[x + j].ToString("X2") + " " : "   ");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        public void Dispose()
        {
            IsAvailable = false;
            _gpus.Clear();
            if (_unload != null) { try { _unload(); } catch { } }
            if (_lib != IntPtr.Zero) { try { NativeLibrary.Free(_lib); } catch { } _lib = IntPtr.Zero; }
        }
    }
}
