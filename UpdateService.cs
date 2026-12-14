using System;
using System.Diagnostics;
using System.Globalization;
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
        public string ReleaseName;
        public string ReleaseNotes;
        public string PublishedAt;
        public bool IsPrerelease;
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
            string tag = root.TryGetProperty("tag_name", out JsonElement tagElement) ? tagElement.GetString() ?? "" : "";
            string releaseName = root.TryGetProperty("name", out JsonElement nameElement) ? nameElement.GetString() ?? "" : "";
            string releaseNotes = root.TryGetProperty("body", out JsonElement bodyElement) ? bodyElement.GetString() ?? "" : "";
            string publishedAt = root.TryGetProperty("published_at", out JsonElement publishedElement) ? publishedElement.GetString() ?? "" : "";
            bool prerelease = root.TryGetProperty("prerelease", out JsonElement prereleaseElement) && prereleaseElement.ValueKind == JsonValueKind.True;
            bool draft = root.TryGetProperty("draft", out JsonElement draftElement) && draftElement.ValueKind == JsonValueKind.True;
            JsonElement assets = root.TryGetProperty("assets", out JsonElement assetElement) ? assetElement : default;
            JsonElement asset = assets.ValueKind == JsonValueKind.Array
                ? assets.EnumerateArray().FirstOrDefault(x => x.TryGetProperty("name", out JsonElement n) && (n.GetString() ?? "") == AssetName)
                : default;

            string version = tag.TrimStart('v', 'V');
            string numericVersion = version.Split('-', 2)[0];
            bool validVersion = Version.TryParse(numericVersion, out Version remote);
            string downloadUrl = asset.ValueKind == JsonValueKind.Object && asset.TryGetProperty("browser_download_url", out JsonElement url)
                ? url.GetString() ?? "" : "";
            string digest = asset.ValueKind == JsonValueKind.Object && asset.TryGetProperty("digest", out JsonElement digestElement)
                ? digestElement.GetString() ?? "" : "";
            bool available = validVersion && !draft && !prerelease &&
                             remote > Assembly.GetExecutingAssembly().GetName().Version &&
                             IsAllowedDownloadUri(downloadUrl) && IsValidSha256Digest(digest, out _);
            return new UpdateInfo
            {
                Version = version,
                ReleaseName = releaseName,
                ReleaseNotes = releaseNotes,
                PublishedAt = publishedAt,
                IsPrerelease = prerelease,
                Available = available,
                DownloadUrl = downloadUrl,
                Digest = digest
            };
        }

        public async Task<string> DownloadAndLaunchAsync(UpdateInfo update, int processId, string targetDirectory, string restartPath, IProgress<UpdateDownloadProgress> progress = null)
        {
            if (update == null || !update.Available || !IsAllowedDownloadUri(update.DownloadUrl) ||
                !IsValidSha256Digest(update.Digest, out _))
                throw new InvalidOperationException("No hay un paquete de actualización disponible.");

            string targetFull = Path.GetFullPath(targetDirectory ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (targetFull.Length == 2 && targetFull[1] == ':') targetFull += Path.DirectorySeparatorChar;
            string restartFull = Path.GetFullPath(restartPath ?? "");
            if (!Directory.Exists(targetFull))
                throw new DirectoryNotFoundException("La carpeta de instalaciÃ³n no existe: " + targetFull);

            string package = Path.Combine(Path.GetTempPath(), "VYRON-update-" + Guid.NewGuid().ToString("N") + ".zip");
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
                if (total >= 0 && downloaded != total)
                    throw new EndOfStreamException("La descarga de la actualización quedó incompleta.");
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
                if (archive.GetEntry("VYRON.exe") == null)
                    throw new InvalidDataException("El paquete no contiene VYRON.exe.");
                entry.ExtractToFile(updater, true);
            }
            if (!File.Exists(updater)) throw new FileNotFoundException("No se encontró VYRON.Updater.exe.", updater);
            if (!File.Exists(package))
                throw new FileNotFoundException("El paquete descargado ya no existe.", package);
            if (!File.Exists(restartFull))
                throw new FileNotFoundException("El ejecutable de reinicio no existe.", restartFull);

            Log("Launching updater with package=" + package + "; target=" + targetFull + "; restart=" + restartFull);
            var startInfo = new ProcessStartInfo
            {
                FileName = updater,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            };
            startInfo.Arguments = string.Join(" ", new[]
            {
                "--pid", processId.ToString(CultureInfo.InvariantCulture),
                "--package", package,
                "--target", targetFull,
                "--restart", restartFull,
                "--expected-version", update.Version
            }.Select(QuoteWindowsArgument));
            Process.Start(startInfo);
            Log("Temporary updater launched: " + updater);
            return package;
        }

        private static void Log(string message)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "VYRON-update.log"), DateTime.Now.ToString("O") + " " + message + Environment.NewLine); } catch { }
        }

        private static void VerifyDigest(string path, string digest)
        {
            if (!IsValidSha256Digest(digest, out string expected))
                throw new InvalidDataException("La release no contiene digest SHA-256.");
            using FileStream stream = File.OpenRead(path);
            string actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El digest SHA-256 de la actualización no coincide.");
        }

        internal static bool IsValidSha256Digest(string digest, out string normalized)
        {
            normalized = digest?.Trim() ?? "";
            if (normalized.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring(7);
            return normalized.Length == 64 && normalized.All(Uri.IsHexDigit);
        }

        internal static bool IsAllowedDownloadUri(string value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out Uri uri) &&
                   uri.Scheme == Uri.UriSchemeHttps &&
                   string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
                   string.IsNullOrWhiteSpace(uri.UserInfo);
        }

        internal static string QuoteWindowsArgument(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";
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
