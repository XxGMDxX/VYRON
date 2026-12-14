using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GPUControlLab
{
    /// <summary>Optional Level Zero Sysman probe. It enumerates only runtime handles; it never writes hardware.</summary>
    internal sealed class IntelLevelZeroNative : IDisposable
    {
        private const uint Success = 0;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint ZesInitDelegate(uint flags);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint ZesDriverGetDelegate(ref uint count, IntPtr[] drivers);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint ZesDeviceGetDelegate(IntPtr driver, ref uint count, IntPtr[] devices);

        private IntPtr _library;
        private ZesInitDelegate _init;
        private ZesDriverGetDelegate _driverGet;
        private ZesDeviceGetDelegate _deviceGet;
        private readonly List<IntPtr> _drivers = new List<IntPtr>();

        public bool IsRuntimeAvailable { get; private set; }
        public bool IsInitialized { get; private set; }
        public int DriverCount => _drivers.Count;
        public int DeviceCount { get; private set; }
        public string LastError { get; private set; } = "";

        public bool Initialize(out string message)
        {
            if (IsInitialized) { message = StatusText(); return true; }
            Dispose();
            if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            { message = LastError = "Level Zero Sysman requires an x64 process."; return false; }
            try
            {
                string path = System.IO.Path.Combine(Environment.SystemDirectory, "ze_loader.dll");
                if (!NativeLibrary.TryLoad(path, out _library))
                { message = LastError = "ze_loader.dll not found in the Windows system directory."; return false; }
                IsRuntimeAvailable = true;
                _init = Resolve<ZesInitDelegate>("zesInit");
                _driverGet = Resolve<ZesDriverGetDelegate>("zesDriverGet");
                _deviceGet = Resolve<ZesDeviceGetDelegate>("zesDeviceGet");
                uint result = _init(0);
                if (result != Success)
                { message = LastError = $"zesInit failed: 0x{result:X8}"; Dispose(); return false; }
                uint count = 0;
                result = _driverGet(ref count, null);
                if (result != Success) { message = LastError = $"zesDriverGet(count) failed: 0x{result:X8}"; Dispose(); return false; }
                if (count > 0)
                {
                    var handles = new IntPtr[count];
                    result = _driverGet(ref count, handles);
                    if (result != Success) { message = LastError = $"zesDriverGet failed: 0x{result:X8}"; Dispose(); return false; }
                    foreach (IntPtr driver in handles)
                    {
                        if (driver == IntPtr.Zero) continue;
                        _drivers.Add(driver);
                        uint devices = 0;
                        if (_deviceGet(driver, ref devices, null) == Success) DeviceCount += checked((int)devices);
                    }
                }
                IsInitialized = true;
                message = StatusText();
                return true;
            }
            catch (Exception ex)
            {
                message = LastError = ex.GetType().Name + ": " + ex.Message;
                Dispose();
                return false;
            }
        }

        private T Resolve<T>(string name) where T : Delegate
        {
            if (!NativeLibrary.TryGetExport(_library, name, out IntPtr address) || address == IntPtr.Zero)
                throw new MissingMethodException("ze_loader.dll export not found: " + name);
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        public string StatusText() => !IsRuntimeAvailable
            ? "Intel Level Zero: unavailable -> " + (string.IsNullOrWhiteSpace(LastError) ? "ze_loader.dll not loaded" : LastError)
            : $"Intel Level Zero: {(IsInitialized ? "initialized" : "loaded")}, drivers={DriverCount}, devices={DeviceCount}";

        public void Dispose()
        {
            _drivers.Clear(); DeviceCount = 0; IsInitialized = false; IsRuntimeAvailable = false;
            _init = null; _driverGet = null; _deviceGet = null;
            if (_library != IntPtr.Zero) { try { NativeLibrary.Free(_library); } catch { } }
            _library = IntPtr.Zero;
        }
    }
}
