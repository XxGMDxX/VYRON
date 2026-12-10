using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace GPUControlLab
{
    internal sealed class UpdateInfo
    {
        public string Version;
        public string DownloadUrl;
        public string Digest;
        public bool Available;
    }

    internal sealed class UpdateService
    {
        private const string LatestReleaseUrl = "https://api.github.com/repos/XxGMDxX/VYRON/releases/latest";
        private const string AssetName = "VYRON-win-x64.zip";
        private static readonly HttpClient Client = CreateClient();

        public async Task<UpdateInfo> CheckLatestAsync()
        {
            using HttpResponseMessage response = await Client.GetAsync(LatestReleaseUrl).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            JsonElement root = document.RootElement;
            string tag = root.TryGetProperty("tag_name", out JsonElement tagElement) ? tagElement.GetString() : "";
            JsonElement assets = root.TryGetProperty("assets", out JsonElement assetElement) ? assetElement : default;
            JsonElement asset = assets.ValueKind == JsonValueKind.Array
                ? assets.EnumerateArray().FirstOrDefault(x => x.TryGetProperty("name", out JsonElement n) && n.GetString() == AssetName)
                : default;

            string version = tag.TrimStart('v', 'V');
            bool available = Version.TryParse(version, out Version remote) &&
                             remote > Assembly.GetExecutingAssembly().GetName().Version;
            return new UpdateInfo
            {
                Version = version,
                Available = available,
                DownloadUrl = asset.ValueKind == JsonValueKind.Object && asset.TryGetProperty("browser_download_url", out JsonElement url)
                    ? url.GetString() : "",
                Digest = asset.ValueKind == JsonValueKind.Object && asset.TryGetProperty("digest", out JsonElement digest)
                    ? digest.GetString() : ""
            };
        }

        public async Task<string> DownloadAndLaunchAsync(UpdateInfo update, int processId, string targetDirectory, string restartPath, IProgress<UpdateDownloadProgress> progress = null)
        {
            if (update == null || !update.Available || string.IsNullOrWhiteSpace(update.DownloadUrl))
                throw new InvalidOperationException("No hay un paquete de actualización disponible.");

            string package = Path.Combine(Path.GetTempPath(), "VYRON-update-" + update.Version + ".zip");
            Log("Starting download " + update.Version + " from " + update.DownloadUrl);
            using (HttpResponseMessage response = await Client.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? -1;
                await using Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                await using FileStream output = new FileStream(package, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 64, true);
                byte[] buffer = new byte[1024 * 64];
                long downloaded = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer, 0, read).ConfigureAwait(false);
                    downloaded += read;
                    progress?.Report(new UpdateDownloadProgress(downloaded, total));
                }
            }
            Log("Download complete: " + package);
            progress?.Report(new UpdateDownloadProgress(1, 1));
            VerifyDigest(package, update.Digest);
            Log("Digest verified.");

            // Launch the updater extracted from this package. Older installed
            // updaters cannot replace their own locked executable and hide errors.
            string updaterDirectory = Path.Combine(Path.GetTempPath(), "VYRON-updater-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(updaterDirectory);
            string updater = Path.Combine(updaterDirectory, "VYRON.Updater.exe");
            using (ZipArchive archive = ZipFile.OpenRead(package))
            {
                ZipArchiveEntry entry = archive.GetEntry("VYRON.Updater.exe")
                    ?? throw new InvalidDataException("El paquete no contiene VYRON.Updater.exe.");
                entry.ExtractToFile(updater, true);
            }
            if (!File.Exists(updater)) throw new FileNotFoundException("No se encontró VYRON.Updater.exe.", updater);
            Process.Start(new ProcessStartInfo
            {
                FileName = updater,
                Arguments = $"--pid {processId} --package \"{package}\" --target \"{targetDirectory}\" --restart \"{restartPath}\"",
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            });
            Log("Temporary updater launched: " + updater);
            return package;
        }

        private static void Log(string message)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "VYRON-update.log"), DateTime.Now.ToString("O") + " " + message + Environment.NewLine); } catch { }
        }

        private static void VerifyDigest(string path, string digest)
        {
            if (string.IsNullOrWhiteSpace(digest))
                throw new InvalidDataException("La release no contiene digest SHA-256.");
            string expected = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest.Substring(7) : digest;
            using FileStream stream = File.OpenRead(path);
            string actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El digest SHA-256 de la actualización no coincide.");
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("VYRON-Updater/1.0");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }
    }

    internal readonly struct UpdateDownloadProgress
    {
        public readonly long Downloaded;
        public readonly long Total;

        public UpdateDownloadProgress(long downloaded, long total)
        {
            Downloaded = downloaded;
            Total = total;
        }
    }
}
