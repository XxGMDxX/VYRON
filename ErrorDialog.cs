using System;
using System.Drawing;
using System.Windows.Forms;

namespace GPUControlLab
{
    internal static class ErrorDialog
    {
        public static void ShowError(Exception error, string title)
        {
            using var dialog = new Form
            {
                Text = title,
                StartPosition = FormStartPosition.CenterScreen,
                ClientSize = new Size(760, 460),
                MinimumSize = new Size(560, 320),
                ShowInTaskbar = true,
                TopMost = true
            };

            var text = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9F),
                Text = error?.ToString() ?? "Error desconocido."
            };

            var copy = new Button { Text = "Copiar error", AutoSize = true };
            copy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(text.Text);
                    copy.Text = "Copiado";
                }
                catch (Exception clipboardError)
                {
                    copy.Text = "No se pudo copiar";
                    text.AppendText(Environment.NewLine + Environment.NewLine + clipboardError);
                }
            };

            var close = new Button { Text = "Cerrar", AutoSize = true, DialogResult = DialogResult.OK };
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8)
            };
            buttons.Controls.Add(close);
            buttons.Controls.Add(copy);

            dialog.Controls.Add(text);
            dialog.Controls.Add(buttons);
            dialog.AcceptButton = close;
            dialog.ShowDialog();
        }
    }
}
