using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GPUControlLab
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();
            // Zero-setup bootstrap. The app already requests Administrator in app.manifest,
            // so local dependency status is available without any network bootstrap.
            // Failure is non-fatal: VYRON continues with the backends that are available.
            DependencyManager.Shared.EnsureCoreDependencies();

            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                ErrorDialog.ShowError(e.Exception, "VYRON - UI error");
            };

            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
            };

            TaskScheduler.UnobservedTaskException += delegate(object sender, UnobservedTaskExceptionEventArgs e)
            {
                e.SetObserved();
            };

            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                ErrorDialog.ShowError(ex, "VYRON - Fatal error");
            }
        }
    }
}
