using System;
using System.Text;

namespace GPUControlLab.Core
{
    internal static class HardwareIdentity
    {
        public static HardwareVendor DetectVendor(string text)
        {
            text ??= "";
            if (text.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Quadro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("GTX", StringComparison.OrdinalIgnoreCase) >= 0)
                return HardwareVendor.Nvidia;

            if (text.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0)
                return HardwareVendor.Amd;

            if (text.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0)
                return HardwareVendor.Intel;

            return HardwareVendor.Unknown;
        }

        public static string LogicalKey(HardwareDeviceKind kind, HardwareVendor vendor, string name, int ordinal)
        {
            string normalized = Normalize(name);
            return $"{kind.ToString().ToLowerInvariant()}:{vendor.ToString().ToLowerInvariant()}:{normalized}:{ordinal}";
        }

        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "unknown";

            var sb = new StringBuilder(text.Length);
            bool lastDash = false;
            foreach (char ch in text.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                    lastDash = false;
                }
                else if (!lastDash)
                {
                    sb.Append('-');
                    lastDash = true;
                }
            }

            return sb.ToString().Trim('-');
        }
    }
}
