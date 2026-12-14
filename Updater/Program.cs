using System.Diagnostics;
using System.IO.Compression;
using System.Windows.Forms;

namespace VYRON.Updater;

internal static class Program
{
    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "VYRON-updater.log");

    public static int Main(string[] args)
    {
        try
        {
            Log("Updater started.");
            string package = Value(args, "--package");
            string target = Value(args, "--target");
            string restart = Value(args, "--restart");
            string expectedVersion = Value(args, "--expected-version");
            int pid = int.Parse(Value(args, "--pid"));
            RecoverLegacyArguments(ref target, ref restart);
            Log("Arguments package=" + package + "; target=" + target + "; restart=" + restart);
            if (!File.Exists(package) || !Directory.Exists(target))
                throw new FileNotFoundException("Update package or installation directory not found.");
            if (!string.IsNullOrWhiteSpace(restart))
            {
                string targetRoot = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string restartFull = Path.GetFullPath(restart);
                if (!restartFull.StartsWith(targetRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Restart path is outside the installation directory.");
                restart = restartFull;
            }

            try
            {
                using Process process = Process.GetProcessById(pid);
                Log("Waiting for VYRON process " + pid + " to exit.");
                if (!process.HasExited && !process.WaitForExit(60000))
                    throw new TimeoutException("VYRON did not close within 60 seconds.");
            }
            catch (ArgumentException) { }

            string staging = Path.Combine(Path.GetTempPath(), "VYRON-staging-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            ValidateArchive(package, staging);
            ZipFile.ExtractToDirectory(package, staging);
            string currentUpdater = Path.GetFullPath(Environment.ProcessPath ?? "");
            foreach (string source in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(staging, source);
                string destination = Path.Combine(target, relative);
                // The updater cannot overwrite its own locked executable. It will be
                // replaced by the next installer/update cycle if its code changes.
                if (string.Equals(Path.GetFullPath(destination), currentUpdater, StringComparison.OrdinalIgnoreCase))
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                CopyWithRetry(source, destination);
            }

            string installedExe = Path.Combine(target, "VYRON.exe");
            string installedUpdater = Path.Combine(target, "VYRON.Updater.exe");
            if (!File.Exists(installedExe) || !File.Exists(installedUpdater))
                throw new IOException("Update completed without the required VYRON executables.");
            VerifyVersion(installedExe, expectedVersion);

            if (!string.IsNullOrWhiteSpace(restart) && File.Exists(restart))
                Process.Start(new ProcessStartInfo(restart) { UseShellExecute = true });
            Log("Update applied successfully.");
            TryDeleteDirectory(staging);
            TryDeleteFile(package);
            return 0;
        }
        catch (Exception ex)
        {
            Log("Update failed: " + ex);
            try { MessageBox.Show("VYRON no pudo aplicar la actualización.\r\n\r\n" + ex.Message +
                "\r\n\r\nLog: " + LogPath, "VYRON Updater", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            return 1;
        }
    }

    private static void CopyWithRetry(string source, string destination)
    {
        Exception? last = null;
        for (int attempt = 1; attempt <= 10; attempt++)
        {
            try
            {
                File.Copy(source, destination, true);
                return;
            }
            catch (Exception ex)
            {
                last = ex;
                Thread.Sleep(500);
            }
        }
        throw new IOException("Could not replace " + destination, last);
    }

    private static void ValidateArchive(string package, string staging)
    {
        string root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        using ZipArchive archive = ZipFile.OpenRead(package);
        if (archive.GetEntry("VYRON.exe") == null || archive.GetEntry("VYRON.Updater.exe") == null)
            throw new InvalidDataException("Update package is missing a required executable.");

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string destination = Path.GetFullPath(Path.Combine(staging, entry.FullName));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Update package contains an unsafe path: " + entry.FullName);
        }
    }

    private static void VerifyVersion(string installedExe, string expectedVersion)
    {
        string expectedText = expectedVersion?.Split('-', 2)[0] ?? "";
        if (!Version.TryParse(expectedText, out Version? expected) || expected == null) return;

        string actualText = FileVersionInfo.GetVersionInfo(installedExe).FileVersion ?? "";
        if (!Version.TryParse(actualText, out Version? actual) || actual == null ||
            actual.Major != expected.Major || actual.Minor != expected.Minor || actual.Build != expected.Build)
            throw new InvalidDataException($"Installed VYRON version {actualText} does not match expected {expectedText}.");
    }

    private static void Log(string message)
    {
        try { File.AppendAllText(LogPath, DateTime.Now.ToString("O") + " " + message + Environment.NewLine); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path); } catch { }
    }

    private static string Value(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
    }

    private static void RecoverLegacyArguments(ref string target, ref string restart)
    {
        const string restartMarker = "\" --restart ";
        int marker = target.IndexOf(restartMarker, StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
            target = target.Substring(0, marker).Trim().Trim('"');
        else
            target = target.Trim().Trim('"');

        // Older elevated launchers could merge --restart into --target. The
        // updater can safely restore the canonical executable inside target.
        if (string.IsNullOrWhiteSpace(restart) && Directory.Exists(target))
            restart = Path.Combine(target, "VYRON.exe");
    }
}
