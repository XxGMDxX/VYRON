using System;
using System.Threading.Tasks;

namespace GPUControlLab
{
    // Keeps the blocking WMI/CPUID read outside MainForm and outside the UI thread.
    internal sealed class CpuIdentityController
    {
        private readonly Func<CpuIdentityInfo> _reader;
        private readonly object _sync = new object();
        private Task<CpuIdentityInfo> _loadTask;

        public CpuIdentityController()
        {
            var backend = new CpuIdentityBackend();
            _reader = backend.Read;
        }

        internal CpuIdentityController(Func<CpuIdentityInfo> reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public void LoadAsync(Action<CpuIdentityInfo> completed, Action<Exception> failed = null)
        {
            Task<CpuIdentityInfo> task;
            lock (_sync)
            {
                _loadTask ??= Task.Run(_reader);
                task = _loadTask;
            }

            task.ContinueWith(completedTask =>
            {
                if (completedTask.IsCanceled) return;
                if (completedTask.IsFaulted)
                {
                    failed?.Invoke(completedTask.Exception?.GetBaseException());
                    return;
                }
                completed?.Invoke(completedTask.Result);
            }, TaskScheduler.Default);
        }
    }
}
