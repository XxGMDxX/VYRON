using System;
using System.Threading.Tasks;

namespace GPUControlLab
{
    // Keeps the blocking WMI/CPUID read outside MainForm and outside the UI thread.
    internal sealed class CpuIdentityController
    {
        private readonly CpuIdentityBackend _backend = new CpuIdentityBackend();

        public void LoadAsync(Action<CpuIdentityInfo> completed, Action<Exception> failed = null)
        {
            Task.Run(() => _backend.Read()).ContinueWith(task =>
            {
                if (task.IsCanceled) return;
                if (task.IsFaulted)
                {
                    failed?.Invoke(task.Exception?.GetBaseException());
                    return;
                }
                completed?.Invoke(task.Result);
            }, TaskScheduler.Default);
        }
    }
}
