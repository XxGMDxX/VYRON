using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GPUControlLab
{
    internal sealed class OemEcLabForm : Form
    {
        private readonly BoardInfoBackend _board;
        private readonly OemEcProbeBackend _oem;
        private readonly AcpiEcBackend _ec;

        private readonly Button _probeOem = new Button();
        private readonly Button _readEc = new Button();
        private readonly Button _captureBase = new Button();
        private readonly Button _compare = new Button();
        private readonly Button _export = new Button();
        private readonly Label _status = new Label();
        private readonly TextBox _summary = CreateOutputBox();
        private readonly TextBox _oemRaw = CreateOutputBox();
        private readonly TextBox _ecRaw = CreateOutputBox();
        private readonly TextBox _diff = CreateOutputBox();

        private OemProbeReport _lastReport;
        private byte[] _lastEc;
        private byte[] _baseline;
        private string _lastEcMessage = "EC no leído todavía.";
        private bool _busy;

        public OemEcLabForm(BoardInfoBackend board, OemEcProbeBackend oem, AcpiEcBackend ec)
        {
            _board = board;
            _oem = oem;
            _ec = ec;

            Text = "VYRON OEM / EC Lab · 1.0";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1080, 720);
            MinimumSize = new Size(860, 600);
            Font = new Font("Segoe UI", 9.5F);

            BuildUi();
            RefreshIntro();
        }

        private static TextBox CreateOutputBox() => new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font("Consolas", 9F),
            BackColor = SystemColors.Window
        };

        private void BuildUi()
        {
            var top = new Panel { Dock = DockStyle.Top, Height = 112, Padding = new Padding(12, 10, 12, 8) };
            var title = new Label
            {
                Text = "OEM / Embedded Controller Lab",
                Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(12, 8)
            };
            top.Controls.Add(title);

            var actions = new FlowLayoutPanel
            {
                Location = new Point(12, 43),
                Size = new Size(930, 40),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            _probeOem.Text = "Sondear OEM / WMI";
            _probeOem.Width = 160;
            _probeOem.Height = 34;
            _probeOem.Click += async delegate { await RunOemProbeAsync(); };

            _readEc.Text = "Leer EC 00–FF";
            _readEc.Width = 135;
            _readEc.Height = 34;
            _readEc.Click += async delegate { await ReadEcAsync(); };

            _captureBase.Text = "Capturar base EC";
            _captureBase.Width = 145;
            _captureBase.Height = 34;
            _captureBase.Click += async delegate { await CaptureBaselineAsync(); };

            _compare.Text = "Comparar / Diff";
            _compare.Width = 130;
            _compare.Height = 34;
            _compare.Click += async delegate { await CompareAsync(); };

            _export.Text = "Exportar reporte";
            _export.Width = 140;
            _export.Height = 34;
            _export.Click += delegate { ExportReport(); };

            actions.Controls.Add(_probeOem);
            actions.Controls.Add(_readEc);
            actions.Controls.Add(_captureBase);
            actions.Controls.Add(_compare);
            actions.Controls.Add(_export);
            top.Controls.Add(actions);

            _status.AutoSize = false;
            _status.Location = new Point(12, 86);
            _status.Size = new Size(1035, 20);
            _status.ForeColor = SystemColors.GrayText;
            _status.Text = "Listo.";
            top.Controls.Add(_status);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var summaryPage = new TabPage("Resumen") { Padding = new Padding(8) };
            var wmiPage = new TabPage("OEM / WMI RAW") { Padding = new Padding(8) };
            var ecPage = new TabPage("EC RAW") { Padding = new Padding(8) };
            var diffPage = new TabPage("EC Diff") { Padding = new Padding(8) };
            summaryPage.Controls.Add(_summary);
            wmiPage.Controls.Add(_oemRaw);
            ecPage.Controls.Add(_ecRaw);
            diffPage.Controls.Add(_diff);
            tabs.TabPages.Add(summaryPage);
            tabs.TabPages.Add(wmiPage);
            tabs.TabPages.Add(ecPage);
            tabs.TabPages.Add(diffPage);

            Controls.Add(tabs);
            Controls.Add(top);
        }

        private void RefreshIntro()
        {
            _board.Refresh();
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON OEM / EC LAB · 1.0 ===");
            sb.AppendLine($"Board: {_board.BaseBoardManufacturer} {_board.BaseBoardProduct}".Trim());
            sb.AppendLine($"System: {_board.SystemManufacturer} {_board.SystemProductName}".Trim());
            sb.AppendLine($"BIOS: {_board.BiosVendor} {_board.BiosVersion}".Trim());
            sb.AppendLine();
            sb.AppendLine("Objetivo de E1:");
            sb.AppendLine("  1) descubrir sensores/interfaces OEM HP, Dell y Acer por WMI sin escribir nada;");
            sb.AppendLine("  2) capturar el espacio EC 00–FF para modelos sin interfaz OEM conocida;");
            sb.AppendLine("  3) comparar snapshots y exportar un reporte para crear perfiles/recetas sin recompilar.");
            sb.AppendLine();
            sb.AppendLine(_ec.StatusText());
            sb.AppendLine("IMPORTANTE: 'Leer EC 00–FF' es una operación experimental de bajo nivel y solo se ejecuta al pulsar el botón. E1 no realiza escrituras EC desde esta ventana.");
            _summary.Text = sb.ToString();
            _oemRaw.Text = "Pulsa 'Sondear OEM / WMI'.";
            _ecRaw.Text = "Pulsa 'Leer EC 00–FF'.";
            _diff.Text = "Captura una base y luego pulsa 'Comparar / Diff'.";
        }

        private async Task RunOemProbeAsync()
        {
            if (_busy) return;
            SetBusy(true, "Sondeando namespaces OEM/WMI...");
            try
            {
                OemProbeReport report = await Task.Run(() => _oem.Probe(_board));
                _lastReport = report;
                _summary.Text = report.ToSummaryText() + Environment.NewLine + _ec.StatusText();
                _oemRaw.Text = report.ToRawText();
                _status.Text = $"OEM/WMI listo · {report.DetectedVendor} · {report.Sensors.Count} sensor/observation row(s) · {report.Sources.Count} source(s).";
            }
            catch (Exception ex)
            {
                _status.Text = "OEM/WMI error: " + ex.GetBaseException().Message;
                _oemRaw.Text = ex.ToString();
            }
            finally { SetBusy(false, _status.Text); }
        }

        private async Task<bool> ReadEcAsync()
        {
            if (_busy) return false;
            SetBusy(true, "Leyendo EC 00–FF... la ventana seguirá respondiendo aunque algún byte tarde.");
            try
            {
                var result = await Task.Run(() =>
                {
                    bool ok = _ec.Snapshot(out byte[] data, out string message);
                    return (Ok: ok, Data: data, Message: message);
                });
                _lastEc = result.Data;
                _lastEcMessage = result.Message;
                _ecRaw.Text = result.Data == null
                    ? _ec.StatusText() + Environment.NewLine + result.Message
                    : FormatEcHex(result.Data, "EC CURRENT SNAPSHOT") + Environment.NewLine + result.Message;
                _status.Text = (result.Ok ? "EC snapshot listo · " : "EC snapshot incompleto/no disponible · ") + result.Message;
                return result.Ok && result.Data != null;
            }
            catch (Exception ex)
            {
                _status.Text = "EC error: " + ex.GetBaseException().Message;
                _ecRaw.Text = ex.ToString();
                return false;
            }
            finally { SetBusy(false, _status.Text); }
        }

        private async Task CaptureBaselineAsync()
        {
            if (_busy) return;
            bool ok = await ReadEcAsync();
            if (!ok || _lastEc == null) return;
            _baseline = (byte[])_lastEc.Clone();
            _diff.Text = "Baseline EC capturada a las " + DateTime.Now.ToString("HH:mm:ss") + ".\r\n\r\n" +
                         "Cambia una condición física/control (por ejemplo velocidad del ventilador desde BIOS/OEM) y pulsa Comparar / Diff.";
            _status.Text = "Baseline EC capturada (256 bytes).";
        }

        private async Task CompareAsync()
        {
            if (_baseline == null)
            {
                MessageBox.Show("Primero pulsa 'Capturar base EC'.", "OEM / EC Lab");
                return;
            }
            bool ok = await ReadEcAsync();
            if (!ok || _lastEc == null) return;
            _diff.Text = BuildDiff(_baseline, _lastEc);
            int changes = CountChanges(_baseline, _lastEc);
            _status.Text = $"EC Diff listo · {changes} registro(s) cambiaron.";
        }

        private void ExportReport()
        {
            try
            {
                _board.Refresh();
                using var dialog = new SaveFileDialog
                {
                    Filter = "VYRON OEM/EC report (*.json)|*.json|JSON (*.json)|*.json|All files (*.*)|*.*",
                    FileName = $"VYRON_OEM_EC_{SanitizeFilePart(_board.SystemManufacturer)}_{SanitizeFilePart(_board.SystemProductName)}_{DateTime.Now:yyyyMMdd_HHmmss}.json",
                    Title = "Exportar VYRON OEM / EC report"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                var export = new OemEcLabExport
                {
                    SchemaVersion = 1,
                    GeneratedAt = DateTime.Now,
                    Board = new OemEcBoardExport
                    {
                        Manufacturer = _board.BaseBoardManufacturer,
                        Product = _board.BaseBoardProduct,
                        Version = _board.BaseBoardVersion,
                        SystemManufacturer = _board.SystemManufacturer,
                        SystemProduct = _board.SystemProductName,
                        BiosVendor = _board.BiosVendor,
                        BiosVersion = _board.BiosVersion
                    },
                    OemProbe = _lastReport,
                    Ec = new OemEcRawExport
                    {
                        ModuleLoaded = _ec.ModuleLoaded,
                        Message = _lastEcMessage,
                        CurrentHex = _lastEc == null ? "" : ToCompactHex(_lastEc),
                        BaselineHex = _baseline == null ? "" : ToCompactHex(_baseline),
                        ChangedRegisters = _baseline != null && _lastEc != null ? BuildChangedRegisterExports(_baseline, _lastEc) : new List<OemEcChangedRegister>()
                    }
                };

                string json = JsonSerializer.Serialize(export, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(dialog.FileName, json, new UTF8Encoding(false));
                _status.Text = "Reporte exportado: " + dialog.FileName;
                MessageBox.Show("Reporte OEM/EC guardado en:\r\n" + dialog.FileName, "VYRON OEM / EC Lab");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.GetBaseException().Message, "Error exportando OEM / EC report");
            }
        }

        private void SetBusy(bool busy, string text)
        {
            _busy = busy;
            _probeOem.Enabled = !busy;
            _readEc.Enabled = !busy;
            _captureBase.Enabled = !busy;
            _compare.Enabled = !busy;
            _export.Enabled = !busy;
            if (!string.IsNullOrWhiteSpace(text)) _status.Text = text;
            UseWaitCursor = busy;
        }

        private static string FormatEcHex(byte[] data, string title)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== " + title + " ===");
            sb.Append("     ");
            for (int c = 0; c < 16; c++) sb.Append($" {c:X2}");
            sb.AppendLine();
            for (int row = 0; row < 16; row++)
            {
                sb.Append($"{row:X1}0: ");
                for (int col = 0; col < 16; col++) sb.Append($" {data[row * 16 + col]:X2}");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private static string BuildDiff(byte[] before, byte[] now)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON EC BASELINE DIFF ===");
            sb.AppendLine("Reg  | Before | Now | Delta");
            int changes = 0;
            for (int i = 0; i < Math.Min(before.Length, now.Length); i++)
            {
                if (before[i] == now[i]) continue;
                changes++;
                int delta = now[i] - before[i];
                sb.AppendLine($"0x{i:X2} | 0x{before[i]:X2}   | 0x{now[i]:X2} | {delta.ToString("+0;-0;0", CultureInfo.InvariantCulture)}");
            }
            if (changes == 0) sb.AppendLine("No hubo cambios entre snapshots.");
            sb.AppendLine();
            sb.AppendLine("Changed registers: " + changes);
            sb.AppendLine("Nota: un cambio correlacionado NO prueba todavía que el registro sea seguro de escribir; primero se valida con varias capturas/modelos.");
            return sb.ToString();
        }

        private static int CountChanges(byte[] before, byte[] now)
        {
            int changes = 0;
            for (int i = 0; i < Math.Min(before.Length, now.Length); i++) if (before[i] != now[i]) changes++;
            return changes;
        }

        private static List<OemEcChangedRegister> BuildChangedRegisterExports(byte[] before, byte[] now)
        {
            var result = new List<OemEcChangedRegister>();
            for (int i = 0; i < Math.Min(before.Length, now.Length); i++)
            {
                if (before[i] == now[i]) continue;
                result.Add(new OemEcChangedRegister
                {
                    Register = $"0x{i:X2}",
                    Before = $"0x{before[i]:X2}",
                    Now = $"0x{now[i]:X2}",
                    Delta = now[i] - before[i]
                });
            }
            return result;
        }

        private static string ToCompactHex(byte[] data) => string.Join(" ", data.Select(v => v.ToString("X2", CultureInfo.InvariantCulture)));

        private static string SanitizeFilePart(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "--") return "Unknown";
            var sb = new StringBuilder();
            foreach (char c in value)
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            string result = sb.ToString().Trim('_');
            return result.Length > 36 ? result.Substring(0, 36) : result;
        }
    }

    internal sealed class OemEcLabExport
    {
        public int SchemaVersion { get; set; }
        public DateTime GeneratedAt { get; set; }
        public OemEcBoardExport Board { get; set; }
        public OemProbeReport OemProbe { get; set; }
        public OemEcRawExport Ec { get; set; }
    }

    internal sealed class OemEcBoardExport
    {
        public string Manufacturer { get; set; } = "";
        public string Product { get; set; } = "";
        public string Version { get; set; } = "";
        public string SystemManufacturer { get; set; } = "";
        public string SystemProduct { get; set; } = "";
        public string BiosVendor { get; set; } = "";
        public string BiosVersion { get; set; } = "";
    }

    internal sealed class OemEcRawExport
    {
        public bool ModuleLoaded { get; set; }
        public string Message { get; set; } = "";
        public string CurrentHex { get; set; } = "";
        public string BaselineHex { get; set; } = "";
        public List<OemEcChangedRegister> ChangedRegisters { get; set; } = new List<OemEcChangedRegister>();
    }

    internal sealed class OemEcChangedRegister
    {
        public string Register { get; set; } = "";
        public string Before { get; set; } = "";
        public string Now { get; set; } = "";
        public int Delta { get; set; }
    }
}
