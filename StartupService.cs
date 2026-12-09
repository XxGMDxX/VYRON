using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GPUControlLab
{
    internal sealed class StartupService
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "VYRON";

        public void Apply(bool enabled)
        {
            try
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (key == null) return;

                if (enabled)
                {
                    string executable = Application.ExecutablePath.Replace("\"", "\\\"");
                    key.SetValue(ValueName, "\"" + executable + "\"", RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
            catch
            {
                // Startup registration is optional and must not prevent VYRON from opening.
            }
        }
    }
}
