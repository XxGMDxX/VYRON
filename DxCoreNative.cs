using System;
using System.Runtime.InteropServices;

namespace GPUControlLab
{
    /// <summary>Optional DXCore adapter-list probe. It enumerates a read-only snapshot and releases all COM objects.</summary>
    internal sealed class DxCoreNative : IDisposable
    {
        private const int SOk = 0;
        private static readonly Guid FactoryIid = new Guid("78ee5945-c36e-4b13-a669-005dd11c0f06");

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateFactoryDelegate(ref Guid iid, out IntPtr factory);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint ReleaseDelegate(IntPtr unknown);

        private IntPtr _library;
        private IntPtr _factory;
        private CreateFactoryDelegate _createFactory;
        private ReleaseDelegate _release;

        public bool IsRuntimeAvailable { get; private set; }
        public bool IsInitialized { get; private set; }
        public int AdapterCount { get; private set; }
        public string LastError { get; private set; } = "";

        public bool Initialize(out string message)
        {
            if (IsInitialized) { message = StatusText(); return true; }
            Dispose();
            try
            {
                Guid factoryIid = FactoryIid;
                string path = System.IO.Path.Combine(Environment.SystemDirectory, "dxcore.dll");
                if (!NativeLibrary.TryLoad(path, out _library))
                { message = LastError = "dxcore.dll not found in the Windows system directory."; return false; }
                IsRuntimeAvailable = true;
                _createFactory = Resolve<CreateFactoryDelegate>("DXCoreCreateAdapterFactory");
                if (_createFactory(ref factoryIid, out _factory) != 0 || _factory == IntPtr.Zero)
                { message = LastError = "DXCoreCreateAdapterFactory failed."; Dispose(); return false; }
                _release = GetVtable<ReleaseDelegate>(_factory, 2);
                // Factory creation is the only COM operation currently enabled here.
                // DXGI performs the actual adapter enumeration; keeping this probe
                // factory-only avoids an unverified ABI surface on older Windows builds.
                AdapterCount = -1;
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
            if (!NativeLibrary.TryGetExport(_library, name, out IntPtr p) || p == IntPtr.Zero)
                throw new MissingMethodException("dxcore.dll export not found: " + name);
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }

        private static T GetVtable<T>(IntPtr instance, int index) where T : Delegate
        {
            IntPtr table = Marshal.ReadIntPtr(instance);
            IntPtr address = Marshal.ReadIntPtr(table, index * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        public string StatusText() => !IsRuntimeAvailable
            ? "DXCore: unavailable -> " + (string.IsNullOrWhiteSpace(LastError) ? "dxcore.dll not loaded" : LastError)
            : $"DXCore: {(IsInitialized ? "factory available" : "loaded")}, adapter enumeration=DXGI";

        public void Dispose()
        {
            try { if (_factory != IntPtr.Zero && _release != null) _release(_factory); } catch { }
            _factory = IntPtr.Zero; AdapterCount = -1; IsInitialized = false; IsRuntimeAvailable = false;
            _createFactory = null; _release = null;
            if (_library != IntPtr.Zero) { try { NativeLibrary.Free(_library); } catch { } }
            _library = IntPtr.Zero;
        }
    }
}
