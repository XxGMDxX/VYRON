using System.Diagnostics;
using System.IO.Compression;

namespace VYRON.Updater;

internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            string package = Value(args, "--package");
            string target = Value(args, "--target");
            string restart = Value(args, "--restart");
            int pid = int.Parse(Value(args, "--pid"));
            if (!File.Exists(package) || !Directory.Exists(target)) return 2;

            try
            {
                using Process process = Process.GetProcessById(pid);
                if (!process.HasExited) process.WaitForExit(30000);
            }
            catch (ArgumentException) { }

            string staging = Path.Combine(Path.GetTempPath(), "VYRON-staging-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            ZipFile.ExtractToDirectory(package, staging);
            foreach (string source in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(staging, source);
                string destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination, true);
            }

            if (!string.IsNullOrWhiteSpace(restart) && File.Exists(restart))
                Process.Start(new ProcessStartInfo(restart) { UseShellExecute = true });
            return 0;
        }
        catch { return 1; }
    }

    private static string Value(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
    }
}
