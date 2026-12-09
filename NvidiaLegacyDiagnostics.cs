using System;

namespace GPUControlLab
{
    internal sealed class NvidiaLegacyProfile
    {
        public string Generation = "N/A";
        public string Architecture = "N/A";
        public string ReferenceSpecifications = "N/A";
        public string DriverSupport = "N/A";
        public string TelemetryNotes = "N/A";
        public bool IsKepler;

        public string ToText()
        {
            return $"Generation: {Generation}\r\n" +
                   $"Architecture: {Architecture}\r\n" +
                   $"Reference specifications: {ReferenceSpecifications}\r\n" +
                   $"Driver support: {DriverSupport}\r\n" +
                   $"Telemetry notes: {TelemetryNotes}";
        }
    }

    internal static class NvidiaLegacyDiagnostics
    {
        public static NvidiaLegacyProfile Analyze(string name, string driver)
        {
            var profile = new NvidiaLegacyProfile();
            string gpu = name ?? "";
            string version = driver ?? "";

            if (gpu.IndexOf("GTX 780", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                profile.IsKepler = true;
                profile.Generation = "Kepler (GeForce 700 series)";
                profile.Architecture = "GK110";
                profile.ReferenceSpecifications = "2304 CUDA cores; 863 MHz base; 900 MHz boost; 3 GB GDDR5; 384-bit; 6.0 Gbps";
                profile.DriverSupport = version.IndexOf("475.14", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "475.14 security-update branch for desktop Kepler; no new Game Ready features"
                    : "Desktop Kepler legacy branch; verify the installed driver against NVIDIA's supported list";
                profile.TelemetryNotes = "NVAPI tachometer is preferred for RPM; NVML/LHM may expose only a subset of temperature, power, fan and load sensors on Kepler.";
                return profile;
            }

            if (gpu.IndexOf("GTX 700", StringComparison.OrdinalIgnoreCase) >= 0 ||
                gpu.IndexOf("GTX 600", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                profile.IsKepler = true;
                profile.Generation = "Kepler family (model-specific)";
                profile.Architecture = "Kepler; exact GK code unavailable from the display name";
                profile.DriverSupport = "Legacy desktop Kepler branch; model and driver dependent";
                profile.TelemetryNotes = "Use NVAPI tachometer first, then NVML/LHM fallbacks; unsupported values remain unavailable.";
            }

            return profile;
        }
    }
}
