using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace GPUControlLab
{
    /// <summary>
    /// Local dependency status for VYRON. The public edition never downloads or
    /// installs software automatically.
    ///
    /// The published client is intended to be self-contained, so the end user does not
    /// need a system-wide .NET runtime. PawnIO is detected when present; installation is
    /// deliberately left to the user because the public edition has no network bootstrapper.
    /// GPU vendor runtimes (NVML/NVAPI/ADL/ADLX/OpenCL) are supplied by the installed
    /// NVIDIA/AMD/Intel display driver and are therefore detected, not force-installed.
    /// </summary>
    internal sealed class DependencyManager
    {
        public static readonly DependencyManager Shared = new DependencyManager();

        private const string PawnIoRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
        private static readonly Version PawnIoMinimumVersion = new Version(2, 2, 0, 0);

        private readonly object _sync = new object();
        private string _lastError = "";
        private Version _pawnIoVersion;
        private bool _pawnIoInstalled;
        private bool _pawnIoInstalledThisRun;
        private bool _rebootRequired;
        private DateTime? _lastCheckUtc;

        public bool PawnIoInstalled { get { lock (_sync) return _pawnIoInstalled; } }
        public Version PawnIoVersion { get { lock (_sync) return _pawnIoVersion; } }
        public bool PawnIoInstalledThisRun { get { lock (_sync) return _pawnIoInstalledThisRun; } }
        public bool RebootRequired { get { lock (_sync) return _rebootRequired; } }
        public string LastError { get { lock (_sync) return _lastError; } }

        private DependencyManager() { }

        public void EnsureCoreDependencies()
        {
            lock (_sync)
            {
                _lastCheckUtc = DateTime.UtcNow;
                _lastError = "";
                _pawnIoInstalledThisRun = false;
                _rebootRequired = false;
            }

            RefreshPawnIoState();

            Version current = PawnIoVersion;
            if (PawnIoInstalled && current != null && current >= PawnIoMinimumVersion)
            {
                WriteLog("PawnIO OK: " + current);
                return;
            }

            lock (_sync) _lastError = "PawnIO is not installed or is below the required version; no automatic download is performed.";
            WriteLog("PawnIO unavailable; automatic network installation is disabled in the public edition.");
        }

        private void RefreshPawnIoState()
        {
            Version version = ReadPawnIoVersion();
            lock (_sync)
            {
                _pawnIoVersion = version;
                _pawnIoInstalled = version != null;
            }
        }

        private static Version ReadPawnIoVersion()
        {
            string value = ReadRegistryDisplayVersion(RegistryView.Registry64);
            if (string.IsNullOrWhiteSpace(value))
                value = ReadRegistryDisplayVersion(RegistryView.Registry32);

            if (Version.TryParse(value, out Version parsed))
                return parsed;
            return null;
        }

        private static string ReadRegistryDisplayVersion(RegistryView view)
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using RegistryKey key = baseKey.OpenSubKey(PawnIoRegistryPath);
                return key?.GetValue("DisplayVersion") as string;
            }
            catch
            {
                return null;
            }
        }


        public string StatusText()
        {
            Version version;
            bool installed;
            bool installedThisRun;
            bool reboot;
            string error;
            DateTime? checkedUtc;
            lock (_sync)
            {
                version = _pawnIoVersion;
                installed = _pawnIoInstalled;
                installedThisRun = _pawnIoInstalledThisRun;
                reboot = _rebootRequired;
                error = _lastError;
                checkedUtc = _lastCheckUtc;
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON DEPENDENCIES ===");
            sb.AppendLine("Deployment target: self-contained win-x64 when using PUBLISH_EXE.bat");
            sb.AppendLine(".NET end-user install: NOT REQUIRED for self-contained publish");
            sb.AppendLine();
            sb.AppendLine("PawnIO:");
            sb.AppendLine("  Installed: " + installed);
            sb.AppendLine("  Version: " + (version?.ToString() ?? "--"));
            sb.AppendLine("  Required minimum: " + PawnIoMinimumVersion);
            sb.AppendLine("  Installed/upgraded this run: " + installedThisRun);
            sb.AppendLine("  Reboot required: " + reboot);
            if (!string.IsNullOrWhiteSpace(error)) sb.AppendLine("  Last bootstrap error: " + error);
            if (checkedUtc.HasValue) sb.AppendLine("  Last check UTC: " + checkedUtc.Value.ToString("O"));
            sb.AppendLine();
            sb.AppendLine("Bundled/published with VYRON (no separate installation):");
            sb.AppendLine("  LibreHardwareMonitorLib + NuGet transitive libraries");
            sb.AppendLine("  VYRON managed code and .NET 10 runtime (self-contained publish)");
            sb.AppendLine();
            sb.AppendLine("Provided by the installed GPU driver; detected but not force-installed:");
            sb.AppendLine("  NVIDIA: nvml.dll / nvapi64.dll");
            sb.AppendLine("  AMD: atiadlxx.dll / amdadlx64.dll");
            sb.AppendLine("  OpenCL: OpenCL.dll");
            sb.AppendLine();
            sb.AppendLine("Windows built-in APIs: SetupAPI, Kernel32, WMI/System.Management.");
            return sb.ToString();
        }

        private static void WriteLog(string text)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VYRON");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "dependencies.log");
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
            }
            catch { }
        }
    }
}
