using System;
using System.Drawing;
using System.Windows.Forms;

namespace GPUControlLab
{
    internal sealed class UpdateProgressForm : Form
    {
        private readonly Label _status = new Label();
        private readonly ProgressBar _progress = new ProgressBar();

        public UpdateProgressForm(string version)
        {
            Text = "VYRON - Actualizando";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(430, 125);
            Padding = new Padding(18);

            Controls.Add(new Label
            {
                Text = "Descargando VYRON " + version,
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 10F),
                Location = new Point(18, 16)
            });
            _status.AutoSize = false;
            _status.Size = new Size(390, 24);
            _status.Location = new Point(18, 45);
            _status.Text = "Preparando descarga...";
            Controls.Add(_status);

            _progress.Size = new Size(390, 22);
            _progress.Location = new Point(18, 78);
            _progress.Style = ProgressBarStyle.Marquee;
            _progress.MarqueeAnimationSpeed = 25;
            Controls.Add(_progress);
        }

        public void Report(UpdateDownloadProgress value)
        {
            if (IsDisposed) return;
            if (value.Total > 0)
            {
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.Value = (int)Math.Clamp(value.Downloaded * 100L / value.Total, 0, 100);
                _status.Text = $"{FormatBytes(value.Downloaded)} de {FormatBytes(value.Total)} ({_progress.Value} %)";
            }
            else
            {
                _progress.Style = ProgressBarStyle.Marquee;
                _status.Text = "Descargando... " + FormatBytes(value.Downloaded);
            }
        }

        private static string FormatBytes(long value)
        {
            if (value >= 1024L * 1024L) return (value / 1024D / 1024D).ToString("0.0") + " MB";
            return (value / 1024D).ToString("0") + " KB";
        }
    }
}
