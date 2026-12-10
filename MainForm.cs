using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using GPUControlLab.Backends;
using GPUControlLab.Core;

namespace GPUControlLab
{
    public sealed class MainForm : Form
    {
        private readonly NvmlNative _nvml = new NvmlNative();
        private readonly NvapiDirect _nvapi = new NvapiDirect();
        private readonly AmdAdlNative _amdAdl = new AmdAdlNative();
        private readonly AmdAdlxNative _amdAdlx = new AmdAdlxNative();
        private readonly MotherboardPawnBackend _motherboard = new MotherboardPawnBackend();
        private readonly SuperIoProbeBackend _superIo;
        private readonly FintekReadProbeBackend _fintekProbe;
        private readonly AuraSmbusBackend _auraSandbox;
        private readonly AcpiEcBackend _acpiEc;
        private readonly OemEcProbeBackend _oemEc;
        private readonly HardwareSandboxEngine _sandbox;
        private readonly DellSmmFanBackend _dellSmm = new DellSmmFanBackend();
        private readonly BoardInfoBackend _boardInfo = new BoardInfoBackend();
        private readonly PciExpressBackend _pcie = new PciExpressBackend();
        private readonly UnifiedFanManager _fanManager = new UnifiedFanManager();
        private readonly SystemTelemetryBackend _systemTelemetry = new SystemTelemetryBackend();
        private readonly CpuIdentityController _cpuIdentity = new CpuIdentityController();
        private readonly StartupService _startupService = new StartupService();
        private readonly UpdateService _updateService = new UpdateService();
        private readonly HardwareInventory _hardwareInventory = new HardwareInventory();
        private readonly PlatformDeviceInventory _platformDeviceInventory = new PlatformDeviceInventory();
        private readonly System.Windows.Forms.Timer _fanCurveTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly System.Windows.Forms.Timer _pcieLiveTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly NotifyIcon _trayIcon = new NotifyIcon();
        private readonly ContextMenuStrip _trayMenu = new ContextMenuStrip();
        private readonly ToolTip _telemetryTips = new ToolTip();
        private int _trayThermalBand = -1;

        private IntPtr _nvmlDevice;
        private int _gpuIndex;

        private readonly ComboBox _gpuSelector = new ComboBox();

        private readonly Label _name = new Label();
        private readonly Label _driver = new Label();
        private readonly Label _vbios = new Label();
        private readonly Label _gpuPcieCurrent = new Label();
        private readonly Label _gpuPcieMax = new Label();
        private readonly ListView _gpuDetails = new ListView();
        private readonly ListView _cpuIdentityList = new ListView();
        private readonly ListView _cpuDetailsList = new ListView();
        private string _cpuDetailsSignature = "";
        private CpuIdentityInfo _cpuIdentityCache = new CpuIdentityInfo();
        private float? _cpuMaxObserved;
        private readonly Label _temp = V();
        private readonly Label _core = V();
        private readonly Label _mem = V();
        private readonly Label _load = V();
        private readonly Label _memLoad = V();
        private readonly Label _power = V();
        private readonly Label _vram = new Label();
        private readonly Label _fan = new Label();
        private readonly Label _cpuTemperature = V();
        private readonly Label _cpuPackageTemperature = V();
        private readonly Label _cpuClock = V();
        private readonly Label _cpuEffectiveClock = V();
        private readonly Label _cpuUsage = V();
        private readonly Label _cpuPower = V();
        private readonly Label _cpuVoltage = V();
        private readonly Label _cpuMaxTemperature = V();
        private readonly Label _cpuName = new Label();
        private readonly Label _cpuArchitecture = new Label();
        private readonly Label _cpuCoresThreads = new Label();
        private readonly Label _cpuSocket = new Label();
        private readonly Label _cpuFrequency = new Label();
        private readonly Label _cpuCacheL3 = new Label();
        private readonly Label _fanPwm = new Label();

        private readonly ComboBox _fanBackend = new ComboBox();
        private readonly NumericUpDown _fanIndex = new NumericUpDown();
        private readonly TrackBar _fanSlider = new TrackBar();
        private readonly Label _fanPct = new Label();
        private readonly Label _fanState = new Label();

        private readonly NumericUpDown _coreOffset = new NumericUpDown();
        private readonly NumericUpDown _memOffset = new NumericUpDown();
        private readonly Label _clockInfo = new Label();

        private readonly ComboBox _clDevice = new ComboBox();
        private readonly NumericUpDown _stressSeconds = new NumericUpDown();
        private readonly NumericUpDown _stressBuffer = new NumericUpDown();
        private readonly NumericUpDown _stressRounds = new NumericUpDown();
        private readonly NumericUpDown _stressTempLimit = new NumericUpDown();
        private readonly Label _stressStatus = new Label();

        private readonly TextBox _diagLog = new TextBox();
        private readonly TextBox _consoleOut = new TextBox();
        private readonly TextBox _consoleIn = new TextBox();

        private readonly ComboBox _mbControl = new ComboBox();
        private readonly TrackBar _mbSlider = new TrackBar();
        private readonly Label _mbPct = new Label();
        private readonly TextBox _mbStatus = new TextBox();
        private readonly TextBox _mbInfo = new TextBox();
        private readonly ListView _pcieList = new ListView();
        private readonly Label _pcieSummary = new Label();
        private readonly Button _pcieInternalToggle = new Button();
        private bool _pcieShowInternal = false;
        private readonly ListView _superIoList = new ListView();
        private readonly TextBox _superIoDetails = new TextBox();
        private readonly Label _superIoSummary = new Label();
        private bool _superIoRawView = false;
        private readonly TextBox _fintekProbeText = new TextBox();
        private readonly System.Windows.Forms.Timer _fintekLiveTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly FlowLayoutPanel _sandboxChannelPanel = new FlowLayoutPanel();
        private readonly Panel _sandboxRecipePanel = new Panel();
        private readonly FlowLayoutPanel _sandboxRawPanel = new FlowLayoutPanel();
        private readonly System.Collections.Generic.List<Button> _sandboxRecipeActionButtons = new System.Collections.Generic.List<Button>();
        private readonly Label _sandboxRecipeLabel = new Label();
        private readonly NumericUpDown _sandboxRegAddress = new NumericUpDown();
        private readonly NumericUpDown _sandboxRegValue = new NumericUpDown();
        private readonly Button _sandboxRawWriteButton = new Button();
        private readonly System.Collections.Generic.List<SandboxChannelUi> _sandboxChannelUi = new System.Collections.Generic.List<SandboxChannelUi>();
        private readonly System.Collections.Generic.List<SandboxRgbUi> _sandboxRgbUi = new System.Collections.Generic.List<SandboxRgbUi>();
        private string _sandboxView = "summary";

        private readonly DoubleBufferedFlowLayoutPanel _fanCards = new DoubleBufferedFlowLayoutPanel();
        private readonly DoubleBufferedFlowLayoutPanel _fanTelemetry = new DoubleBufferedFlowLayoutPanel();
        private readonly FanCurveEditor _curveEditor = new FanCurveEditor();
        private readonly ComboBox _curveFanSelect = new ComboBox();
        private readonly ComboBox _curveSensorSelect = new ComboBox();
        private readonly ComboBox _curveProfileSelect = new ComboBox();
        private readonly ListView _curvePointsList = new ListView();
        private readonly Label _curveSavedValue = new Label();
        private readonly Label _curveSourceValue = new Label();
        private readonly CheckBox _curveFailsafe = new CheckBox();
        private readonly CheckBox _darkModeToggle = new CheckBox();
        private bool _darkMode;
        private bool _startMinimized;
        private bool _startWithWindows;

        private sealed class CurvePointPreference
        {
            public int Temperature { get; set; }
            public int Percent { get; set; }
        }

        private sealed class FanPreference
        {
            public string Key { get; set; }
            public int Mode { get; set; }
            public int ManualPercent { get; set; }
            public System.Collections.Generic.List<CurvePointPreference> Curve { get; set; }
            public string TemperatureSource { get; set; }
        }

        private sealed class TemperatureSourceOption
        {
            public string Key;
            public string Name;
            public override string ToString() => Name;
        }

        private sealed class AppPreferences
        {
            public int SchemaVersion { get; set; } = 2;
            public bool DarkMode { get; set; }
            public bool StartMinimized { get; set; }
            public bool StartWithWindows { get; set; }
            public System.Collections.Generic.List<FanPreference> Fans { get; set; } = new System.Collections.Generic.List<FanPreference>();
        }

        private const int CurrentPreferencesSchema = 2;
        private AppPreferences _preferencesCache;

        private readonly ListView _capabilityList = new ListView();
        private readonly TextBox _capabilityDetails = new TextBox();
        private readonly Label _capabilitySummary = new Label();

        private sealed class SandboxChannelUi
        {
            public GroupBox Box;
            public Label Rpm;
            public Label Duty;
            public Label Mode;
            public TrackBar Slider;
            public Label Percent;
            public Button Apply;
        }

        private sealed class SandboxRgbUi
        {
            public GroupBox Box;
            public Label Device;
            public Label State;
            public ComboBox Mode;
            public Button Color;
            public Button Apply;
            public Button Read;
            public System.Drawing.Color SelectedColor = System.Drawing.Color.Red;
        }

        private sealed class FanCardUi
        {
            public Panel Card;
            public Label Rpm;
            public Label State;
            public ComboBox Mode;
            public TrackBar Slider;
            public Label Percent;
            public Button EditCurve;
        }

        private sealed class TelemetryCardUi
        {
            public Panel Card;
            public Label Name;
            public Label Temperature;
            public Label Clock;
        }

        private readonly System.Collections.Generic.Dictionary<string, FanCardUi> _fanCardUi =
            new System.Collections.Generic.Dictionary<string, FanCardUi>();
        private readonly System.Collections.Generic.Dictionary<string, TelemetryCardUi> _telemetryCardUi =
            new System.Collections.Generic.Dictionary<string, TelemetryCardUi>();
        private string _telemetrySignature = "";

        public MainForm()
        {
            _superIo = new SuperIoProbeBackend(_motherboard);
            _fintekProbe = new FintekReadProbeBackend(_motherboard);
            _auraSandbox = new AuraSmbusBackend();
            _acpiEc = new AcpiEcBackend();
            _oemEc = new OemEcProbeBackend();
            _sandbox = new HardwareSandboxEngine(_fintekProbe, _auraSandbox, _acpiEc, _boardInfo);
            Text = "VYRON - GPU / CPU Control";
            Icon = CreateTrayIcon(null);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ConfigureResponsiveWindow();
            Font = new Font("Segoe UI", 9.5F);

            Build();
            ConfigureTelemetryTooltips();
            LoadPreferences();
            ApplyTheme();
            InitializeTrayIcon();
            Load += OnLoad;
            FormClosing += OnClosing;
            _timer.Tick += delegate { RefreshLive(); };
            _pcieLiveTimer.Tick += delegate { RefreshPcieLive(); };
            _fanCurveTimer.Tick += delegate
            {
                RunFanCurves();
                UpdateUnifiedFanTelemetry();
                UpdateFanCardsVisuals();
            };
            _fintekLiveTimer.Tick += delegate { RefreshFintekLiveUi(); };
        }

        private void ConfigureResponsiveWindow()
        {
            Rectangle workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            int minimumWidth = Math.Min(900, Math.Max(640, workArea.Width - 40));
            int minimumHeight = Math.Min(720, Math.Max(480, workArea.Height - 80));
            MinimumSize = new Size(minimumWidth, minimumHeight);
            ClientSize = new Size(
                Math.Min(1180, Math.Max(minimumWidth, workArea.Width - 40)),
                Math.Min(760, Math.Max(minimumHeight, workArea.Height - 80)));
        }

        private string PreferencesPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VYRON", "preferences.json");

        private void LoadPreferences()
        {
            try
            {
                AppPreferences preferences = ReadPreferences();
                if (preferences != null)
                {
                    _darkMode = preferences.DarkMode;
                    _startMinimized = preferences.StartMinimized;
                    _startWithWindows = preferences.StartWithWindows;
                    ApplyStartupSetting();
                }
            }
            catch { }
        }

        private AppPreferences ReadPreferences()
        {
            if (_preferencesCache != null) return _preferencesCache;
            if (!File.Exists(PreferencesPath))
                return _preferencesCache = new AppPreferences { SchemaVersion = CurrentPreferencesSchema };

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            AppPreferences preferences = JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(PreferencesPath), options)
                ?? new AppPreferences();

            if (preferences.SchemaVersion <= 0)
            {
                // Version 1 had no schema field; preserve it before adding the marker.
                string backup = PreferencesPath + ".v1-backup";
                if (!File.Exists(backup)) File.Copy(PreferencesPath, backup);
                preferences.SchemaVersion = CurrentPreferencesSchema;
                WritePreferences(preferences);
            }
            else if (preferences.SchemaVersion < CurrentPreferencesSchema)
            {
                preferences.SchemaVersion = CurrentPreferencesSchema;
                WritePreferences(preferences);
            }

            return _preferencesCache = preferences;
        }

        private void LoadFanPreferences()
        {
            try
            {
                AppPreferences preferences = ReadPreferences();
                if (preferences?.Fans == null) return;

                foreach (var fan in _fanManager.Fans)
                {
                    var saved = preferences.Fans.FirstOrDefault(x => x.Key == fan.Key);
                    if (saved == null) continue;
                    fan.Mode = (UnifiedFanManager.FanMode)Math.Clamp(saved.Mode, 0, 2);
                    fan.ManualPercent = Math.Clamp(saved.ManualPercent, 0, 100);
                    if (saved.Curve != null && saved.Curve.Count > 0)
                    {
                        fan.Curve = saved.Curve.Select(x => new UnifiedFanManager.CurvePoint(
                            Math.Clamp(x.Temperature, 20, 100), Math.Clamp(x.Percent, 0, 100))).ToList();
                    }
                    if (!string.IsNullOrWhiteSpace(saved.TemperatureSource))
                        fan.TemperatureSource = saved.TemperatureSource;
                }
            }
            catch { }
        }

        private void SavePreferences()
        {
            try
            {
                var preferences = new AppPreferences
                {
                    SchemaVersion = CurrentPreferencesSchema,
                    DarkMode = _darkMode,
                    StartMinimized = _startMinimized,
                    StartWithWindows = _startWithWindows
                };
                foreach (var fan in _fanManager.Fans)
                {
                    preferences.Fans.Add(new FanPreference
                    {
                        Key = fan.Key,
                        Mode = (int)fan.Mode,
                        ManualPercent = fan.ManualPercent,
                        Curve = fan.Curve.Select(x => new CurvePointPreference
                        {
                            Temperature = x.Temperature,
                            Percent = x.Percent
                        }).ToList(),
                        TemperatureSource = fan.TemperatureSource
                    });
                }

                WritePreferences(preferences);
                _preferencesCache = preferences;
                ApplyStartupSetting();
            }
            catch { }
        }

        private void WritePreferences(AppPreferences preferences)
        {
            string directory = Path.GetDirectoryName(PreferencesPath);
            Directory.CreateDirectory(directory);
            string tempPath = PreferencesPath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(preferences,
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tempPath, PreferencesPath, true);
        }

        private void ApplyStartupSetting()
        {
            try
            {
                _startupService.Apply(_startWithWindows);
            }
            catch
            {
                // Startup registration is optional and must not prevent VYRON from opening.
            }
        }

        private void ApplyTheme()
        {
            Color background = _darkMode ? Color.FromArgb(30, 30, 30) : SystemColors.Control;
            Color foreground = _darkMode ? Color.Gainsboro : SystemColors.ControlText;
            ApplyThemeToControl(this, background, foreground);
            _darkModeToggle.Checked = _darkMode;
            _darkModeToggle.Text = _darkMode ? "Modo claro" : "Modo oscuro";
            _curveEditor.BackColor = _darkMode ? Color.FromArgb(42, 42, 42) : SystemColors.Window;
            _curveEditor.ForeColor = foreground;
            _curveEditor.Invalidate();
        }

        private static void ApplyThemeToControl(Control control, Color background, Color foreground)
        {
            if (control is Form || control is Panel || control is TabControl || control is TabPage || control is GroupBox || control is SplitContainer)
                control.BackColor = background;
            if (control is Label || control is CheckBox || control is RadioButton || control is GroupBox || control is Button)
                control.ForeColor = foreground;
            if (control is TextBoxBase || control is ComboBox || control is NumericUpDown || control is ListView)
            {
                control.BackColor = background;
                control.ForeColor = foreground;
            }
            foreach (Control child in control.Controls)
                ApplyThemeToControl(child, background, foreground);
        }

        private void InitializeTrayIcon()
        {
            var showItem = new ToolStripMenuItem("Abrir VYRON");
            showItem.Click += delegate { RestoreFromTray(); };

            var startMinimizedItem = new ToolStripMenuItem("Iniciar con Windows (minimizado)")
            {
                CheckOnClick = true,
                Checked = _startWithWindows
            };
            startMinimizedItem.CheckedChanged += delegate
            {
                _startWithWindows = startMinimizedItem.Checked;
                _startMinimized = _startWithWindows;
                SavePreferences();
            };

            var exitItem = new ToolStripMenuItem("Salir");
            exitItem.Click += delegate { Close(); };

            _trayMenu.Items.Add(showItem);
            _trayMenu.Items.Add(startMinimizedItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(exitItem);

            _trayIcon.Icon = CreateTrayIcon(Color.Gray);
            _trayIcon.Text = "VYRON";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.DoubleClick += delegate { RestoreFromTray(); };
            Resize += MainFormResized;
        }

        private void MainFormResized(object sender, EventArgs e)
        {
            if (WindowState != FormWindowState.Minimized) return;

            Hide();
            ShowInTaskbar = false;
            _trayIcon.Visible = true;
        }

        private void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
            _trayIcon.Visible = false;
        }

        private void UpdateTrayTelemetry()
        {
            uint? gpu = CurrentTemperature();
            float? cpu = _systemTelemetry.Devices
                .Where(x => x.Kind == "CPU" && x.TemperatureC.HasValue)
                .Select(x => x.TemperatureC)
                .FirstOrDefault();

            string gpuText = gpu.HasValue ? gpu.Value + "°C" : "--";
            string cpuText = cpu.HasValue ? cpu.Value.ToString("0") + "°C" : "--";
            string tooltip = "VYRON | GPU " + gpuText + " | CPU " + cpuText;
            if (_trayIcon.Text != tooltip)
                _trayIcon.Text = tooltip;

            float hottest = Math.Max(gpu ?? 0, cpu ?? 0);
            int band = hottest <= 55 ? 0 : hottest <= 75 ? 1 : 2;
            if (!gpu.HasValue && !cpu.HasValue) band = -1;
            if (band == _trayThermalBand) return;

            _trayThermalBand = band;
            Color color = band < 0 ? Color.Gray : band == 0 ? Color.LimeGreen : band == 1 ? Color.Gold : Color.Red;
            Icon old = _trayIcon.Icon;
            _trayIcon.Icon = CreateTrayIcon(color);
            if (old != null) old.Dispose();
        }

        private Icon CreateTrayIcon(Color? statusColor)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Vyron_02_Cristal.png");
            using (var canvas = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                if (File.Exists(path))
                {
                    using (var source = new Bitmap(path))
                        g.DrawImage(source, new Rectangle(0, 0, 32, 32));
                }
                else
                {
                    using (var brush = new SolidBrush(Color.FromArgb(230, 20, 20, 30)))
                        g.FillEllipse(brush, 1, 1, 30, 30);
                }

                if (statusColor.HasValue)
                {
                    using (var outline = new Pen(Color.White, 1.5F))
                    using (var status = new SolidBrush(statusColor.Value))
                    {
                        g.FillEllipse(status, 21, 21, 10, 10);
                        g.DrawEllipse(outline, 21, 21, 10, 10);
                    }
                }

                IntPtr handle = canvas.GetHicon();
                try
                {
                    using (Icon temporary = Icon.FromHandle(handle))
                        return (Icon)temporary.Clone();
                }
                finally { DestroyIcon(handle); }
            }
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        private static Label V() => new Label
        {
            Font = new Font("Segoe UI Semibold", 18F, FontStyle.Bold),
            AutoSize = false, Width = 160, Height = 32, Text = "--",
            TextAlign = ContentAlignment.MiddleLeft
        };

        private static Label C(string text, int x, int y) => new Label
        {
            Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, Location = new Point(x, y)
        };

        private void ConfigureTelemetryTooltips()
        {
            _telemetryTips.SetToolTip(_temp, "GPU temperature. Source: NVML/NVAPI/ADLX/LibreHardwareMonitor fallback.");
            _telemetryTips.SetToolTip(_power, "GPU power. Source: NVML/ADLX/LibreHardwareMonitor; N/A means unsupported.");
            _telemetryTips.SetToolTip(_fan, "GPU fan speed in RPM when exposed; control percentage is not RPM.");
            _telemetryTips.SetToolTip(_fanPwm, "Fan control/PWM percentage only when a compatible backend exposes it.");
            _telemetryTips.SetToolTip(_cpuTemperature, "CPU temperature from the existing LibreHardwareMonitor session.");
            _telemetryTips.SetToolTip(_cpuPackageTemperature, "CPU package temperature when the driver exposes a package sensor.");
            _telemetryTips.SetToolTip(_cpuEffectiveClock, "Effective clock is shown only when a provider exposes an effective-clock sensor.");
            _telemetryTips.SetToolTip(_cpuPower, "CPU package power; this is not TDP or PL1/PL2.");
        }

        private void Build()
        {
            var top = new Panel { Dock = DockStyle.Top, Height = 68 };
            var title = new Label
            {
                Text = "VYRON",
                Font = new Font("Segoe UI Semibold", 19F, FontStyle.Bold),
                AutoSize = true, Location = new Point(16, 13)
            };
            top.Controls.Add(title);
            var gpuLabel = new Label { Text = "GPU:", AutoSize = true, Location = new Point(520, 22) };
            top.Controls.Add(gpuLabel);

            _gpuSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            _gpuSelector.SetBounds(560, 17, 310, 30);
            _gpuSelector.SelectedIndexChanged += delegate { SelectGpu(_gpuSelector.SelectedIndex); };
            top.Controls.Add(_gpuSelector);

            top.Resize += delegate
            {
                int rightMargin = 16;
                int selectorWidth = Math.Min(310, Math.Max(180, top.ClientSize.Width / 3));
                int selectorX = Math.Max(title.Right + 24, top.ClientSize.Width - selectorWidth - rightMargin);
                _gpuSelector.SetBounds(selectorX, 17, selectorWidth, 30);
                gpuLabel.Location = new Point(Math.Max(title.Right + 8, selectorX - gpuLabel.Width - 8), 22);
            };

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildCardTab());
            tabs.TabPages.Add(BuildCapabilitiesTab());
            tabs.TabPages.Add(BuildFansTab());
            tabs.TabPages.Add(BuildMotherboardTab());
            tabs.TabPages.Add(BuildDiagnosticsTab());

            foreach (TabPage page in tabs.TabPages)
            {
                page.AutoScroll = true;
            }

            Controls.Add(tabs);
            Controls.Add(top);
        }

        private TabPage BuildCardTab()
        {
            var page = new TabPage("GPU / CPU") { AutoScroll = false, Padding = new Padding(0) };
            var columns = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(10)
            };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

            var gpuColumn = CreateScrollableColumn();
            var gpuContent = CreateColumnContent(
                BuildGpuIdentitySection(),
                BuildSensorSection("GPU Sensors", BuildSensorGrid()),
                BuildDetailsSection("GPU details / driver telemetry", _gpuDetails));
            gpuColumn.Controls.Add(gpuContent);

            var cpuColumn = CreateScrollableColumn();
            var cpuContent = CreateColumnContent(
                BuildCpuIdentitySection(),
                BuildSensorSection("CPU Sensors", BuildCpuSensorGrid()),
                BuildDetailsSection("CPU details / telemetry", _cpuDetailsList));
            cpuColumn.Controls.Add(cpuContent);

            columns.Controls.Add(gpuColumn, 0, 0);
            columns.Controls.Add(cpuColumn, 1, 0);
            page.Controls.Add(columns);
            return page;
        }

        private static Panel CreateScrollableColumn()
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(8),
                Margin = new Padding(5)
            };
        }

        private static TableLayoutPanel CreateColumnContent(params Control[] sections)
        {
            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = sections.Length,
                Padding = new Padding(0)
            };
            for (int i = 0; i < sections.Length; i++)
            {
                content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                sections[i].Dock = DockStyle.Top;
                content.Controls.Add(sections[i], 0, i);
            }
            return content;
        }

        private Panel BuildGpuIdentitySection()
        {
            var section = CreateSection(330);
            var layout = CreateIdentityLayout(6);
            AddIdentityHeader(layout, "GPU Identification", 0);
            ConfigurePrimaryValue(_name, 15F);
            layout.Controls.Add(_name, 0, 1);
            layout.SetColumnSpan(_name, 2);
            layout.Controls.Add(CreateLabeledValueRow("Driver", _driver), 0, 2);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 2), 2);
            layout.Controls.Add(CreateLabeledValueRow("VBIOS", _vbios), 0, 3);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 3), 2);
            layout.Controls.Add(CreatePcieIdentityRow(), 0, 4);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 4), 2);
            layout.Controls.Add(new Label { Text = "Live identification updates automatically", ForeColor = SystemColors.GrayText, AutoSize = true }, 0, 5);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 5), 2);
            section.Controls.Add(layout);
            return section;
        }

        private Panel BuildCpuIdentitySection()
        {
            var section = CreateSection(330);
            var layout = CreateIdentityLayout(7);
            AddIdentityHeader(layout, "CPU Identification", 0);
            ConfigurePrimaryValue(_cpuName, 15F);
            layout.Controls.Add(_cpuName, 0, 1);
            layout.SetColumnSpan(_cpuName, 2);
            layout.Controls.Add(CreateLabeledValueRow("Architecture", _cpuArchitecture), 0, 2);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 2), 2);
            layout.Controls.Add(CreateLabeledValueRow("Cores / threads", _cpuCoresThreads), 0, 3);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 3), 2);
            layout.Controls.Add(CreateLabeledValueRow("Socket", _cpuSocket), 0, 4);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 4), 2);
            layout.Controls.Add(CreateLabeledValueRow("Base / turbo", _cpuFrequency), 0, 5);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 5), 2);
            layout.Controls.Add(CreateLabeledValueRow("Cache L3", _cpuCacheL3), 0, 6);
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 6), 2);
            section.Controls.Add(layout);
            return section;
        }

        private static Panel CreateSection(int height)
        {
            return new Panel { Dock = DockStyle.Top, Height = height, Padding = new Padding(8), Margin = new Padding(0, 0, 0, 10) };
        }

        private static TableLayoutPanel CreateIdentityLayout(int rows)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = rows, Padding = new Padding(0) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < rows; i++) layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / rows));
            return layout;
        }

        private static void AddIdentityHeader(TableLayoutPanel layout, string text, int row)
        {
            var header = new Label { Text = text, Font = new Font("Segoe UI Semibold", 12F), AutoSize = true, Dock = DockStyle.Fill };
            layout.Controls.Add(header, 0, row);
            layout.SetColumnSpan(header, 2);
        }

        private static void ConfigurePrimaryValue(Label value, float size)
        {
            value.Font = new Font("Segoe UI Semibold", size, FontStyle.Bold);
            value.AutoEllipsis = true;
            value.AutoSize = false;
            value.Dock = DockStyle.Fill;
            value.Text = "N/A";
        }

        private static Control CreateLabeledValueRow(string title, Label value)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 2, 0, 2) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130F));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            row.Controls.Add(C(title, 0, 0), 0, 0);
            value.Font = new Font("Segoe UI Semibold", 10.5F);
            value.AutoEllipsis = true;
            value.AutoSize = false;
            value.Dock = DockStyle.Fill;
            row.Controls.Add(value, 1, 0);
            return row;
        }

        private Control CreatePcieIdentityRow()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            row.Controls.Add(CreateLabeledValueRow("PCIe current", _gpuPcieCurrent), 0, 0);
            row.Controls.Add(CreateLabeledValueRow("PCIe maximum", _gpuPcieMax), 1, 0);
            return row;
        }

        private static Panel BuildSensorSection(string title, Control sensorGrid)
        {
            var section = CreateSection(345);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var header = new Label { Text = title, Font = new Font("Segoe UI Semibold", 12F), AutoSize = true, Dock = DockStyle.Fill };
            sensorGrid.Dock = DockStyle.Fill;
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(sensorGrid, 0, 1);
            section.Controls.Add(layout);
            return section;
        }

        private static Panel BuildDetailsSection(string title, ListView details)
        {
            var section = CreateSection(450);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var header = new Label { Text = title, Font = new Font("Segoe UI Semibold", 12F), AutoSize = true, Dock = DockStyle.Fill };
            ConfigureDetailsList(details, 0);
            details.Dock = DockStyle.Fill;
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(details, 0, 1);
            section.Controls.Add(layout);
            return section;
        }

        private TabPage BuildLegacyCardTab()
        {
            var p = new TabPage("GPU / CPU");
            p.AutoScroll = true;
            _name.SetBounds(28, 30, 800, 34);
            _name.Font = new Font("Segoe UI Semibold", 15F);
            p.Controls.Add(_name);

            p.Controls.Add(C("Driver", 28, 95));
            _driver.SetBounds(28, 120, 600, 28); p.Controls.Add(_driver);

            p.Controls.Add(C("VBIOS", 28, 165));
            _vbios.SetBounds(28, 190, 600, 28); p.Controls.Add(_vbios);

            p.Controls.Add(C("PCIe current link", 28, 235));
            _gpuPcieCurrent.SetBounds(28, 260, 330, 28);
            _gpuPcieCurrent.Font = new Font("Segoe UI Semibold", 10.5F);
            _gpuPcieCurrent.Text = "--";
            p.Controls.Add(_gpuPcieCurrent);

            p.Controls.Add(C("PCIe maximum link", 400, 235));
            _gpuPcieMax.SetBounds(400, 260, 330, 28);
            _gpuPcieMax.Font = new Font("Segoe UI Semibold", 10.5F);
            _gpuPcieMax.Text = "--";
            p.Controls.Add(_gpuPcieMax);

            p.Controls.Add(new Label
            {
                Text = "CPU Identification",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Location = new Point(460, 30)
            });
            ConfigureDetailsList(_cpuIdentityList, 180);
            _cpuIdentityList.SetBounds(460, 65, 390, 300);
            p.Controls.Add(_cpuIdentityList);

            p.Controls.Add(new Label
            {
                Text = "GPU Sensors",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Location = new Point(28, 390)
            });
            var sensorsBox = new Panel
            {
                Location = new Point(28, 420),
                Size = new Size(400, 315),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            sensorsBox.Controls.Add(BuildSensorGrid());
            p.Controls.Add(sensorsBox);

            p.Controls.Add(new Label
            {
                Text = "CPU Sensors",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Location = new Point(460, 390)
            });
            var cpuSensorsBox = new Panel
            {
                Location = new Point(460, 420),
                Size = new Size(390, 315),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            cpuSensorsBox.Controls.Add(BuildCpuSensorGrid());
            p.Controls.Add(cpuSensorsBox);

            p.Controls.Add(new Label
            {
                Text = "GPU details / driver telemetry",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Location = new Point(28, 765)
            });
            ConfigureDetailsList(_gpuDetails, 180);
            _gpuDetails.SetBounds(28, 795, 400, 390);
            p.Controls.Add(_gpuDetails);

            p.Controls.Add(new Label
            {
                Text = "CPU details / telemetry",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Location = new Point(460, 765)
            });
            ConfigureDetailsList(_cpuDetailsList, 180);
            _cpuDetailsList.SetBounds(460, 795, 390, 390);
            p.Controls.Add(_cpuDetailsList);

            return p;
        }

        private static void ConfigureDetailsList(ListView list, int valueWidth)
        {
            list.View = View.Details;
            list.FullRowSelect = true;
            list.GridLines = true;
            list.HideSelection = false;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.Font = new Font("Segoe UI", 9.5F);
            list.Columns.Add("Propiedad", valueWidth > 0 ? 160 : 160);
            list.Columns.Add("Valor", valueWidth > 0 ? valueWidth : 220);
            list.BackColor = SystemColors.Window;
            list.Resize += delegate { AdjustDetailsColumns(list); };
            AdjustDetailsColumns(list);
        }

        private static void AdjustDetailsColumns(ListView list)
        {
            if (list.Columns.Count < 2 || list.ClientSize.Width <= 0) return;
            int propertyWidth = Math.Min(190, Math.Max(120, list.ClientSize.Width / 2));
            list.Columns[0].Width = propertyWidth;
            list.Columns[1].Width = Math.Max(120, list.ClientSize.Width - propertyWidth - 4);
        }

        private TabPage BuildSensorsTab()
        {
            var p = new TabPage("Sensors");
            p.Controls.Add(BuildSensorGrid());
            return p;
        }

        private Control BuildSensorGrid()
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3, RowCount = 3
            };
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            for (int i = 0; i < 3; i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));

            grid.Controls.Add(Metric("Temperatura", _temp), 0, 0);
            grid.Controls.Add(Metric("Core clock", _core), 1, 0);
            grid.Controls.Add(Metric("Memory clock", _mem), 2, 0);
            grid.Controls.Add(Metric("GPU load", _load), 0, 1);
            grid.Controls.Add(Metric("Memory load", _memLoad), 1, 1);
            grid.Controls.Add(Metric("Power", _power), 2, 1);

            var extra = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            extra.Controls.Add(C("VRAM", 4, 8));
            _vram.SetBounds(4, 35, 230, 26); _vram.Font = new Font("Segoe UI Semibold", 12F); extra.Controls.Add(_vram);
            extra.Controls.Add(C("Fan", 4, 75));
            _fan.SetBounds(4, 102, 230, 30); _fan.Font = new Font("Segoe UI Semibold", 11F); extra.Controls.Add(_fan);
            extra.Controls.Add(C("Fan PWM", 200, 75));
            _fanPwm.SetBounds(200, 102, 160, 30); _fanPwm.Font = new Font("Segoe UI Semibold", 11F); extra.Controls.Add(_fanPwm);
            grid.SetColumnSpan(extra, 3);
            grid.Controls.Add(extra, 0, 2);

            return grid;
        }

        private Control BuildCpuSensorGrid()
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 3,
                Padding = new Padding(0)
            };
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            for (int i = 0; i < 3; i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));

            grid.Controls.Add(Metric("CPU temperature", _cpuTemperature), 0, 0);
            grid.Controls.Add(Metric("Package temperature", _cpuPackageTemperature), 1, 0);
            grid.Controls.Add(Metric("CPU usage", _cpuUsage), 2, 0);
            grid.Controls.Add(Metric("Current frequency", _cpuClock), 0, 1);
            grid.Controls.Add(Metric("Effective frequency", _cpuEffectiveClock), 1, 1);
            grid.Controls.Add(Metric("Package power", _cpuPower), 2, 1);
            grid.Controls.Add(Metric("Core voltage", _cpuVoltage), 0, 2);
            grid.Controls.Add(Metric("Max recorded", _cpuMaxTemperature), 1, 2);
            return grid;
        }

        private static Control Metric(string title, Label value)
        {
            var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            p.Controls.Add(C(title, 4, 8));
            value.SetBounds(4, 42, 160, 32);
            value.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(value);
            return p;
        }

        private static void SetLabelText(Label label, string value)
        {
            value = NormalizeMetricText(value);
            if (label.Text != value)
                label.Text = value;
        }

        private static string NormalizeMetricText(string value)
        {
            return (value ?? "")
                .Replace("\u00C3\u201A\u00C2\u00B0C", "°C", StringComparison.Ordinal)
                .Replace("\u00C2\u00B0C", "°C", StringComparison.Ordinal)
                .Replace("\u00C3\u201A\u00C2\u00B7", "·", StringComparison.Ordinal)
                .Replace("\u00C2\u00B7", "·", StringComparison.Ordinal);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

        private void SetSensorRedraw(bool enabled)
        {
            const int wmSetRedraw = 0x000B;
            foreach (Label label in new[]
            {
                _temp, _core, _mem, _load, _memLoad, _power, _vram, _fan, _fanPwm,
                _cpuTemperature, _cpuPackageTemperature, _cpuClock, _cpuEffectiveClock,
                _cpuUsage, _cpuPower, _cpuVoltage, _cpuMaxTemperature
            })
            {
                label.Text = NormalizeMetricText(label.Text);
                if (!label.IsHandleCreated) continue;
                SendMessage(label.Handle, wmSetRedraw,
                    enabled ? new IntPtr(1) : IntPtr.Zero, IntPtr.Zero);
                if (enabled) label.Invalidate();
            }
        }

        private TabPage BuildCapabilitiesTab()
        {
            var p = new TabPage("Hardware / Capabilities");

            var header = new Panel { Dock = DockStyle.Top, Height = 64, Padding = new Padding(14, 10, 14, 8) };
            header.Controls.Add(new Label
            {
                Text = "Inventario modular de hardware",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Location = new Point(14, 10)
            });

            _capabilitySummary.Text = "Sin detectar";
            _capabilitySummary.AutoSize = true;
            _capabilitySummary.ForeColor = SystemColors.GrayText;
            _capabilitySummary.Location = new Point(14, 35);
            header.Controls.Add(_capabilitySummary);

            var refresh = new Button { Text = "Redetectar hardware" };
            refresh.SetBounds(930, 13, 185, 38);
            refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            refresh.Click += delegate { RefreshCapabilitiesUi(); };
            header.Controls.Add(refresh);

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                FixedPanel = FixedPanel.None,
                SplitterWidth = 6
            };

            // Do not assign SplitterDistance while the TabPage is still being built.
            // At that point WinForms can report a tiny/default client height and reject
            // an otherwise valid distance with InvalidOperationException. Initialize it
            // once the SplitContainer has received its real layout size.
            bool capabilitySplitterInitialized = false;
            split.SizeChanged += delegate
            {
                if (capabilitySplitterInitialized)
                    return;

                int available = split.ClientSize.Height - split.SplitterWidth;
                if (available < 320)
                    return;

                int desired = (int)Math.Round(available * 0.52);
                int minTop = 140;
                int minBottom = 160;
                int maxTop = available - minBottom;

                if (maxTop < minTop)
                    return;

                desired = Math.Max(minTop, Math.Min(desired, maxTop));
                split.SplitterDistance = desired;
                capabilitySplitterInitialized = true;
            };

            _capabilityList.Dock = DockStyle.Fill;
            _capabilityList.View = View.Details;
            _capabilityList.FullRowSelect = true;
            _capabilityList.GridLines = true;
            _capabilityList.HideSelection = false;
            _capabilityList.MultiSelect = false;
            _capabilityList.Columns.Add("Type", 105);
            _capabilityList.Columns.Add("Vendor", 95);
            _capabilityList.Columns.Add("Device", 315);
            _capabilityList.Columns.Add("Backends", 300);
            _capabilityList.Columns.Add("Caps", 65);
            _capabilityList.SelectedIndexChanged += delegate { ShowSelectedCapability(); };
            split.Panel1.Controls.Add(_capabilityList);

            var detailsHeader = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(8, 7, 8, 4) };
            detailsHeader.Controls.Add(new Label
            {
                Text = "Capacidades del dispositivo seleccionado",
                Font = new Font("Segoe UI Semibold", 9.5F),
                AutoSize = true,
                Location = new Point(8, 8)
            });

            _capabilityDetails.Dock = DockStyle.Fill;
            _capabilityDetails.Multiline = true;
            _capabilityDetails.ReadOnly = true;
            _capabilityDetails.ScrollBars = ScrollBars.Both;
            _capabilityDetails.WordWrap = false;
            _capabilityDetails.Font = new Font("Consolas", 9.5F);
            _capabilityDetails.BackColor = SystemColors.Window;
            _capabilityDetails.Text = "Selecciona un dispositivo para ver sus capacidades.";
            split.Panel2.Controls.Add(_capabilityDetails);
            split.Panel2.Controls.Add(detailsHeader);

            p.Controls.Add(split);
            p.Controls.Add(header);
            return p;
        }

        private void RefreshCapabilitiesUi()
        {
            IHardwareCapabilityProvider[] providers =
            {
                new SystemTelemetryCapabilityProvider(_systemTelemetry),
                new IntelGpuCapabilityProvider(_systemTelemetry),
                new NvidiaNvmlCapabilityProvider(_nvml),
                new NvidiaNvapiCapabilityProvider(_nvapi),
                new AmdAdlxCapabilityProvider(_amdAdlx),
                new AmdAdlCapabilityProvider(_amdAdl),
                new BoardPlatformCapabilityProvider(_boardInfo, _pcie),
                new MotherboardCapabilityProvider(_motherboard),
                new SuperIoCapabilityProvider(_superIo)
            };

            _hardwareInventory.Rebuild(providers);

            _capabilityList.BeginUpdate();
            _capabilityList.Items.Clear();

            foreach (HardwareDeviceInfo device in _hardwareInventory.Devices)
            {
                var item = new ListViewItem(device.Kind.ToString());
                item.SubItems.Add(device.Vendor.ToString());
                item.SubItems.Add(device.Name);
                item.SubItems.Add(device.Backends.Count > 0 ? string.Join(" + ", device.Backends) : "--");
                item.SubItems.Add(device.CapabilityCount().ToString());
                item.Tag = device;
                _capabilityList.Items.Add(item);
            }

            _capabilityList.EndUpdate();
            _capabilitySummary.Text = $"{_hardwareInventory.Devices.Count} logical devices · refreshed {_hardwareInventory.LastRefresh:HH:mm:ss}";

            if (_capabilityList.Items.Count > 0)
            {
                // Do not rely only on SelectedIndexChanged here. On some WinForms
                // layouts the first programmatic selection can happen before the
                // ListView handle is ready, leaving the details pane empty.
                _capabilityList.Items[0].Selected = true;
                _capabilityList.Items[0].Focused = true;
                _capabilityList.Items[0].EnsureVisible();
                ShowSelectedCapability();
            }
            else
            {
                _capabilityDetails.Text = "No hardware capabilities detected yet.";
            }
        }

        private void ShowSelectedCapability()
        {
            ListViewItem item = null;

            if (_capabilityList.SelectedItems.Count > 0)
                item = _capabilityList.SelectedItems[0];
            else if (_capabilityList.FocusedItem != null)
                item = _capabilityList.FocusedItem;

            if (item?.Tag is HardwareDeviceInfo device)
            {
                _capabilityDetails.Text = device.ToDetailedText();
                _capabilityDetails.SelectionStart = 0;
                _capabilityDetails.SelectionLength = 0;
                _capabilityDetails.ScrollToCaret();
                _capabilitySummary.Text = $"{_hardwareInventory.Devices.Count} logical devices · {device.CapabilityCount()} caps selected · refreshed {_hardwareInventory.LastRefresh:HH:mm:ss}";
            }
        }

        private string CapabilityInventoryText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON HARDWARE CAPABILITY INVENTORY ===");
            sb.AppendLine($"Devices: {_hardwareInventory.Devices.Count}");
            sb.AppendLine($"Last refresh: {_hardwareInventory.LastRefresh:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine();

            for (int i = 0; i < _hardwareInventory.Devices.Count; i++)
            {
                HardwareDeviceInfo d = _hardwareInventory.Devices[i];
                sb.AppendLine($"[{i}] {d.Kind} / {d.Vendor} / {d.Name}");
                sb.AppendLine("    Backends: " + (d.Backends.Count > 0 ? string.Join(" + ", d.Backends) : "--"));
                sb.AppendLine("    Caps: " + (d.Capabilities == HardwareCapability.None ? "--" : d.CapabilitySummary()));
            }

            return sb.ToString();
        }

        private TabPage BuildFansTab()
        {
            var p = new TabPage("Fan Center");

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 8,
                FixedPanel = FixedPanel.None
            };
            Action resizeFanSplit = delegate
            {
                if (split.Width <= split.Panel1MinSize + split.Panel2MinSize + split.SplitterWidth) return;
                split.SplitterDistance = Math.Clamp(
                    split.Width - 420,
                    split.Panel1MinSize,
                    split.Width - split.Panel2MinSize - split.SplitterWidth);
            };
            split.SizeChanged += delegate
            {
                if (split.IsHandleCreated) resizeFanSplit();
            };
            split.HandleCreated += delegate
            {
                split.Panel1MinSize = 360;
                split.Panel2MinSize = 340;
                split.BeginInvoke(resizeFanSplit);
            };

            _fanCards.Dock = DockStyle.Fill;
            _fanCards.AutoScroll = true;
            _fanCards.FlowDirection = FlowDirection.LeftToRight;
            _fanCards.WrapContents = true;
            _fanCards.Padding = new Padding(12);
            _fanCards.AutoSize = false;

            _fanTelemetry.Dock = DockStyle.Fill;
            _fanTelemetry.AutoScroll = true;
            _fanTelemetry.FlowDirection = FlowDirection.TopDown;
            _fanTelemetry.WrapContents = false;
            _fanTelemetry.Padding = new Padding(8, 4, 8, 8);
            _fanTelemetry.AutoSize = false;

            var leftHeader = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 55,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(12, 8, 12, 6)
            };
            leftHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            leftHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            leftHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125F));
            leftHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130F));
            leftHeader.Controls.Add(new Label
            {
                Text = "Ventiladores detectados",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Anchor = AnchorStyles.Left
            }, 0, 0);

            var refresh = new Button { Text = "Redetectar", Dock = DockStyle.Fill, Margin = new Padding(5, 0, 0, 0) };
            refresh.Click += delegate
            {
                DiscoverUnifiedFans();
                UpdateFanCenterTelemetry(true);
            };
            leftHeader.Controls.Add(refresh, 1, 0);

            _darkModeToggle.AutoSize = false;
            _darkModeToggle.TextAlign = ContentAlignment.MiddleCenter;
            _darkModeToggle.CheckedChanged += delegate
            {
                _darkMode = _darkModeToggle.Checked;
                ApplyTheme();
                SavePreferences();
            };
            leftHeader.Controls.Add(_darkModeToggle, 3, 0);

            var telemetryPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = 195,
                Padding = new Padding(0, 0, 1, 0),
                BackColor = SystemColors.ControlLight
            };
            var telemetryHeader = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = SystemColors.Control };
            telemetryHeader.Controls.Add(new Label
            {
                Text = "Telemetría en vivo",
                Font = new Font("Segoe UI Semibold", 10.5F),
                AutoSize = true,
                Location = new Point(12, 9)
            });
            telemetryHeader.Controls.Add(new Label
            {
                Text = "Temperatura · frecuencia",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Location = new Point(12, 30)
            });
            telemetryPanel.Controls.Add(_fanTelemetry);
            telemetryPanel.Controls.Add(telemetryHeader);

            var fanArea = new Panel { Dock = DockStyle.Fill };
            fanArea.Controls.Add(_fanCards);
            fanArea.Controls.Add(telemetryPanel);

            split.Panel1.Controls.Add(fanArea);
            split.Panel1.Controls.Add(leftHeader);

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18), AutoScroll = true };
            right.Controls.Add(new Label
            {
                Text = "Curva de rendimiento",
                Font = new Font("Segoe UI Semibold", 12F),
                AutoSize = true,
                Location = new Point(12, 12)
            });

            Button hideCurve = null;
            var showCurve = new Button { Text = "Mostrar curva", Dock = DockStyle.Fill, Visible = false };
            showCurve.Click += delegate
            {
                split.Panel2Collapsed = false;
                showCurve.Visible = false;
                hideCurve.Visible = true;
            };
            leftHeader.Controls.Add(showCurve, 2, 0);

            hideCurve = new Button { Text = "Ocultar", Width = 82, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            hideCurve.Location = new Point(10, 10);
            right.Resize += delegate
            {
                hideCurve.Left = Math.Max(10, right.ClientSize.Width - hideCurve.Width - 10);
            };
            hideCurve.Click += delegate
            {
                split.Panel2Collapsed = true;
                showCurve.Visible = true;
                hideCurve.Visible = false;
            };
            right.Controls.Add(hideCurve);

            right.Controls.Add(C("Ventilador", 12, 55));
            _curveFanSelect.DropDownStyle = ComboBoxStyle.DropDownList;
            _curveFanSelect.SetBounds(12, 78, 305, 30);
            _curveFanSelect.SelectedIndexChanged += delegate { LoadSelectedCurve(); };
            right.Controls.Add(_curveFanSelect);

            right.Controls.Add(C("Sensor de temperatura", 12, 120));
            _curveSensorSelect.DropDownStyle = ComboBoxStyle.DropDownList;
            _curveSensorSelect.SetBounds(12, 143, 305, 30);
            _curveSensorSelect.SelectedIndexChanged += delegate
            {
                int selectedFan = _curveFanSelect.SelectedIndex;
                if (selectedFan < 0 || selectedFan >= _fanManager.Fans.Count) return;
                if (_curveSensorSelect.SelectedItem is TemperatureSourceOption option)
                {
                    _fanManager.Fans[selectedFan].TemperatureSource = option.Key;
                    SavePreferences();
                }
            };
            right.Controls.Add(_curveSensorSelect);

            right.Controls.Add(C("Lectura actual", 12, 180));
            var source = new Label
            {
                Text = "GPU temperature (NVML / AMD ADL fallback)",
                AutoSize = true,
                Location = new Point(12, 202)
            };
            right.Controls.Add(source);

            _curveSourceValue.Text = "-- °C";
            _curveSourceValue.Font = new Font("Segoe UI Semibold", 14F);
            _curveSourceValue.SetBounds(225, 196, 95, 30);
            right.Controls.Add(_curveSourceValue);

            right.Controls.Add(C("Perfil básico", 12, 240));
            _curveProfileSelect.DropDownStyle = ComboBoxStyle.DropDownList;
            _curveProfileSelect.Items.AddRange(new object[] { "Silencioso", "Equilibrado", "Rendimiento" });
            _curveProfileSelect.SelectedIndex = 1;
            _curveProfileSelect.SetBounds(12, 263, 185, 30);
            right.Controls.Add(_curveProfileSelect);
            var applyProfile = new Button { Text = "Aplicar perfil" };
            applyProfile.SetBounds(205, 263, 112, 30);
            applyProfile.Click += delegate
            {
                int selectedFan = _curveFanSelect.SelectedIndex;
                if (selectedFan < 0 || selectedFan >= _fanManager.Fans.Count) return;
                var fan = _fanManager.Fans[selectedFan];
                if (!fan.CurveSupported)
                {
                    MessageBox.Show(fan.DisplayName + ": " + fan.CurveSupportReason, "Curva no aplicable");
                    return;
                }
                fan.Curve = UnifiedFanManager.FanEndpoint.CreateProfile(_curveProfileSelect.SelectedItem?.ToString());
                _curveEditor.Points = fan.Curve;
                SavePreferences();
                RefreshCurvePointsUi(true);
            };
            right.Controls.Add(applyProfile);

            _curveEditor.SetBounds(12, 315, 305, 245);
            _curveEditor.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _curveEditor.CurveChanged += delegate
            {
                if (_curveFanSelect.SelectedIndex >= 0 &&
                    _curveFanSelect.SelectedIndex < _fanManager.Fans.Count)
                {
                    _fanManager.Fans[_curveFanSelect.SelectedIndex].Curve = _curveEditor.Points;
                    SavePreferences();
                    RefreshCurvePointsUi(true);
                }
            };
            right.Controls.Add(_curveEditor);

            var hint = new Label
            {
                Text = "Arrastra los puntos. Clic en un espacio vacío para agregar otro. La curva interpola entre puntos.",
                AutoSize = false,
                Size = new Size(305, 48),
                Location = new Point(12, 570),
                ForeColor = SystemColors.GrayText
            };
            right.Controls.Add(hint);

            _curveFailsafe.Text = "Failsafe 100% si se pierde temperatura";
            _curveFailsafe.Checked = true;
            _curveFailsafe.AutoSize = true;
            _curveFailsafe.Location = new Point(12, 630);
            right.Controls.Add(_curveFailsafe);

            var applyCurve = new Button { Text = "Activar curva" };
            applyCurve.SetBounds(12, 670, 145, 40);
            applyCurve.Click += delegate
            {
                if (_curveFanSelect.SelectedIndex < 0) return;
                var fan = _fanManager.Fans[_curveFanSelect.SelectedIndex];
                if (!fan.CurveSupported)
                {
                    MessageBox.Show(fan.DisplayName + ": " + fan.CurveSupportReason, "Curva no aplicable");
                    return;
                }
                fan.Mode =
                    UnifiedFanManager.FanMode.Curve;
                SavePreferences();
                UpdateFanCardsVisuals();
            };
            right.Controls.Add(applyCurve);

            var autoAll = new Button { Text = "Todos AUTO" };
            autoAll.SetBounds(170, 670, 145, 40);
            autoAll.Click += delegate { SetAllFansAuto(); };
            right.Controls.Add(autoAll);

            right.Controls.Add(C("Puntos guardados", 12, 720));
            _curveSavedValue.Text = "Sin cambios";
            _curveSavedValue.AutoSize = true;
            _curveSavedValue.ForeColor = SystemColors.GrayText;
            _curveSavedValue.Location = new Point(205, 720);
            right.Controls.Add(_curveSavedValue);

            _curvePointsList.View = View.Details;
            _curvePointsList.FullRowSelect = true;
            _curvePointsList.GridLines = true;
            _curvePointsList.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _curvePointsList.MultiSelect = false;
            _curvePointsList.HideSelection = true;
            _curvePointsList.SetBounds(12, 745, 305, 125);
            _curvePointsList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _curvePointsList.Columns.Add("Punto", 55);
            _curvePointsList.Columns.Add("Temperatura", 115);
            _curvePointsList.Columns.Add("Ventilador (%)", 105);
            right.Controls.Add(_curvePointsList);

            split.Panel2.Controls.Add(right);
            p.Controls.Add(split);

            return p;
        }

        private void UpdateFanCenterTelemetry(bool forceRebuild = false)
        {
            var devices = _systemTelemetry.Refresh();
            string signature = string.Join("|", devices.Select(d => d.Key + "=" + d.Name));

            if (forceRebuild || signature != _telemetrySignature)
            {
                _telemetrySignature = signature;
                BuildTelemetryCards(devices);
            }

            if (devices.Count == 0)
                return;

            foreach (var d in devices)
            {
                if (!_telemetryCardUi.TryGetValue(d.Key, out TelemetryCardUi ui))
                    continue;

                string tempText = d.TemperatureC.HasValue
                    ? d.TemperatureC.Value.ToString("0.#") + " °C"
                    : "-- °C";

                string clockText = FormatClock(d.ClockMhz);
                if (ui.Name.Text != d.Name)
                    ui.Name.Text = d.Name;
                if (ui.Temperature.Text != tempText)
                    ui.Temperature.Text = tempText;
                if (ui.Clock != null && ui.Clock.Text != clockText)
                    ui.Clock.Text = clockText;
            }
        }

        private void BuildTelemetryCards(System.Collections.Generic.IReadOnlyList<SystemTelemetryBackend.DeviceTelemetry> devices)
        {
            _fanTelemetry.SuspendLayout();

            foreach (Control c in _fanTelemetry.Controls)
                c.Dispose();

            _fanTelemetry.Controls.Clear();
            _telemetryCardUi.Clear();

            if (devices.Count == 0)
            {
                var empty = new Label
                {
                    Text = _systemTelemetry.IsOpen
                        ? "No se detectaron sensores CPU/GPU."
                        : "Telemetría CPU/GPU no disponible.",
                    AutoSize = false,
                    Width = 160,
                    Height = 65,
                    Margin = new Padding(4, 8, 4, 4),
                    ForeColor = SystemColors.GrayText
                };
                _fanTelemetry.Controls.Add(empty);
                _fanTelemetry.ResumeLayout(true);
                return;
            }

            int gpuNumber = 0;
            foreach (var d in devices)
            {
                string kind = d.Kind;
                if (d.Kind == "GPU")
                    kind = "GPU " + gpuNumber++;

                var card = new Panel
                {
                    Width = 160,
                    Height = 92,
                    BorderStyle = BorderStyle.FixedSingle,
                    Margin = new Padding(4, 5, 4, 5),
                    BackColor = SystemColors.Window
                };

                var type = new Label
                {
                    Text = kind,
                    Font = new Font("Segoe UI Semibold", 9F),
                    AutoSize = true,
                    ForeColor = SystemColors.GrayText,
                    Location = new Point(8, 6)
                };
                card.Controls.Add(type);

                var name = new Label
                {
                    Text = d.Name,
                    Font = new Font("Segoe UI Semibold", 9F),
                    AutoSize = false,
                    AutoEllipsis = true,
                    Width = 142,
                    Height = 20,
                    Location = new Point(8, 25)
                };
                card.Controls.Add(name);

                var temp = new Label
                {
                    Text = "-- °C",
                    Font = new Font("Segoe UI Semibold", 12F),
                    AutoSize = true,
                    Location = new Point(8, 52)
                };
                card.Controls.Add(temp);
                var clock = new Label { Text = "-- MHz", Font = new Font("Segoe UI", 9F), AutoSize = true, ForeColor = SystemColors.GrayText, Location = new Point(82, 57) };
                card.Controls.Add(clock);

                _telemetryCardUi[d.Key] = new TelemetryCardUi
                {
                    Card = card,
                    Name = name,
                    Temperature = temp,
                    Clock = clock
                };
                _fanTelemetry.Controls.Add(card);
            }

            _fanTelemetry.ResumeLayout(true);
        }

        private static string FormatClock(float? mhz)
        {
            if (!mhz.HasValue || mhz.Value <= 0)
                return "-- MHz";

            if (mhz.Value >= 1000F)
                return (mhz.Value / 1000F).ToString("0.00") + " GHz";

            return mhz.Value.ToString("0") + " MHz";
        }

        private void DiscoverUnifiedFans()
        {
            _fanManager.Fans.Clear();

            if (_dellSmm.IsSupported && _dellSmm.TryGetFanRpm(0, out float rpm))
            {
                // The Dell token interface controls the firmware fan policy globally;
                // exposing separate endpoints would falsely suggest independent PWM.
                _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
                {
                    Key = "dell-smm:system",
                    DisplayName = "Dell System Fans",
                    Subtitle = "Dell SMM/ACPI · firmware levels",
                    Backend = UnifiedFanManager.FanBackend.DellSmm,
                    BackendIndex = 0,
                    Driver = new DellSmmFanEndpointDriver(_dellSmm, 0),
                    CurveSupported = true,
                    CurveSupportReason = "Control global Dell por niveles; no PWM continuo",
                    Rpm = rpm
                });
            }

            if (_nvmlDevice != IntPtr.Zero &&
                _nvml.TryGetNumFans(_nvmlDevice, out uint count, out int status))
            {
                for (uint i = 0; i < count; i++)
                {
                    _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
                    {
                        Key = "nvml:" + i,
                        DisplayName = "GPU Fan " + i,
                        Subtitle = "NVIDIA NVML · oficial",
                        Backend = UnifiedFanManager.FanBackend.Nvml,
                        BackendIndex = (int)i,
                        Driver = new NvmlFanEndpointDriver(_nvml, _nvapi, _nvmlDevice, _gpuIndex, i),
                        CurveSupported = _nvml.CanWriteFanSpeed && _nvml.CanRestoreFanDefault,
                        CurveSupportReason = _nvml.CanWriteFanSpeed && _nvml.CanRestoreFanDefault ? "NVML manual/auto disponible" : "NVML solo lectura"
                    });
                }
            }

            if (_nvapi.TryGetFanState(_gpuIndex, out NvapiDirect.FanState nvState, out string nvError))
            {
                _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
                {
                    Key = "nvapi:" + nvState.Id,
                    DisplayName = "GPU Cooler " + nvState.Id,
                    Subtitle = "NVIDIA NVAPI · ClientFanCoolers",
                    Backend = UnifiedFanManager.FanBackend.Nvapi,
                    BackendIndex = 0,
                    Driver = new NvapiFanEndpointDriver(_nvapi, _gpuIndex),
                    CurveSupported = _nvapi.CanWriteFanControl,
                    CurveSupportReason = _nvapi.CanWriteFanControl ? "NVAPI manual/auto disponible" : "NVAPI solo lectura",
                    Rpm = nvState.Rpm,
                    ReportedPercent = nvState.CurrentLevel
                });
            }
            else if (_nvapi.CanUseFanControl(_gpuIndex, out _))
            {
                _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
                {
                    Key = "nvapi-legacy-control:" + _gpuIndex,
                    DisplayName = "GPU Fan",
                    Subtitle = "NVIDIA NVAPI legacy · control manual/auto",
                    Backend = UnifiedFanManager.FanBackend.Nvapi,
                    BackendIndex = 0,
                    Driver = new NvapiLegacyControlFanEndpointDriver(_nvapi, _gpuIndex),
                    CurveSupported = true,
                    CurveSupportReason = "NVAPI legacy manual/auto disponible"
                });
            }
            else if (_nvapi.CanReadLegacyTach)
            {
                _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
                {
                    Key = "nvapi-legacy-tach:" + _gpuIndex,
                    DisplayName = "GPU Tachometer",
                    Subtitle = "NVIDIA NVAPI legacy · solo lectura RPM",
                    Backend = UnifiedFanManager.FanBackend.Nvapi,
                    BackendIndex = 0,
                    Driver = new NvapiLegacyTachFanEndpointDriver(_nvapi, _gpuIndex),
                    CurveSupported = false,
                    CurveSupportReason = "Solo lectura RPM"
                });
            }

            if (_amdAdl.IsAvailable)
            {
                foreach (AmdAdlNative.Adapter adapter in _amdAdl.Adapters)
                {
                    // Fan Center only exposes AMD ADL endpoints when both manual control
                    // and a safe return-to-default path are reported by the driver.
                    if (!adapter.CanWriteFanPercent || !adapter.CanRestoreFanDefault)
                        continue;

                    _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
                    {
                        Key = "amd-adl:" + adapter.AdapterIndex + ":0",
                        DisplayName = adapter.Name + " Fan",
                        Subtitle = "AMD ADL · Overdrive " + adapter.OverdriveVersion,
                        Backend = UnifiedFanManager.FanBackend.AmdAdl,
                        BackendIndex = adapter.AdapterIndex,
                        Driver = new AmdAdlFanEndpointDriver(_amdAdl, adapter),
                        CurveSupported = true,
                        CurveSupportReason = "AMD ADL manual/auto disponible"
                    });
                }
            }

            if (_motherboard.IsOpen)
            {
                _motherboard.Refresh();

                foreach (var c in _motherboard.Controls)
                {
                    _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
                    {
                        Key = "mb:" + c.Id,
                        DisplayName = c.Name,
                        Subtitle = c.Hardware + " · PawnIO",
                        Backend = UnifiedFanManager.FanBackend.MotherboardPawn,
                        BackendIndex = c.Id,
                        Driver = new MotherboardFanEndpointDriver(_motherboard, c.Id),
                        CurveSupported = true,
                        CurveSupportReason = "PawnIO control disponible",
                        ReportedPercent = c.Sensor.Value
                    });
                }
            }

            // Physically validated Fintek profile: MSI H61M-P20 (G3) / MS-7788.
            // This is the F3 path restored on top of Sandbox/Aura; it remains additive and
            // isolated from MotherboardPawnBackend. CPUFAN1 and SYSFAN2 are confirmed.
            if (IsValidatedMsiH61FintekProfile())
            {
                try
                {
                    if (_fintekProbe.Refresh() && _fintekProbe.WriteBridgeReady)
                    {
                        AddValidatedFintekFanEndpoint(0, "CPUFAN1");
                        AddValidatedFintekFanEndpoint(2, "SYSFAN2");
                    }
                }
                catch
                {
                    // Experimental/native Fintek profile must never prevent Fan Center opening.
                }
            }

            LoadFanPreferences();

            foreach (var fan in _fanManager.Fans)
            {
                if (!fan.CurveSupported && fan.Mode == UnifiedFanManager.FanMode.Curve)
                    fan.Mode = UnifiedFanManager.FanMode.Auto;
            }

            _curveFanSelect.Items.Clear();
            foreach (var f in _fanManager.Fans)
                _curveFanSelect.Items.Add($"{f.DisplayName} — {f.Subtitle}");

            RefreshCurveSensorOptions();

            if (_curveFanSelect.Items.Count > 0)
                _curveFanSelect.SelectedIndex = 0;

            UpdateUnifiedFanTelemetry();
            BuildFanCards();
            ApplyTheme();
            foreach (var fan in _fanManager.Fans)
            {
                if (fan.Mode == UnifiedFanManager.FanMode.Manual)
                    ApplyUnifiedFanPercent(fan, fan.ManualPercent);
            }
            UpdateFanCardsVisuals();
        }

        private bool IsValidatedMsiH61FintekProfile()
        {
            string product = _boardInfo.BaseBoardProduct ?? "";
            string system = _boardInfo.SystemProductName ?? "";
            string manufacturer = (_boardInfo.BaseBoardManufacturer ?? "") + " " + (_boardInfo.SystemManufacturer ?? "");

            bool msi = manufacturer.IndexOf("MSI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       manufacturer.IndexOf("Micro-Star", StringComparison.OrdinalIgnoreCase) >= 0;
            bool board = product.IndexOf("H61M-P20", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         product.IndexOf("MS-7788", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         system.IndexOf("MS-7788", StringComparison.OrdinalIgnoreCase) >= 0;
            bool chip = (_fintekProbe.ChipName ?? "").IndexOf("F71869A", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (_fintekProbe.ChipName ?? "").IndexOf("F71811", StringComparison.OrdinalIgnoreCase) >= 0;

            return msi && board && (chip || !_fintekProbe.Detected);
        }

        private void AddValidatedFintekFanEndpoint(int channel, string displayName)
        {
            if (!_fintekProbe.Detected || !_fintekProbe.WriteBridgeReady)
                return;
            if (channel < 0 || channel >= _fintekProbe.Fans.Count)
                return;

            string chip = _fintekProbe.ChipName ?? "";
            if (chip.IndexOf("F71869A", StringComparison.OrdinalIgnoreCase) < 0 &&
                chip.IndexOf("F71811", StringComparison.OrdinalIgnoreCase) < 0)
                return;

            var probeFan = _fintekProbe.Fans[channel];
            _fanManager.Fans.Add(new UnifiedFanManager.FanEndpoint
            {
                Key = "fintek-f71869:" + channel,
                DisplayName = displayName,
                Subtitle = "Fintek F71869A/F71811 · MSI H61M-P20 G3 · validated",
                Backend = UnifiedFanManager.FanBackend.FintekNative,
                BackendIndex = channel,
                Driver = new FintekNativeFanEndpointDriver(_fintekProbe, channel),
                CurveSupported = true,
                CurveSupportReason = "Fintek control validado",
                Rpm = probeFan.DecodedRpm ?? probeFan.LhmRpm,
                ReportedPercent = probeFan.DutyPercent
            });
        }

        private void UpdateUnifiedFanTelemetry()
        {
            if (_motherboard.IsOpen)
                _motherboard.Refresh();

            foreach (var f in _fanManager.Fans)
            {
                try { f.Driver?.Refresh(f); }
                catch { }
            }
        }

        private void BuildFanCards()
        {
            _fanCards.SuspendLayout();

            foreach (Control c in _fanCards.Controls)
                c.Dispose();

            _fanCards.Controls.Clear();
            _fanCardUi.Clear();

            for (int i = 0; i < _fanManager.Fans.Count; i++)
            {
                int fanIndex = i;
                var f = _fanManager.Fans[i];

                var card = new Panel
                {
                    Width = 285,
                    Height = 175,
                    BorderStyle = BorderStyle.FixedSingle,
                    Margin = new Padding(6, 6, 6, 10),
                    Padding = new Padding(8)
                };

                var name = new Label
                {
                    Text = f.DisplayName,
                    Font = new Font("Segoe UI Semibold", 10.5F),
                    AutoEllipsis = true,
                    AutoSize = false,
                    Width = 180,
                    Height = 24,
                    Location = new Point(10, 10)
                };
                card.Controls.Add(name);

                var subtitle = new Label
                {
                    Text = f.Subtitle,
                    AutoEllipsis = true,
                    AutoSize = false,
                    Width = 255,
                    Height = 20,
                    ForeColor = SystemColors.GrayText,
                    Location = new Point(10, 35)
                };
                card.Controls.Add(subtitle);

                var rpm = new Label
                {
                    Text = "-- RPM",
                    Font = new Font("Segoe UI Semibold", 11.5F),
                    AutoSize = true,
                    Location = new Point(195, 10)
                };
                card.Controls.Add(rpm);

                var state = new Label
                {
                    Text = "Reportado: --% · Modo: Auto",
                    AutoEllipsis = true,
                    AutoSize = false,
                    Width = 255,
                    Height = 22,
                    Location = new Point(10, 62)
                };
                card.Controls.Add(state);

                var mode = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList
                };
                mode.Items.AddRange(new object[] { "Auto", "Manual", "Curva" });
                mode.SetBounds(10, 92, 82, 28);
                mode.SelectedIndex = (int)f.Mode;
                mode.SelectedIndexChanged += delegate
                {
                    if (mode.SelectedIndex < 0) return;

                    if (mode.SelectedIndex == (int)UnifiedFanManager.FanMode.Curve && !f.CurveSupported)
                    {
                        mode.SelectedIndex = (int)UnifiedFanManager.FanMode.Auto;
                        MessageBox.Show(f.DisplayName + ": " + f.CurveSupportReason, "Curva no aplicable");
                        return;
                    }

                    f.Mode = (UnifiedFanManager.FanMode)mode.SelectedIndex;

                    if (f.Mode == UnifiedFanManager.FanMode.Auto)
                        ApplyFanAuto(f);
                    else if (f.Mode == UnifiedFanManager.FanMode.Manual)
                        ApplyUnifiedFanPercent(f, f.ManualPercent);

                    SavePreferences();
                    UpdateFanCardsVisuals();
                };
                card.Controls.Add(mode);

                var slider = new TrackBar
                {
                    Minimum = 0,
                    Maximum = 100,
                    Value = Math.Clamp(f.ManualPercent, 0, 100),
                    TickFrequency = 10
                };
                slider.SetBounds(98, 87, 135, 42);
                slider.ValueChanged += delegate
                {
                    f.ManualPercent = slider.Value;
                    SavePreferences();
                    if (f.Mode == UnifiedFanManager.FanMode.Manual)
                        ApplyUnifiedFanPercent(f, slider.Value);
                };
                card.Controls.Add(slider);

                var pct = new Label
                {
                    Text = f.ManualPercent + "%",
                    Font = new Font("Segoe UI Semibold", 10F),
                    AutoSize = true,
                    Location = new Point(238, 98)
                };
                slider.ValueChanged += delegate { pct.Text = slider.Value + "%"; };
                card.Controls.Add(pct);

                var selectCurve = new Button
                {
                    Text = "Editar curva"
                };
                selectCurve.SetBounds(10, 134, 112, 28);
                selectCurve.Click += delegate
                {
                    _curveFanSelect.SelectedIndex = fanIndex;
                };
                card.Controls.Add(selectCurve);

                var backend = new Label
                {
                    Text = f.Driver != null ? f.Driver.BackendName : f.Backend.ToString(),
                    AutoSize = true,
                    ForeColor = SystemColors.GrayText,
                    Location = new Point(138, 140)
                };
                card.Controls.Add(backend);

                _fanCardUi[f.Key] = new FanCardUi
                {
                    Card = card,
                    Rpm = rpm,
                    State = state,
                    Mode = mode,
                    Slider = slider,
                    Percent = pct,
                    EditCurve = selectCurve
                };

                _fanCards.Controls.Add(card);
            }

            _fanCards.ResumeLayout(true);
        }

        private void UpdateFanCardsVisuals()
        {
            foreach (var f in _fanManager.Fans)
            {
                if (!_fanCardUi.TryGetValue(f.Key, out FanCardUi ui))
                    continue;

                string rpmText = f.Rpm.HasValue ? $"{f.Rpm.Value:0} RPM" : "-- RPM";
                string pctText = f.ReportedPercent.HasValue
                    ? f.ReportedPercent.Value.ToString("0")
                    : "--";

                if (ui.Rpm.Text != rpmText)
                    ui.Rpm.Text = rpmText;

                string stateText = $"Reportado: {pctText}% · Modo: {f.Mode}";
                if (ui.State.Text != stateText)
                    ui.State.Text = stateText;

                int modeIndex = (int)f.Mode;
                if (ui.Mode.SelectedIndex != modeIndex)
                    ui.Mode.SelectedIndex = modeIndex;

                ui.Slider.Enabled = f.Mode == UnifiedFanManager.FanMode.Manual;
                ui.EditCurve.Enabled = f.Mode == UnifiedFanManager.FanMode.Curve;

                int sliderValue = Math.Clamp(f.ManualPercent, 0, 100);
                if (ui.Slider.Value != sliderValue)
                    ui.Slider.Value = sliderValue;

                string manualText = sliderValue + "%";
                if (ui.Percent.Text != manualText)
                    ui.Percent.Text = manualText;
            }
        }

        private void LoadSelectedCurve()
        {
            int i = _curveFanSelect.SelectedIndex;
            if (i < 0 || i >= _fanManager.Fans.Count) return;

            var fan = _fanManager.Fans[i];
            _curveEditor.Points = fan.Curve;
            SelectCurveSensor(fan.TemperatureSource);
            RefreshCurvePointsUi(false);
            _curveEditor.Invalidate();
        }

        private void RefreshCurvePointsUi(bool saved)
        {
            int i = _curveFanSelect.SelectedIndex;
            if (i < 0 || i >= _fanManager.Fans.Count)
            {
                _curvePointsList.Items.Clear();
                _curveSavedValue.Text = "Sin ventilador seleccionado";
                return;
            }

            var fan = _fanManager.Fans[i];
            _curvePointsList.BeginUpdate();
            try
            {
                _curvePointsList.Items.Clear();
                int pointNumber = 1;
                foreach (var point in fan.Curve.OrderBy(x => x.Temperature))
                {
                    var item = new ListViewItem(pointNumber.ToString());
                    item.SubItems.Add(point.Temperature + " °C");
                    item.SubItems.Add(point.Percent + "%");
                    _curvePointsList.Items.Add(item);
                    pointNumber++;
                }
            }
            finally
            {
                _curvePointsList.EndUpdate();
            }

            _curveSavedValue.Text = saved ? "Guardada ahora" : "Guardada localmente";
        }

        private void RefreshCurveSensorOptions()
        {
            string selected = _curveSensorSelect.SelectedItem is TemperatureSourceOption current ? current.Key : "gpu:selected";
            _curveSensorSelect.Items.Clear();
            _curveSensorSelect.Items.Add(new TemperatureSourceOption { Key = "gpu:selected", Name = "GPU seleccionada (NVAPI/NVML/LHM)" });
            _systemTelemetry.Refresh();
            foreach (var device in _systemTelemetry.Devices)
                _curveSensorSelect.Items.Add(new TemperatureSourceOption { Key = "telemetry:" + device.Key, Name = device.Kind + ": " + device.Name });
            _curveSensorSelect.Items.Add(new TemperatureSourceOption { Key = "max:cpu-gpu", Name = "Máxima CPU/GPU disponible" });
            SelectCurveSensor(selected);
        }

        private void SelectCurveSensor(string key)
        {
            for (int i = 0; i < _curveSensorSelect.Items.Count; i++)
                if (_curveSensorSelect.Items[i] is TemperatureSourceOption option && option.Key == key)
                {
                    _curveSensorSelect.SelectedIndex = i;
                    return;
                }
            if (_curveSensorSelect.Items.Count > 0) _curveSensorSelect.SelectedIndex = 0;
        }

        private bool TryGetCurveTemperature(string source, out uint temperature)
        {
            temperature = 0;
            if (source == "gpu:selected")
            {
                uint? current = CurrentTemperature();
                if (current.HasValue) { temperature = current.Value; return true; }
                return false;
            }

            _systemTelemetry.Refresh();
            var devices = _systemTelemetry.Devices;
            if (source == "max:cpu-gpu")
            {
                var values = devices.Where(x => x.TemperatureC.HasValue).Select(x => x.TemperatureC.Value)
                    .Where(x => x > 0 && x < 200).ToList();
                uint? gpu = CurrentTemperature();
                if (gpu.HasValue) values.Add(gpu.Value);
                if (values.Count == 0) return false;
                temperature = (uint)Math.Round(values.Max());
                return true;
            }

            string key = source != null && source.StartsWith("telemetry:", StringComparison.Ordinal)
                ? source.Substring("telemetry:".Length) : "";
            var device = devices.FirstOrDefault(x => x.Key == key);
            if (device?.TemperatureC.HasValue == true && device.TemperatureC.Value > 0 && device.TemperatureC.Value < 200)
            {
                temperature = (uint)Math.Round(device.TemperatureC.Value);
                return true;
            }
            return false;
        }

        private bool ApplyUnifiedFanPercent(UnifiedFanManager.FanEndpoint f, int pct)
        {
            pct = Math.Clamp(pct, 0, 100);
            f.LastCommandPercent = pct;

            if (f.Driver != null)
                return f.Driver.SetManual(f, pct, out string _);
            return false;
        }

        private void ApplyFanAuto(UnifiedFanManager.FanEndpoint f)
        {
            f.LastCommandPercent = null;

            if (f.Driver != null)
                f.Driver.SetAuto(f, out string _);
        }

        private void SetAllFansAuto()
        {
            foreach (var f in _fanManager.Fans)
            {
                f.Mode = UnifiedFanManager.FanMode.Auto;
                ApplyFanAuto(f);
            }
            UpdateFanCardsVisuals();
        }

        private void RunFanCurves()
        {
            uint? temp = null;
            _curveSourceValue.Text = temp.HasValue ? temp.Value + " °C" : "-- °C";

            foreach (var f in _fanManager.Fans)
            {
                if (f.Mode != UnifiedFanManager.FanMode.Curve)
                    continue;

                if (!f.CurveSupported)
                    continue;

                bool hasTemperature = TryGetCurveTemperature(f.TemperatureSource, out uint curveTemperature);
                if (_curveFanSelect.SelectedIndex >= 0 &&
                    _curveFanSelect.SelectedIndex < _fanManager.Fans.Count &&
                    ReferenceEquals(_fanManager.Fans[_curveFanSelect.SelectedIndex], f))
                    _curveSourceValue.Text = hasTemperature ? curveTemperature + " °C" : "-- °C";

                int target;

                if (!hasTemperature)
                {
                    if (!_curveFailsafe.Checked)
                        continue;
                    target = 100;
                }
                else
                {
                    target = UnifiedFanManager.EvaluateCurve(f.Curve, curveTemperature);
                }

                if (!f.LastCommandPercent.HasValue ||
                    Math.Abs(f.LastCommandPercent.Value - target) >= 2)
                {
                    if (!ApplyUnifiedFanPercent(f, target))
                    {
                        f.CurveSupported = false;
                        f.CurveSupportReason = "El driver rechazó el control manual";
                        f.Mode = UnifiedFanManager.FanMode.Auto;
                    }
                }
            }
        }

        private TabPage BuildClocksTab()
        {
            var p = new TabPage("Clocks");
            _clockInfo.SetBounds(28, 25, 800, 135); _clockInfo.Font = new Font("Consolas", 10F); p.Controls.Add(_clockInfo);

            p.Controls.Add(C("Core VF offset (MHz)", 28, 190));
            _coreOffset.SetBounds(28, 215, 180, 30); _coreOffset.Minimum = -3000; _coreOffset.Maximum = 3000; _coreOffset.Increment = 5; p.Controls.Add(_coreOffset);

            p.Controls.Add(C("Memory VF offset (MHz)", 260, 190));
            _memOffset.SetBounds(260, 215, 180, 30); _memOffset.Minimum = -5000; _memOffset.Maximum = 5000; _memOffset.Increment = 5; p.Controls.Add(_memOffset);

            var query = new Button { Text = "Consultar soporte" }; query.SetBounds(28, 285, 165, 42); query.Click += delegate { LoadClockInfo(); }; p.Controls.Add(query);
            var apply = new Button { Text = "Aplicar offsets" }; apply.SetBounds(210, 285, 165, 42); apply.Click += delegate { ApplyOffsets(); }; p.Controls.Add(apply);
            var reset = new Button { Text = "Reset offsets" }; reset.SetBounds(392, 285, 165, 42); reset.Click += delegate { _coreOffset.Value = 0; _memOffset.Value = 0; ApplyOffsets(); }; p.Controls.Add(reset);

            p.Controls.Add(new Label
            {
                Text = "El control usa NVML y solo intenta escribir si la función existe. Si el producto/driver devuelve NOT_SUPPORTED, se informa sin emular soporte.",
                AutoSize = false, Size = new Size(760, 70), Location = new Point(28, 370), ForeColor = SystemColors.GrayText
            });
            return p;
        }

        private TabPage BuildMotherboardTab()
        {
            var page = new TabPage("Motherboard / PCIe");
            var tabs = new TabControl { Dock = DockStyle.Fill };

            // ---- Summary / board identity ----
            var summaryPage = new TabPage("Resumen");
            var summaryTop = new Panel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(12, 9, 12, 7) };
            summaryTop.Controls.Add(new Label
            {
                Text = "Motherboard · BIOS/UEFI · Chipset · Super I/O",
                Font = new Font("Segoe UI Semibold", 11F),
                AutoSize = true,
                Location = new Point(12, 17)
            });

            var summaryActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 290,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 1, 0, 0)
            };
            var summaryRefresh = new Button { Text = "Refrescar", Width = 120, Height = 36 };
            summaryRefresh.Click += delegate { RefreshBoardPlatformUi(); RefreshMotherboardUi(); RefreshCapabilitiesUi(); };
            var export = new Button { Text = "Exportar reporte", Width = 145, Height = 36 };
            export.Click += delegate { ExportBoardReport(); };
            summaryActions.Controls.Add(summaryRefresh);
            summaryActions.Controls.Add(export);
            summaryTop.Controls.Add(summaryActions);

            _mbInfo.Dock = DockStyle.Fill;
            _mbInfo.Multiline = true;
            _mbInfo.ReadOnly = true;
            _mbInfo.ScrollBars = ScrollBars.Both;
            _mbInfo.WordWrap = false;
            _mbInfo.Font = new Font("Consolas", 9.5F);
            _mbInfo.BackColor = SystemColors.Window;
            summaryPage.Controls.Add(_mbInfo);
            summaryPage.Controls.Add(summaryTop);

            // ---- Fan / PWM control ----
            var fanPage = new TabPage("Fans / PWM");
            var fanTop = new Panel { Dock = DockStyle.Top, Height = 275 };
            fanTop.Controls.Add(C("Control/header", 28, 22));
            _mbControl.DropDownStyle = ComboBoxStyle.DropDownList;
            _mbControl.SetBounds(28, 46, 520, 30);
            fanTop.Controls.Add(_mbControl);

            var detect = new Button { Text = "Detectar / refrescar" };
            detect.SetBounds(570, 44, 180, 34);
            detect.Click += delegate { RefreshMotherboardUi(); RefreshBoardPlatformUi(); };
            fanTop.Controls.Add(detect);

            fanTop.Controls.Add(C("PWM manual", 28, 105));
            _mbSlider.Minimum = 0;
            _mbSlider.Maximum = 100;
            _mbSlider.Value = 50;
            _mbSlider.TickFrequency = 10;
            _mbSlider.SetBounds(28, 135, 650, 50);
            _mbSlider.ValueChanged += delegate { _mbPct.Text = _mbSlider.Value + "%"; };
            fanTop.Controls.Add(_mbSlider);

            _mbPct.Text = "50%";
            _mbPct.Font = new Font("Segoe UI Semibold", 14F);
            _mbPct.SetBounds(700, 140, 80, 30);
            fanTop.Controls.Add(_mbPct);

            var apply = new Button { Text = "Aplicar manual" };
            apply.SetBounds(28, 205, 170, 42);
            apply.Click += delegate
            {
                if (_mbControl.SelectedIndex < 0) return;
                bool ok = _motherboard.SetManual(_mbControl.SelectedIndex, _mbSlider.Value, out string msg);
                MessageBox.Show(msg, ok ? "Motherboard control" : "Motherboard error");
                RefreshMotherboardUi(false);
            };
            fanTop.Controls.Add(apply);

            var auto = new Button { Text = "Volver a BIOS/AUTO" };
            auto.SetBounds(215, 205, 180, 42);
            auto.Click += delegate
            {
                if (_mbControl.SelectedIndex < 0) return;
                bool ok = _motherboard.SetDefault(_mbControl.SelectedIndex, out string msg);
                MessageBox.Show(msg, ok ? "Motherboard control" : "Motherboard error");
                RefreshMotherboardUi(false);
            };
            fanTop.Controls.Add(auto);

            var allAuto = new Button { Text = "Todos a AUTO" };
            allAuto.SetBounds(412, 205, 160, 42);
            allAuto.Click += delegate { _motherboard.RestoreAllDefault(); RefreshMotherboardUi(false); };
            fanTop.Controls.Add(allAuto);

            _mbStatus.Dock = DockStyle.Fill;
            _mbStatus.Multiline = true;
            _mbStatus.ScrollBars = ScrollBars.Both;
            _mbStatus.WordWrap = false;
            _mbStatus.ReadOnly = true;
            _mbStatus.Font = new Font("Consolas", 9F);
            _mbStatus.BackColor = SystemColors.Window;
            fanPage.Controls.Add(_mbStatus);
            fanPage.Controls.Add(fanTop);

            // ---- Super I/O / Embedded Controller discovery ----
            var superIoPage = new TabPage("Super I/O / EC");
            var superIoTop = new Panel { Dock = DockStyle.Top, Height = 62, Padding = new Padding(12, 8, 12, 8) };
            _superIoSummary.Text = "Super I/O / EC sin sondear";
            _superIoSummary.AutoSize = true;
            _superIoSummary.Font = new Font("Segoe UI Semibold", 10F);
            _superIoSummary.Location = new Point(12, 20);
            superIoTop.Controls.Add(_superIoSummary);

            var superIoActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 685,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 1, 0, 0)
            };
            var superIoRefresh = new Button { Text = "Sondear / refrescar", Width = 160, Height = 38 };
            superIoRefresh.Click += delegate { RefreshSuperIoUi(true); RefreshCapabilitiesUi(); };
            var superIoRaw = new Button { Text = "Ver raw", Width = 120, Height = 38 };
            superIoRaw.Click += delegate
            {
                _superIoRawView = !_superIoRawView;
                superIoRaw.Text = _superIoRawView ? "Ver detalles" : "Ver raw";
                RefreshSuperIoDetails();
            };
            var superIoExport = new Button { Text = "Exportar probe", Width = 150, Height = 38 };
            superIoExport.Click += delegate { ExportSuperIoReport(); };
            var oemEcLab = new Button { Text = "OEM / EC Lab", Width = 145, Height = 38 };
            oemEcLab.Click += delegate
            {
                using var lab = new OemEcLabForm(_boardInfo, _oemEc, _acpiEc);
                lab.ShowDialog(this);
            };
            superIoActions.Controls.Add(superIoRefresh);
            superIoActions.Controls.Add(superIoRaw);
            superIoActions.Controls.Add(superIoExport);
            superIoActions.Controls.Add(oemEcLab);
            superIoTop.Controls.Add(superIoActions);

            var superIoLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(0)
            };
            superIoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58F));
            superIoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));

            _superIoList.Dock = DockStyle.Fill;
            _superIoList.View = View.Details;
            _superIoList.FullRowSelect = true;
            _superIoList.GridLines = true;
            _superIoList.HideSelection = false;
            _superIoList.Columns.Add("Vendor", 120);
            _superIoList.Columns.Add("Chip / device", 245);
            _superIoList.Columns.Add("Type", 125);
            _superIoList.Columns.Add("Chip ID", 100);
            _superIoList.Columns.Add("CFG / HWM", 185);
            _superIoList.Columns.Add("Temp", 58);
            _superIoList.Columns.Add("Fan", 58);
            _superIoList.Columns.Add("PWM", 58);
            _superIoList.Columns.Add("Volt", 58);
            _superIoList.Columns.Add("Identifier", 280);
            _superIoList.SelectedIndexChanged += delegate { RefreshSuperIoDetails(); };

            _superIoDetails.Dock = DockStyle.Fill;
            _superIoDetails.Multiline = true;
            _superIoDetails.ReadOnly = true;
            _superIoDetails.ScrollBars = ScrollBars.Both;
            _superIoDetails.WordWrap = false;
            _superIoDetails.Font = new Font("Consolas", 9F);
            _superIoDetails.BackColor = SystemColors.Window;
            _superIoDetails.Text = "La capa Super I/O Probe es de solo lectura. Selecciona un nodo para ver sensores y datos de identificación.";

            superIoLayout.Controls.Add(_superIoList, 0, 0);
            superIoLayout.Controls.Add(_superIoDetails, 0, 1);
            superIoPage.Controls.Add(superIoLayout);
            superIoPage.Controls.Add(superIoTop);

            // ---- Hardware Sandbox -------------------------------------------------
            // Recipe-driven experimental area. Recipes can change register parameters without
            // recompiling VYRON. Stable Fan Center / motherboard backends are not replaced.
            var fintekPage = new TabPage("Sandbox");

            var sandboxTop = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 92,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoScroll = false,
                Padding = new Padding(10, 8, 10, 5)
            };

            Button sandboxLoad = new Button { Text = "Cargar receta", Width = 125, Height = 34 };
            sandboxLoad.Click += delegate { LoadSandboxRecipeDialog(); };
            Button sandboxReload = new Button { Text = "Recargar", Width = 105, Height = 34 };
            sandboxReload.Click += delegate
            {
                _sandbox.RestoreSession(out string _);
                if (_sandbox.Reload(out string msg))
                {
                    SetSandboxRecipeUiState(true);
                    BuildSandboxChannels();
                    RefreshSandboxUi(true);
                }
                else MessageBox.Show(msg, "Sandbox");
            };
            Button sandboxRefresh = new Button { Text = "Leer / refrescar", Width = 135, Height = 34 };
            sandboxRefresh.Click += delegate { RefreshSandboxUi(true); };
            Button sandboxRestore = new Button { Text = "Restaurar sesión", Width = 135, Height = 34 };
            sandboxRestore.Click += delegate
            {
                bool ok = _sandbox.RestoreSession(out string msg);
                RefreshSandboxUi(true);
                MessageBox.Show(msg, ok ? "Sandbox restore" : "Sandbox restore - revisar");
            };
            Button sandboxRaw = new Button { Text = "RAW HEX", Width = 100, Height = 34 };
            sandboxRaw.Click += delegate
            {
                if (_sandboxView != "raw") _sandbox.CaptureLive(out string _);
                _sandboxView = _sandboxView == "raw" ? "summary" : "raw";
                RefreshSandboxText();
            };
            Button sandboxDump = new Button { Text = "Volcado", Width = 100, Height = 34 };
            sandboxDump.Click += delegate { ExportSandboxDump(); };
            Button sandboxBaseline = new Button { Text = "Capturar base", Width = 125, Height = 34 };
            sandboxBaseline.Click += delegate
            {
                if (_sandbox.CaptureBaseline(out string msg))
                {
                    _sandboxView = "summary";
                    RefreshSandboxUi(false);
                }
                else MessageBox.Show(msg, "Sandbox baseline");
            };
            Button sandboxDiff = new Button { Text = "Comparar / Diff", Width = 125, Height = 34 };
            sandboxDiff.Click += delegate
            {
                _sandbox.CaptureLive(out string _);
                _sandboxView = "diff";
                RefreshSandboxText();
            };

            sandboxTop.Controls.Add(sandboxLoad);
            sandboxTop.Controls.Add(sandboxReload);
            sandboxTop.Controls.Add(sandboxRefresh);
            sandboxTop.Controls.Add(sandboxRestore);
            sandboxTop.Controls.Add(sandboxRaw);
            sandboxTop.Controls.Add(sandboxDump);
            sandboxTop.Controls.Add(sandboxBaseline);
            sandboxTop.Controls.Add(sandboxDiff);

            _sandboxRecipeActionButtons.Clear();
            _sandboxRecipeActionButtons.AddRange(new[]
            {
                sandboxReload, sandboxRefresh, sandboxRestore, sandboxRaw,
                sandboxDump, sandboxBaseline, sandboxDiff
            });

            _sandboxRecipePanel.Dock = DockStyle.Top;
            _sandboxRecipePanel.Height = 34;
            _sandboxRecipePanel.Padding = new Padding(12, 5, 12, 3);
            _sandboxRecipeLabel.Text = "Sandbox: sin receta cargada";
            _sandboxRecipeLabel.AutoSize = true;
            _sandboxRecipeLabel.Font = new Font("Segoe UI Semibold", 9.5F);
            _sandboxRecipeLabel.Location = new Point(12, 7);
            _sandboxRecipePanel.Controls.Add(_sandboxRecipeLabel);

            _sandboxRawPanel.Dock = DockStyle.Top;
            _sandboxRawPanel.Height = 56;
            _sandboxRawPanel.FlowDirection = FlowDirection.LeftToRight;
            _sandboxRawPanel.WrapContents = false;
            _sandboxRawPanel.Padding = new Padding(10, 8, 10, 6);
            _sandboxRawPanel.Controls.Add(new Label { Text = "Registro HEX:", AutoSize = true, Margin = new Padding(3, 9, 4, 0) });
            _sandboxRegAddress.Hexadecimal = true;
            _sandboxRegAddress.Minimum = 0;
            _sandboxRegAddress.Maximum = 0xFFFF;
            _sandboxRegAddress.Width = 72;
            _sandboxRegAddress.ValueChanged += delegate { UpdateSandboxRawWriteAvailability(); };
            _sandboxRawPanel.Controls.Add(_sandboxRegAddress);
            _sandboxRawPanel.Controls.Add(new Label { Text = "Valor HEX:", AutoSize = true, Margin = new Padding(14, 9, 4, 0) });
            _sandboxRegValue.Hexadecimal = true;
            _sandboxRegValue.Minimum = 0;
            _sandboxRegValue.Maximum = 0xFF;
            _sandboxRegValue.Width = 72;
            _sandboxRawPanel.Controls.Add(_sandboxRegValue);

            Button sandboxReadReg = new Button { Text = "Leer", Width = 90, Height = 32, Margin = new Padding(12, 0, 3, 0) };
            sandboxReadReg.Click += delegate
            {
                ushort address = (ushort)_sandboxRegAddress.Value;
                if (_sandbox.ReadRegister(address, out byte value, out string msg))
                {
                    _sandboxRegValue.Value = value;
                    _sandboxView = "summary";
                    RefreshSandboxUi(false);
                }
                else MessageBox.Show(msg, "Sandbox RAW read");
            };
            _sandboxRawWriteButton.Text = "Escribir";
            _sandboxRawWriteButton.Width = 95;
            _sandboxRawWriteButton.Height = 32;
            _sandboxRawWriteButton.Enabled = false;
            _sandboxRawWriteButton.Click += delegate
            {
                ushort address = (ushort)_sandboxRegAddress.Value;
                byte value = (byte)_sandboxRegValue.Value;
                bool ok = _sandbox.WriteRegister(address, value, out byte rb, out string msg);
                RefreshSandboxUi(true);
                if (!ok) MessageBox.Show(msg, "Sandbox RAW write - revisar");
            };
            _sandboxRawPanel.Controls.Add(sandboxReadReg);
            _sandboxRawPanel.Controls.Add(_sandboxRawWriteButton);
            _sandboxRawPanel.Controls.Add(new Label
            {
                Text = "RAW write solo si la receta permite ese registro; siempre se guarda backup.",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(16, 9, 0, 0)
            });

            _sandboxChannelPanel.Dock = DockStyle.Top;
            _sandboxChannelPanel.Height = 205;
            _sandboxChannelPanel.FlowDirection = FlowDirection.LeftToRight;
            _sandboxChannelPanel.WrapContents = false;
            _sandboxChannelPanel.AutoScroll = true;
            _sandboxChannelPanel.Padding = new Padding(8, 6, 8, 6);

            _fintekProbeText.Dock = DockStyle.Fill;
            _fintekProbeText.Multiline = true;
            _fintekProbeText.ReadOnly = true;
            _fintekProbeText.ScrollBars = ScrollBars.Both;
            _fintekProbeText.WordWrap = false;
            _fintekProbeText.Font = new Font("Consolas", 9F);
            _fintekProbeText.BackColor = SystemColors.Window;
            _fintekProbeText.Text =
                "VYRON Hardware Sandbox\r\n\r\n" +
                "Carga un archivo *.gpulab.json para probar parámetros sin recompilar el programa. " +
                "Las escrituras quedan limitadas por target + allowlist de la receta y cada registro modificado guarda su valor original para Restaurar sesión.";

            fintekPage.Controls.Add(_fintekProbeText);
            fintekPage.Controls.Add(_sandboxChannelPanel);
            fintekPage.Controls.Add(_sandboxRawPanel);
            fintekPage.Controls.Add(_sandboxRecipePanel);
            fintekPage.Controls.Add(sandboxTop);

            // Sandbox always starts empty. Recipe-specific UI is created only after an explicit load.
            SetSandboxRecipeUiState(false);

            // ---- PCI / PCI Express ----
            var pciePage = new TabPage("PCI Express");
            var pcieTop = new Panel { Dock = DockStyle.Top, Height = 62, Padding = new Padding(12, 8, 12, 8) };
            _pcieSummary.Text = "PCI/PCIe sin detectar";
            _pcieSummary.AutoSize = true;
            _pcieSummary.Font = new Font("Segoe UI Semibold", 10F);
            _pcieSummary.Location = new Point(12, 20);
            pcieTop.Controls.Add(_pcieSummary);

            var pcieActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 390,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 1, 0, 0)
            };
            _pcieInternalToggle.Text = "Mostrar internos";
            _pcieInternalToggle.Width = 180;
            _pcieInternalToggle.Height = 38;
            _pcieInternalToggle.Click += delegate
            {
                _pcieShowInternal = !_pcieShowInternal;
                RefreshPcieListFromCache();
            };
            var pcieRefresh = new Button { Text = "Refrescar ahora", Width = 180, Height = 38 };
            pcieRefresh.Click += delegate { RefreshPcieUi(); };
            pcieActions.Controls.Add(_pcieInternalToggle);
            pcieActions.Controls.Add(pcieRefresh);
            pcieTop.Controls.Add(pcieActions);

            _pcieList.Dock = DockStyle.Fill;
            _pcieList.View = View.Details;
            _pcieList.FullRowSelect = true;
            _pcieList.GridLines = true;
            _pcieList.HideSelection = false;
            _pcieList.Columns.Add("Device", 305);
            _pcieList.Columns.Add("Vendor", 155);
            _pcieList.Columns.Add("Type", 185);
            _pcieList.Columns.Add("Current link", 175);
            _pcieList.Columns.Add("Maximum link", 175);
            _pcieList.Columns.Add("Location", 190);
            _pcieList.Columns.Add("PCI ID", 150);
            pciePage.Controls.Add(_pcieList);
            pciePage.Controls.Add(pcieTop);

            tabs.TabPages.Add(summaryPage);
            tabs.TabPages.Add(fanPage);
            tabs.TabPages.Add(superIoPage);
            tabs.TabPages.Add(pciePage);
            page.Controls.Add(tabs);
            return page;
        }

        private void RefreshMotherboardUi(bool rebuildList = true)
        {
            if (!_motherboard.IsOpen)
            {
                _mbStatus.Text =
                    "Motherboard sensor/control backend no disponible.\r\n" +
                    "La identificación de placa y PCIe puede seguir funcionando.\r\n" +
                    "PawnIO no está disponible. Instálalo por separado si necesitas funciones Super I/O; revisa Diagnostics > Dependencies.";
                return;
            }

            _motherboard.Refresh();

            if (rebuildList)
            {
                int old = _mbControl.SelectedIndex;
                _mbControl.Items.Clear();

                foreach (var c in _motherboard.Controls)
                    _mbControl.Items.Add($"[{c.Id}] {c.Hardware} / {c.Name}");

                if (_mbControl.Items.Count > 0)
                    _mbControl.SelectedIndex = old >= 0 && old < _mbControl.Items.Count ? old : 0;
            }

            _mbStatus.Text = _motherboard.StatusText();
        }

        private void RefreshBoardPlatformUi()
        {
            _boardInfo.Refresh();
            _pcie.Refresh();
            if (_motherboard.IsOpen) _motherboard.Refresh();
            _mbInfo.Text = _boardInfo.StatusText(_pcie, _motherboard);
            RefreshPcieListFromCache();
        }

        private void RefreshSuperIoUi(bool deepProbe = true)
        {
            _superIo.Refresh(deepProbe);

            _superIoList.BeginUpdate();
            _superIoList.Items.Clear();
            foreach (var n in _superIo.Nodes)
            {
                var item = new ListViewItem(n.Vendor);
                item.SubItems.Add(n.Name);
                item.SubItems.Add(n.Kind);
                item.SubItems.Add(n.ChipId);
                item.SubItems.Add(n.PortSummary);
                item.SubItems.Add(n.Temperatures.ToString());
                item.SubItems.Add(n.Fans.ToString());
                item.SubItems.Add(n.Controls.ToString());
                item.SubItems.Add(n.Voltages.ToString());
                item.SubItems.Add(n.Identifier);
                item.Tag = n;
                _superIoList.Items.Add(item);
            }
            _superIoList.EndUpdate();

            int superIoCount = _superIo.Nodes.Count(n => n.Kind.Equals("SuperIO", StringComparison.OrdinalIgnoreCase));
            int ecCount = _superIo.Nodes.Count(n => n.Kind.Equals("EmbeddedController", StringComparison.OrdinalIgnoreCase));
            int unknownCount = _superIo.Nodes.Count(n => n.Kind.Equals("LowLevelProbe", StringComparison.OrdinalIgnoreCase));
            _superIoSummary.Text = $"{superIoCount} Super I/O · {ecCount} EC · {unknownCount} probes parciales · read-only · {_superIo.LastRefresh:HH:mm:ss}";

            if (_superIoList.Items.Count > 0)
            {
                _superIoList.Items[0].Selected = true;
                _superIoList.Items[0].Focused = true;
            }
            RefreshSuperIoDetails();
        }

        private void RefreshSuperIoDetails()
        {
            if (_superIoRawView)
            {
                _superIoDetails.Text = _superIo.RawStatusText();
                return;
            }

            SuperIoProbeBackend.ProbeNode node = null;
            if (_superIoList.SelectedItems.Count > 0)
                node = _superIoList.SelectedItems[0].Tag as SuperIoProbeBackend.ProbeNode;
            _superIoDetails.Text = node != null ? _superIo.DetailsText(node) : _superIo.StatusText(false);
        }

        private void ExportSuperIoReport()
        {
            try
            {
                _superIo.Refresh(true);
                using var dialog = new SaveFileDialog
                {
                    Filter = "Text report (*.txt)|*.txt|All files (*.*)|*.*",
                    FileName = $"VYRON_SuperIOProbe_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                    Title = "Export VYRON Super I/O / EC read-only probe"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string text = _superIo.StatusText(true) + Environment.NewLine + Environment.NewLine + _superIo.RawStatusText();
                File.WriteAllText(dialog.FileName, text, Encoding.UTF8);
                MessageBox.Show("Probe guardado en:\r\n" + dialog.FileName, "VYRON Super I/O Probe");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error exportando Super I/O probe");
            }
        }

        private void LoadSandboxRecipeDialog()
        {
            try
            {
                using var dialog = new OpenFileDialog
                {
                    Filter = "VYRON Sandbox recipe (*.gpulab.json)|*.gpulab.json|JSON (*.json)|*.json|All files (*.*)|*.*",
                    Title = "Cargar receta VYRON Hardware Sandbox",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                // A recipe switch never inherits writes from the previous recipe.
                _sandbox.RestoreSession(out string _);
                if (!_sandbox.LoadRecipe(dialog.FileName, out string msg))
                {
                    MessageBox.Show(msg, "Sandbox - receta inválida");
                    return;
                }

                SetSandboxRecipeUiState(true);
                BuildSandboxChannels();
                RefreshSandboxUi(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Sandbox");
            }
        }

        private void TryLoadDefaultSandboxRecipe()
        {
            // Intentionally disabled in S1.1. Sandbox must always start empty.
            // Recipes are loaded only by explicit user action.
        }

        private void SetSandboxRecipeUiState(bool loaded)
        {
            _sandboxRecipePanel.Visible = loaded;
            _sandboxRawPanel.Visible = loaded;
            bool hasDynamicRecipeControls = loaded && _sandbox.Recipe != null &&
                ((_sandbox.Recipe.Channels?.Count ?? 0) > 0 || (_sandbox.Recipe.RgbControls?.Count ?? 0) > 0);
            _sandboxChannelPanel.Visible = hasDynamicRecipeControls;
            _fintekProbeText.Visible = loaded;

            foreach (Button button in _sandboxRecipeActionButtons)
                button.Enabled = loaded;

            if (!loaded)
            {
                _fintekLiveTimer.Stop();
                _sandboxRawWriteButton.Enabled = false;
                _sandboxChannelPanel.Controls.Clear();
                _sandboxChannelUi.Clear();
                _sandboxRgbUi.Clear();
                _sandboxRecipeLabel.Text = "Sandbox: sin receta cargada";
            }
        }

        private void BuildSandboxChannels()
        {
            _sandboxChannelPanel.SuspendLayout();
            _sandboxChannelPanel.Controls.Clear();
            _sandboxChannelUi.Clear();
            _sandboxRgbUi.Clear();

            if (_sandbox.Recipe == null)
            {
                _sandboxChannelPanel.ResumeLayout();
                return;
            }

            for (int i = 0; i < _sandbox.Recipe.Channels.Count; i++)
            {
                int channelIndex = i;
                SandboxChannelRecipe recipeChannel = _sandbox.Recipe.Channels[i];
                var ui = new SandboxChannelUi();
                ui.Box = new GroupBox
                {
                    Text = recipeChannel.Name,
                    Width = 335,
                    Height = 180,
                    Margin = new Padding(8)
                };
                ui.Rpm = new Label { Text = "RPM: --", AutoSize = true, Location = new Point(14, 28), Font = new Font("Segoe UI Semibold", 10F) };
                ui.Duty = new Label { Text = "Duty: --", AutoSize = true, Location = new Point(145, 29) };
                ui.Mode = new Label { Text = "Modo: --", AutoSize = true, Location = new Point(14, 53), ForeColor = SystemColors.GrayText };
                ui.Slider = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, Value = 50 };
                ui.Slider.SetBounds(10, 76, 240, 45);
                ui.Percent = new Label { Text = "50%", AutoSize = true, Location = new Point(265, 86), Font = new Font("Segoe UI Semibold", 10F) };
                ui.Apply = new Button { Text = "Aplicar receta", Enabled = false };
                ui.Apply.SetBounds(14, 127, 150, 34);
                Button read = new Button { Text = "Leer", Width = 125, Height = 34 };
                read.SetBounds(175, 127, 125, 34);

                ui.Slider.Scroll += delegate { ui.Percent.Text = ui.Slider.Value + "%"; };
                ui.Apply.Click += delegate
                {
                    bool ok = _sandbox.ApplyChannelPercent(channelIndex, ui.Slider.Value, out string msg);
                    RefreshSandboxUi(true);
                    if (!ok) MessageBox.Show(msg, "Sandbox control - revisar");
                };
                read.Click += delegate { RefreshSandboxUi(true); };

                ui.Box.Controls.Add(ui.Rpm);
                ui.Box.Controls.Add(ui.Duty);
                ui.Box.Controls.Add(ui.Mode);
                ui.Box.Controls.Add(ui.Slider);
                ui.Box.Controls.Add(ui.Percent);
                ui.Box.Controls.Add(ui.Apply);
                ui.Box.Controls.Add(read);
                _sandboxChannelPanel.Controls.Add(ui.Box);
                _sandboxChannelUi.Add(ui);
            }

            for (int i = 0; i < _sandbox.Recipe.RgbControls.Count; i++)
            {
                int rgbIndex = i;
                SandboxRgbRecipe recipeRgb = _sandbox.Recipe.RgbControls[i];
                var ui = new SandboxRgbUi();
                ui.Box = new GroupBox
                {
                    Text = recipeRgb.Name,
                    Width = 390,
                    Height = 180,
                    Margin = new Padding(8)
                };
                ui.Device = new Label
                {
                    Text = "Aura: esperando detección...",
                    AutoSize = true,
                    Location = new Point(14, 27),
                    Font = new Font("Segoe UI Semibold", 9.5F)
                };
                ui.State = new Label
                {
                    Text = "Estado: --",
                    AutoSize = true,
                    Location = new Point(14, 52),
                    ForeColor = SystemColors.GrayText
                };
                ui.Mode = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(14, 80),
                    Width = 155
                };
                foreach (SandboxAuraModeRecipe mode in recipeRgb.Modes) ui.Mode.Items.Add(mode);
                if (ui.Mode.Items.Count > 1) ui.Mode.SelectedIndex = 1; // Static is the safe first test in the bundled recipe.
                else if (ui.Mode.Items.Count > 0) ui.Mode.SelectedIndex = 0;

                ui.Color = new Button { Text = "Color", BackColor = Color.Red, Width = 90, Height = 30 };
                ui.Color.SetBounds(182, 79, 90, 30);
                ui.Color.Click += delegate
                {
                    using var dialog = new ColorDialog { Color = ui.SelectedColor, FullOpen = true };
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        ui.SelectedColor = dialog.Color;
                        ui.Color.BackColor = dialog.Color;
                        ui.Color.ForeColor = dialog.Color.GetBrightness() < 0.45f ? Color.White : Color.Black;
                    }
                };

                ui.Apply = new Button { Text = "Aplicar Aura", Width = 145, Height = 34, Enabled = false };
                ui.Apply.SetBounds(14, 127, 145, 34);
                ui.Read = new Button { Text = "Leer", Width = 105, Height = 34 };
                ui.Read.SetBounds(170, 127, 105, 34);

                ui.Apply.Click += delegate
                {
                    if (ui.Mode.SelectedItem is not SandboxAuraModeRecipe selectedMode)
                    {
                        MessageBox.Show("Selecciona un modo Aura.", "Sandbox Aura");
                        return;
                    }
                    Color c = ui.SelectedColor;
                    bool ok = _sandbox.ApplyRgbControl(rgbIndex, c.R, c.G, c.B, (byte)selectedMode.Value, out string msg);
                    RefreshSandboxUi(true);
                    if (!ok) MessageBox.Show(msg, "Sandbox Aura - revisar");
                };
                ui.Read.Click += delegate { RefreshSandboxUi(true); };

                ui.Box.Controls.Add(ui.Device);
                ui.Box.Controls.Add(ui.State);
                ui.Box.Controls.Add(ui.Mode);
                ui.Box.Controls.Add(ui.Color);
                ui.Box.Controls.Add(ui.Apply);
                ui.Box.Controls.Add(ui.Read);
                _sandboxChannelPanel.Controls.Add(ui.Box);
                _sandboxRgbUi.Add(ui);
            }

            _sandboxChannelPanel.ResumeLayout();
        }

        private void RefreshSandboxUi(bool captureLive)
        {
            try
            {
                if (_sandbox.Recipe == null)
                {
                    SetSandboxRecipeUiState(false);
                    return;
                }

                SetSandboxRecipeUiState(true);
                _sandboxRegAddress.Maximum = _sandbox.IsAuraProvider ? 0xFFFF : 0xFF;

                // Target discovery is provider-specific. Fintek reuses the stable LHM instance;
                // Aura temporarily uses PawnIO PIIX4 and restores the previous SMBus port.
                if (!_sandbox.TargetMatches(out string _))
                    _sandbox.RefreshTarget(out string _);

                if (captureLive)
                    _sandbox.CaptureTelemetry(out string _);

                _sandbox.TargetMatches(out string targetMessage);
                string snapshot = (_sandbox.IsAuraProvider ? _sandbox.LastAuraRegisters != null : _sandbox.LastRegisters != null)
                    ? _sandbox.LastSnapshot.ToString("HH:mm:ss")
                    : "--:--:--";
                _sandboxRecipeLabel.Text = $"Sandbox: {_sandbox.Recipe.Name} · {targetMessage} · {snapshot}";

                var states = _sandbox.ReadChannelStates();
                for (int i = 0; i < _sandboxChannelUi.Count; i++)
                {
                    SandboxChannelUi ui = _sandboxChannelUi[i];
                    if (i >= states.Count)
                    {
                        ui.Rpm.Text = "RPM: --";
                        ui.Duty.Text = "Duty: --";
                        ui.Mode.Text = "Modo: --";
                        ui.Apply.Enabled = false;
                        continue;
                    }
                    SandboxChannelState state = states[i];
                    ui.Rpm.Text = $"RPM: {state.Rpm:0}";
                    ui.Duty.Text = $"Duty: {state.DutyPercent:0.0}% · 0x{state.PwmByte:X2}";
                    ui.Mode.Text = $"Modo: {state.ModeText}";
                    if (!ui.Slider.Focused)
                    {
                        int duty = Math.Clamp((int)Math.Round(state.DutyPercent), 0, 100);
                        ui.Slider.Value = duty;
                        ui.Percent.Text = duty + "%";
                    }
                    ui.Apply.Enabled = _sandbox.CanWrite(out string _);
                }

                var rgbStates = _sandbox.ReadRgbStates();
                for (int i = 0; i < _sandboxRgbUi.Count; i++)
                {
                    SandboxRgbUi ui = _sandboxRgbUi[i];
                    if (i >= rgbStates.Count)
                    {
                        ui.Device.Text = "Aura: no detectado";
                        ui.State.Text = "Estado: --";
                        ui.Apply.Enabled = false;
                        continue;
                    }
                    SandboxRgbState state = rgbStates[i];
                    ui.Device.Text = $"Aura: {state.DeviceName} · LEDs/ch: {state.LedCount}";
                    ui.State.Text = $"Estado: {state.ModeName} · RGB({state.Red},{state.Green},{state.Blue}) · speed 0x{state.Speed:X2}";
                    ui.SelectedColor = Color.FromArgb(state.Red, state.Green, state.Blue);
                    ui.Color.BackColor = ui.SelectedColor;
                    ui.Color.ForeColor = ui.SelectedColor.GetBrightness() < 0.45f ? Color.White : Color.Black;
                    if (!ui.Mode.DroppedDown)
                    {
                        for (int m = 0; m < ui.Mode.Items.Count; m++)
                        {
                            if (ui.Mode.Items[m] is SandboxAuraModeRecipe mode && mode.Value == state.Mode)
                            {
                                ui.Mode.SelectedIndex = m;
                                break;
                            }
                        }
                    }
                    ui.Apply.Enabled = _sandbox.CanWrite(out string _);
                }

                UpdateSandboxRawWriteAvailability();
                _fintekLiveTimer.Stop();
                if (!_sandbox.IsEcProvider && _sandbox.Recipe.PollMs >= 250 && _sandbox.Recipe.PollMs <= 10000)
                {
                    _fintekLiveTimer.Interval = _sandbox.Recipe.PollMs;
                    _fintekLiveTimer.Start();
                }
                RefreshSandboxText();
            }
            catch (Exception ex)
            {
                _fintekProbeText.Text = "Sandbox error (stable Fan Center unaffected):\r\n" + ex;
            }
        }

        private void RefreshFintekLiveUi()
        {
            // Historical timer name retained to avoid touching unrelated timer wiring.
            RefreshSandboxUi(true);
        }

        private void UpdateSandboxRawWriteAvailability()
        {
            if (_sandbox.Recipe == null)
            {
                _sandboxRawWriteButton.Enabled = false;
                return;
            }
            ushort address = (ushort)_sandboxRegAddress.Value;
            _sandboxRawWriteButton.Enabled = _sandbox.CanWrite(out string _) && _sandbox.IsWriteAllowed(address);
        }

        private void RefreshSandboxText()
        {
            _fintekProbeText.Text = _sandboxView switch
            {
                "raw" => _sandbox.RawHexText(),
                "diff" => _sandbox.BaselineDiffText(),
                _ => _sandbox.SummaryText()
            };
        }

        private void ExportSandboxDump()
        {
            try
            {
                _sandbox.CaptureLive(out string _);
                RefreshSandboxText();
                using var dialog = new SaveFileDialog
                {
                    Filter = "Text dump (*.txt)|*.txt|All files (*.*)|*.*",
                    FileName = $"VYRON_SandboxDump_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                    Title = "Export VYRON Hardware Sandbox dump"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, _sandbox.FullDumpText(), Encoding.UTF8);
                MessageBox.Show("Volcado Sandbox guardado en:\r\n" + dialog.FileName, "VYRON Sandbox");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error exportando Sandbox");
            }
        }

        private void RefreshPcieUi()
        {
            _pcie.Refresh();
            RefreshPcieListFromCache();
            _mbInfo.Text = _boardInfo.StatusText(_pcie, _motherboard);
        }

        private void RefreshPcieListFromCache()
        {
            _pcieList.BeginUpdate();
            _pcieList.Items.Clear();

            var visible = _pcieShowInternal
                ? _pcie.Devices.ToList()
                : _pcie.Devices.Where(d => d.IsCompactVisible).ToList();

            foreach (var d in visible)
            {
                var item = new ListViewItem(d.Name);
                item.SubItems.Add(d.Manufacturer);
                item.SubItems.Add(d.DeviceTypeText);
                item.SubItems.Add(d.CurrentLinkText);
                item.SubItems.Add(d.MaxLinkText);
                item.SubItems.Add(d.Location);
                item.SubItems.Add(d.VendorDeviceId);
                item.Tag = d;
                _pcieList.Items.Add(item);
            }
            _pcieList.EndUpdate();

            int hidden = Math.Max(0, _pcie.Devices.Count - visible.Count);
            _pcieInternalToggle.Text = _pcieShowInternal
                ? "Ocultar internos"
                : $"Mostrar internos ({hidden})";
            _pcieSummary.Text = $"{_pcie.Devices.Count} PCI devices · {_pcie.PcieDevices.Count} con enlace · {visible.Count} visibles · LIVE 1 s · {_pcie.LastRefresh:HH:mm:ss}";
        }

        private void RefreshPcieLive()
        {
            // NVML/NVAPI can still provide a live value even when Windows temporarily
            // fails to refresh the PCI property set. Do not discard that native reading.
            bool windowsRefreshOk = _pcie.RefreshLinkStates();
            ApplyNativeGpuPcieLink();

            // No reconstruir la lista: solo actualizar los valores dinámicos.
            _pcieList.BeginUpdate();
            foreach (ListViewItem item in _pcieList.Items)
            {
                if (item.Tag is not PciExpressBackend.PciDeviceInfo d) continue;
                if (item.SubItems.Count > 3) item.SubItems[3].Text = d.CurrentLinkText;
                if (item.SubItems.Count > 4) item.SubItems[4].Text = d.MaxLinkText;
            }
            _pcieList.EndUpdate();

            int visibleCount = _pcieList.Items.Count;
            _pcieSummary.Text = $"{_pcie.Devices.Count} PCI devices · {_pcie.PcieDevices.Count} con enlace · {visibleCount} visibles · LIVE 1 s · {_pcie.LastRefresh:HH:mm:ss}";

            // The GPU / CPU tab also reflects the link updated without reenumerating everything.
            var gpuDevice = _pcie.FindLikelyDisplayDevice(_name.Text);
            _gpuPcieCurrent.Text = gpuDevice?.CurrentLinkText ?? "--";
            _gpuPcieMax.Text = gpuDevice?.MaxLinkText ?? "--";

            if (!windowsRefreshOk && gpuDevice == null)
                return;
        }

        private string BuildBoardReport()
        {
            _boardInfo.Refresh();
            _pcie.Refresh();
            if (_motherboard.IsOpen) _motherboard.Refresh();

            var sb = new StringBuilder();
            sb.AppendLine("VYRON 1.0.3 - BOARD DIAGNOSTIC REPORT");
            sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
            sb.AppendLine(_boardInfo.StatusText(_pcie, _motherboard));
            sb.AppendLine();
            sb.AppendLine(_motherboard.IsOpen ? _motherboard.StatusText() : "=== MOTHERBOARD SENSORS / CONTROL ===\r\nUnavailable: " + _motherboard.LastError);
            sb.AppendLine();
            _superIo.Refresh(true);
            sb.AppendLine(_superIo.StatusText(true));
            sb.AppendLine();
            sb.AppendLine(_superIo.RawStatusText());
            sb.AppendLine();
            sb.AppendLine(_pcie.StatusText(false));
            return sb.ToString();
        }

        private void ExportBoardReport()
        {
            try
            {
                using var dialog = new SaveFileDialog
                {
                    Filter = "Text report (*.txt)|*.txt|All files (*.*)|*.*",
                    FileName = $"VYRON_BoardReport_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                    Title = "Export VYRON board diagnostic report"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, BuildBoardReport(), Encoding.UTF8);
                MessageBox.Show("Reporte guardado en:\r\n" + dialog.FileName, "VYRON Board Report");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error exportando reporte");
            }
        }

        #if false // Public build: OpenCL Stress removed.
        private TabPage BuildStressTab()
        {
            var p = new TabPage("OpenCL Stress");
            p.Controls.Add(C("Dispositivo OpenCL", 28, 28));
            _clDevice.DropDownStyle = ComboBoxStyle.DropDownList; _clDevice.SetBounds(28, 52, 520, 30); p.Controls.Add(_clDevice);

            p.Controls.Add(C("Duración (s)", 28, 115));
            _stressSeconds.SetBounds(28, 140, 120, 30); _stressSeconds.Minimum = 1; _stressSeconds.Maximum = 3600; _stressSeconds.Value = 60; p.Controls.Add(_stressSeconds);

            p.Controls.Add(C("Buffer (MiB)", 190, 115));
            _stressBuffer.SetBounds(190, 140, 120, 30); _stressBuffer.Minimum = 16; _stressBuffer.Maximum = 1024; _stressBuffer.Value = 128; p.Controls.Add(_stressBuffer);

            p.Controls.Add(C("Kernel rounds", 350, 115));
            _stressRounds.SetBounds(350, 140, 120, 30); _stressRounds.Minimum = 32; _stressRounds.Maximum = 4096; _stressRounds.Value = 512; p.Controls.Add(_stressRounds);

            p.Controls.Add(C("Abort temp °C", 510, 115));
            _stressTempLimit.SetBounds(510, 140, 120, 30); _stressTempLimit.Minimum = 50; _stressTempLimit.Maximum = 100; _stressTempLimit.Value = 80; p.Controls.Add(_stressTempLimit);

            var start = new Button { Text = "START stress" }; start.SetBounds(28, 220, 160, 44); start.Click += async delegate { await StartStress(); }; p.Controls.Add(start);
            var stop = new Button { Text = "STOP" }; stop.SetBounds(205, 220, 130, 44); stop.Click += delegate { _opencl.Stop(); }; p.Controls.Add(stop);

            _stressStatus.SetBounds(28, 300, 760, 180); _stressStatus.BorderStyle = BorderStyle.FixedSingle;
            _stressStatus.Padding = new Padding(8); _stressStatus.Font = new Font("Consolas", 10F); p.Controls.Add(_stressStatus);

            p.Controls.Add(new Label
            {
                Text = "El stress no renderiza ninguna ventana: ejecuta un kernel OpenCL de cálculo/memoria. La build usa NVML y, en sistemas AMD-only, AMD ADLX con fallback ADL como fuente térmica de seguridad.",
                AutoSize = false, Size = new Size(760, 70), Location = new Point(28, 515), ForeColor = SystemColors.GrayText
            });
            return p;
        }

        #endif

        #if false // Public build: LabLink/remote telemetry is intentionally excluded.
        private TabPage BuildLabUplinkTab()
        {
            var p = new TabPage("Lab Uplink");

            var title = new Label
            {
                Text = "VYRON Remote Lab Telemetry",
                Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(24, 24)
            };
            p.Controls.Add(title);

            p.Controls.Add(new Label
            {
                Text = "Módulo temporal/separable para estaciones de prueba. Envía snapshots técnicos al servidor de laboratorio y reintenta si el equipo inicia sin Internet.",
                AutoSize = false,
                Location = new Point(24, 62),
                Size = new Size(1020, 45),
                ForeColor = SystemColors.GrayText
            });

            _labEnabled.Text = "Enviar automáticamente al iniciar / cuando vuelva la conexión";
            _labEnabled.AutoSize = true;
            _labEnabled.Location = new Point(28, 120);
            _labEnabled.CheckedChanged += delegate
            {
                if (_labEnabled.Checked != LabTelemetryClient.Shared.Settings.Enabled)
                    LabTelemetryClient.Shared.SetEnabled(_labEnabled.Checked);
                RefreshLabUplinkUi();
            };
            p.Controls.Add(_labEnabled);

            p.Controls.Add(C("Servidor configurado", 28, 165));
            _labEndpoint.SetBounds(28, 190, 780, 30);
            _labEndpoint.ReadOnly = true;
            _labEndpoint.Font = new Font("Consolas", 9F);
            p.Controls.Add(_labEndpoint);

            var send = new Button { Text = "Enviar snapshot ahora" };
            send.SetBounds(28, 245, 180, 40);
            send.Click += async delegate
            {
                LabTelemetryClient.Shared.QueueManual();
                await LabTelemetryClient.Shared.FlushNowAsync();
                RefreshLabUplinkUi();
            };
            p.Controls.Add(send);

            var retry = new Button { Text = "Reintentar cola" };
            retry.SetBounds(220, 245, 150, 40);
            retry.Click += async delegate
            {
                await LabTelemetryClient.Shared.FlushNowAsync();
                RefreshLabUplinkUi();
            };
            p.Controls.Add(retry);

            p.Controls.Add(C("Estado", 28, 315));
            _labStatus.SetBounds(28, 340, 960, 28);
            _labStatus.Font = new Font("Segoe UI Semibold", 10.5F);
            p.Controls.Add(_labStatus);

            p.Controls.Add(C("Último envío correcto", 28, 385));
            _labLastSend.SetBounds(28, 410, 420, 28);
            p.Controls.Add(_labLastSend);

            p.Controls.Add(C("Pendientes", 490, 385));
            _labPending.SetBounds(490, 410, 240, 28);
            p.Controls.Add(_labPending);

            p.Controls.Add(C("Etiqueta opcional de estación", 28, 450));
            _labStationLabel.SetBounds(28, 475, 300, 30);
            p.Controls.Add(_labStationLabel);
            var saveStation = new Button { Text = "Guardar etiqueta" };
            saveStation.SetBounds(340, 473, 145, 34);
            saveStation.Click += delegate
            {
                LabTelemetryClient.Shared.Settings.StationLabel = (_labStationLabel.Text ?? "").Trim();
                try { LabTelemetryClient.Shared.Settings.Save(); } catch { }
                RefreshLabUplinkUi();
            };
            p.Controls.Add(saveStation);

            _labPrivacy.Multiline = true;
            _labPrivacy.ReadOnly = true;
            _labPrivacy.ScrollBars = ScrollBars.Vertical;
            _labPrivacy.BackColor = SystemColors.Window;
            _labPrivacy.SetBounds(28, 525, 960, 115);
            _labPrivacy.Text =
                "Privacidad de esta build de laboratorio:\r\n" +
                "• No se envía nombre de usuario ni nombre del PC.\r\n" +
                "• No se envían IP local/pública, MAC ni seriales de almacenamiento/placa.\r\n" +
                "• Se envían modelo de board/BIOS, CPU/GPU, chipset, PCI/PCIe, Super I/O/EC, sensores, capabilities y errores saneados.\r\n" +
                "• Las rutas C:\\Users\\... de los stack traces se redactan antes de guardarlas.\r\n" +
                "• Se usa un GUID aleatorio de estación para agrupar pruebas sin usar IP/nombre de PC.\r\n" +
                "• El servidor receptor de VYRON no consulta ni persiste la IP remota del request.";
            p.Controls.Add(_labPrivacy);

            return p;
        }

        #endif

        private TabPage BuildDiagnosticsTab()
        {
            var p = new TabPage("Diagnostics");

            var snap = new Button { Text = "Snapshot" }; snap.SetBounds(18, 16, 120, 38); snap.Click += delegate { Snapshot(); }; p.Controls.Add(snap);
            var raw = new Button { Text = "NVAPI RAW" }; raw.SetBounds(150, 16, 120, 38); raw.Click += delegate { AppendDiag(_nvapi.RawSnapshot(_gpuIndex)); }; p.Controls.Add(raw);
            var caps = new Button { Text = "NVML Caps" }; caps.SetBounds(282, 16, 120, 38); caps.Click += delegate { AppendDiag(_nvml.Capabilities()); }; p.Controls.Add(caps);
            var amd = new Button { Text = "AMD Status" }; amd.SetBounds(414, 16, 120, 38); amd.Click += delegate
            {
                AppendDiag(_amdAdlx.StatusText() + Environment.NewLine + Environment.NewLine + _amdAdl.StatusText());
            }; p.Controls.Add(amd);
            var deps = new Button { Text = "Dependencies" }; deps.SetBounds(546, 16, 120, 38); deps.Click += delegate { AppendDiag(DependencyManager.Shared.StatusText()); }; p.Controls.Add(deps);
            var save = new Button { Text = "Guardar TXT" }; save.SetBounds(678, 16, 90, 38); save.Click += delegate { SaveLog(); }; p.Controls.Add(save);
            var json = new Button { Text = "HW JSON" }; json.SetBounds(773, 16, 90, 38); json.Click += delegate { SaveHardwareDiagnosticJson(); }; p.Controls.Add(json);
            var oemInventory = new Button { Text = "OEM/EC dump" }; oemInventory.SetBounds(18, 665, 120, 34); oemInventory.Click += delegate { SavePlatformInventory(); }; p.Controls.Add(oemInventory);
            var update = new Button { Text = "Buscar update" }; update.SetBounds(868, 16, 120, 38); update.Click += async delegate
            {
                try
                {
                    UpdateInfo info = await _updateService.CheckLatestAsync();
                    if (!info.Available)
                    {
                        MessageBox.Show(this, "VYRON ya está actualizado.", "Actualizaciones", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    if (MessageBox.Show(this, "Hay una actualización " + info.Version + ". ¿Descargarla ahora?",
                        "Actualización disponible", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                        return;

                    await DownloadAndLaunchUpdateAsync(info);
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "No se pudo actualizar VYRON:\r\n" + ex.Message,
                        "Actualizaciones", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }; p.Controls.Add(update);

            _diagLog.Multiline = true; _diagLog.ScrollBars = ScrollBars.Both; _diagLog.WordWrap = false;
            _diagLog.Font = new Font("Consolas", 9F); _diagLog.SetBounds(18, 68, 845, 285); p.Controls.Add(_diagLog);

            p.Controls.Add(new Label { Text = "API Console", AutoSize = true, Font = new Font("Segoe UI Semibold", 11F), Location = new Point(18, 375) });

            _consoleOut.Multiline = true; _consoleOut.ScrollBars = ScrollBars.Both; _consoleOut.WordWrap = false; _consoleOut.ReadOnly = true;
            _consoleOut.BackColor = Color.Black; _consoleOut.ForeColor = Color.Gainsboro; _consoleOut.Font = new Font("Consolas", 9F);
            _consoleOut.SetBounds(18, 405, 845, 170); p.Controls.Add(_consoleOut);

            _consoleIn.Font = new Font("Consolas", 10F); _consoleIn.SetBounds(18, 590, 730, 30);
            _consoleIn.KeyDown += ConsoleKeyDown; p.Controls.Add(_consoleIn);
            var exec = new Button { Text = "Run" }; exec.SetBounds(758, 588, 105, 34); exec.Click += delegate { RunConsoleCommand(); }; p.Controls.Add(exec);

            p.Controls.Add(new Label
            {
                Text = "Escribe help. La consola solo expone comandos definidos; no acepta IDs NVAPI arbitrarios ni buffers crudos.",
                AutoSize = false, Size = new Size(840, 35), Location = new Point(18, 630), ForeColor = SystemColors.GrayText
            });
            return p;
        }

        private void SavePlatformInventory()
        {
            try
            {
                using var dialog = new SaveFileDialog
                {
                    Filter = "Text report (*.txt)|*.txt|JSON-like text (*.log)|*.log|All files (*.*)|*.*",
                    FileName = $"VYRON_OEM_EC_USB_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                    Title = "Guardar inventario OEM / EC / USB"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, _platformDeviceInventory.CollectReport(), Encoding.UTF8);
                MessageBox.Show(this, "Inventario guardado en:\r\n" + dialog.FileName,
                    "VYRON Diagnostics", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Error recopilando inventario OEM / EC",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnLoad(object sender, EventArgs e)
        {
            var sb = new StringBuilder();

            sb.AppendLine(DependencyManager.Shared.StatusText());
            if (_nvml.Initialize(out string ne)) sb.AppendLine("NVML: OK");
            else sb.AppendLine("NVML: " + ne);

            if (_nvapi.Initialize(out string ae)) sb.AppendLine("NVAPI: OK");
            else sb.AppendLine("NVAPI: " + ae);

            // Initialize ADL2 first so ADLX can use AMD's official
            // ADLXInitializeWithCallerAdl coexistence path when both are present.
            if (_amdAdl.Initialize(out string amdAdlMessage))
                sb.AppendLine("AMD ADL fallback: " + amdAdlMessage);
            else
                sb.AppendLine("AMD ADL fallback: " + amdAdlMessage);

            if (_amdAdlx.Initialize(_amdAdl, out string amdAdlxMessage))
                sb.AppendLine("AMD ADLX: " + amdAdlxMessage);
            else
                sb.AppendLine("AMD ADLX: " + amdAdlxMessage);

            BeginCpuIdentityLoad();
            if (_systemTelemetry.Open())
            {
                var telemetryDevices = _systemTelemetry.Refresh();
                sb.AppendLine($"CPU/GPU telemetry: OK ({telemetryDevices.Count} devices)");
                RefreshCpuTelemetryUi();
            }
            else
            {
                sb.AppendLine("CPU/GPU telemetry: no disponible -> " + _systemTelemetry.LastError);
            }

            _boardInfo.Refresh();
            if (_pcie.Refresh())
                sb.AppendLine($"PCI/PCIe inventory: OK ({_pcie.Devices.Count} devices, {_pcie.PcieDevices.Count} link-capable)");
            else
                sb.AppendLine("PCI/PCIe inventory: " + _pcie.LastError);

            if (_motherboard.Open())
            {
                sb.AppendLine($"Motherboard/PawnIO: OK ({_motherboard.Controls.Count} controls, {_motherboard.Fans.Count} fan sensors)");
                RefreshMotherboardUi();
            }
            else
            {
                sb.AppendLine("Motherboard/PawnIO: no disponible -> " + _motherboard.LastError);
                RefreshMotherboardUi();
            }
            RefreshBoardPlatformUi();
            RefreshSuperIoUi(true);

            PopulateGpus();
            string gpuApiScan = _nvapi.ApiScan(_gpuIndex);
            AppendDiag(gpuApiScan);
            try
            {
                    File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "VYRON-api-scan.txt"), gpuApiScan, Encoding.UTF8);
            }
            catch { }
            RefreshCapabilitiesUi();
            AppendDiag(sb.ToString());
            ConsoleWrite("VYRON API Console. Escribe 'help'.");



            _timer.Start();
            _pcieLiveTimer.Start();
            _fanCurveTimer.Start();
            DiscoverUnifiedFans();
            UpdateFanCenterTelemetry(true);
            RefreshLive();
            BeginAutomaticUpdateCheck();
            if (_startMinimized)
            {
                BeginInvoke(new Action(() => WindowState = FormWindowState.Minimized));
            }
        }

        private async void BeginAutomaticUpdateCheck()
        {
            try
            {
                UpdateInfo info = await _updateService.CheckLatestAsync();
                if (IsDisposed || !info.Available) return;

                if (MessageBox.Show(this, "Hay una actualización de VYRON disponible: " + info.Version +
                    ". ¿Quieres descargarla ahora?", "Actualización disponible", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information) != DialogResult.Yes)
                    return;

                await DownloadAndLaunchUpdateAsync(info);
                Close();
            }
            catch
            {
                // Automatic checks are silent when GitHub is offline or unavailable.
            }
        }

        private async Task DownloadAndLaunchUpdateAsync(UpdateInfo info)
        {
            using var progressWindow = new UpdateProgressForm(info.Version);
            progressWindow.Show(this);
            progressWindow.BringToFront();
            try
            {
                var progress = new Progress<UpdateDownloadProgress>(progressWindow.Report);
                await _updateService.DownloadAndLaunchAsync(info, Environment.ProcessId,
                    AppContext.BaseDirectory, Application.ExecutablePath, progress);
            }
            finally
            {
                if (!progressWindow.IsDisposed) progressWindow.Close();
            }
        }

        private void PopulateGpus()
        {
            _gpuSelector.Items.Clear();
            uint count = _nvml.GetDeviceCount(out int s);
            if (count > 0)
            {
                for (uint i = 0; i < count; i++)
                {
                    IntPtr d = _nvml.GetDevice(i, out int hs);
                    string n = hs == NvmlNative.Success ? _nvml.GetName(d, out int ns) : $"GPU {i}";
                    _gpuSelector.Items.Add($"[{i}] {n}");
                }
            }
            else
            {
                for (int i = 0; i < _nvapi.GpuCount; i++) _gpuSelector.Items.Add($"[{i}] {_nvapi.GetName(i)}");
            }

            if (_gpuSelector.Items.Count == 0)
            {
                int index = 0;
                foreach (var device in _systemTelemetry.Devices.Where(d => d.Kind == "GPU"))
                    _gpuSelector.Items.Add($"[{index++}] {device.Name}");
            }

            if (_gpuSelector.Items.Count > 0) _gpuSelector.SelectedIndex = 0;
        }

        private void BeginCpuIdentityLoad()
        {
            _cpuIdentity.LoadAsync(info =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke(new Action(() => ApplyCpuIdentityUi(info))); } catch { }
            });
        }

        private void ApplyCpuIdentityUi(CpuIdentityInfo info)
        {
            _cpuIdentityCache = info;
            SetLabelText(_cpuName, info.Name);
            SetLabelText(_cpuArchitecture, info.Architecture);
            SetLabelText(_cpuCoresThreads, info.PhysicalCores + " / " + info.LogicalProcessors);
            SetLabelText(_cpuSocket, info.Socket);
            SetLabelText(_cpuFrequency, info.BaseFrequency + " / " + info.TurboFrequency);
            SetLabelText(_cpuCacheL3, info.CacheL3);
            var rows = new[]
            {
                new[] { "Manufacturer", info.Manufacturer },
                new[] { "Model", info.Name },
                new[] { "Architecture", info.Architecture },
                new[] { "Microarchitecture / codename", info.Microarchitecture + " / " + info.Codename },
                new[] { "Family / model / stepping", info.Family + " / " + info.Model + " / " + info.Stepping },
                new[] { "Physical cores", info.PhysicalCores },
                new[] { "Logical processors", info.LogicalProcessors },
                new[] { "Base frequency", info.BaseFrequency },
                new[] { "Turbo max", info.TurboFrequency },
                new[] { "Max frequency (WMI)", info.MaxWmiFrequency },
                new[] { "Socket", info.Socket },
                new[] { "Cache L1I / L1D", info.CacheL1Instructions + " / " + info.CacheL1Data },
                new[] { "Cache L1 / L2 / L3", info.CacheL1 + " / " + info.CacheL2 + " / " + info.CacheL3 },
                new[] { "Instructions", info.Instructions },
                new[] { "Virtualization", info.Virtualization },
                new[] { "P/E cores", info.HybridCores },
                new[] { "TDP", info.Tdp },
                new[] { "WMI error", string.IsNullOrWhiteSpace(info.WmiError) ? "None" : info.WmiError },
                new[] { "CPUID error", string.IsNullOrWhiteSpace(info.CpuidError) ? "None" : info.CpuidError },
                new[] { "Source", info.Source }
            };

            _cpuIdentityList.BeginUpdate();
            try
            {
                _cpuIdentityList.Items.Clear();
                foreach (string[] row in rows)
                {
                    var item = new ListViewItem(row[0]);
                    item.SubItems.Add(row[1]);
                    _cpuIdentityList.Items.Add(item);
                }
            }
            finally
            {
                _cpuIdentityList.EndUpdate();
            }
            RefreshCpuTelemetryUi();
        }

        private void RefreshCpuTelemetryUi()
        {
            SystemTelemetryBackend.DeviceTelemetry cpu = _systemTelemetry.Devices
                .FirstOrDefault(d => string.Equals(d.Kind, "CPU", StringComparison.OrdinalIgnoreCase));

            SetLabelText(_cpuTemperature, FormatSensor(cpu?.TemperatureC, "°C"));
            SetLabelText(_cpuPackageTemperature, FormatSensor(cpu?.PackageTemperatureC, "°C"));
            SetLabelText(_cpuClock, FormatSensor(cpu?.ClockMhz, "MHz"));
            SetLabelText(_cpuEffectiveClock, FormatSensor(cpu?.EffectiveClockMhz, "MHz"));
            SetLabelText(_cpuUsage, FormatSensor(cpu?.UsagePercent, "%"));
            SetLabelText(_cpuPower, FormatSensor(cpu?.PowerW, "W"));
            SetLabelText(_cpuVoltage, FormatSensor(cpu?.VoltageV, "V"));

            if (cpu?.MaxTemperatureC.HasValue == true)
                _cpuMaxObserved = !_cpuMaxObserved.HasValue
                    ? cpu.MaxTemperatureC.Value
                    : Math.Max(_cpuMaxObserved.Value, cpu.MaxTemperatureC.Value);
            SetLabelText(_cpuMaxTemperature, FormatSensor(_cpuMaxObserved, "°C"));

            var rows = new List<string[]>();
            void AddIdentity(string name, string value) => rows.Add(new[] { "Identity / " + name, value ?? "N/A" });
            AddIdentity("Manufacturer", _cpuIdentityCache.Manufacturer);
            AddIdentity("Microarchitecture / codename", _cpuIdentityCache.Microarchitecture + " / " + _cpuIdentityCache.Codename);
            AddIdentity("Family / model / stepping", _cpuIdentityCache.Family + " / " + _cpuIdentityCache.Model + " / " + _cpuIdentityCache.Stepping);
            AddIdentity("Max frequency (WMI)", _cpuIdentityCache.MaxWmiFrequency);
            AddIdentity("Cache L1I / L1D", _cpuIdentityCache.CacheL1Instructions + " / " + _cpuIdentityCache.CacheL1Data);
            AddIdentity("Cache L1 / L2", _cpuIdentityCache.CacheL1 + " / " + _cpuIdentityCache.CacheL2);
            AddIdentity("Instructions", _cpuIdentityCache.Instructions);
            AddIdentity("Virtualization", _cpuIdentityCache.Virtualization);
            AddIdentity("WMI error", string.IsNullOrWhiteSpace(_cpuIdentityCache.WmiError) ? "None" : _cpuIdentityCache.WmiError);
            AddIdentity("CPUID error", string.IsNullOrWhiteSpace(_cpuIdentityCache.CpuidError) ? "None" : _cpuIdentityCache.CpuidError);
            AddIdentity("P/E cores", _cpuIdentityCache.HybridCores);
            AddIdentity("TDP", _cpuIdentityCache.Tdp);
            AddIdentity("Source", _cpuIdentityCache.Source);
            AddIdentity("Effective clock source", cpu?.EffectiveClockSource ?? "N/A");
            foreach (SystemTelemetryBackend.SensorTelemetry sensor in cpu?.Details ?? new List<SystemTelemetryBackend.SensorTelemetry>())
                rows.Add(new[] { sensor.Type + " / " + sensor.Name, FormatSensor(sensor.Value, sensor.Unit) });

            string signature = string.Join("|", rows.Select(x => x[0]));
            _cpuDetailsList.BeginUpdate();
            try
            {
                if (_cpuDetailsSignature != signature || _cpuDetailsList.Items.Count != rows.Count)
                {
                    _cpuDetailsSignature = signature;
                    _cpuDetailsList.Items.Clear();
                    foreach (string[] row in rows)
                    {
                        var item = new ListViewItem(row[0]);
                        item.SubItems.Add(row[1]);
                        _cpuDetailsList.Items.Add(item);
                    }
                }
                else
                {
                    for (int i = 0; i < rows.Count; i++)
                        SetListValue(_cpuDetailsList, i, rows[i][1]);
                }
            }
            finally
            {
                _cpuDetailsList.EndUpdate();
            }
        }

        private static string FormatSensor(float? value, string unit)
        {
            return value.HasValue ? NormalizeMetricText(value.Value.ToString("0.0") + " " + unit) : "N/A";
        }

        private static void SetListValue(ListView list, int index, string value)
        {
            if (index >= 0 && index < list.Items.Count && list.Items[index].SubItems[1].Text != value)
                list.Items[index].SubItems[1].Text = value;
        }

        private SystemTelemetryBackend.DeviceTelemetry SelectedTelemetryGpu()
        {
            var gpus = _systemTelemetry.Devices.Where(d => d.Kind == "GPU").ToList();
            if (gpus.Count == 0) return null;

            string name = _name.Text ?? "";
            var matched = gpus.FirstOrDefault(d =>
                !string.IsNullOrWhiteSpace(name) &&
                (d.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf(d.Name, StringComparison.OrdinalIgnoreCase) >= 0));
            return matched ?? gpus[Math.Min(_gpuIndex, gpus.Count - 1)];
        }

        private void SelectGpu(int index)
        {
            if (index < 0) return;
            _gpuIndex = index;
            _nvmlDevice = _nvml.GetDevice((uint)index, out int s);
            RefreshIdentity();
            UpdateFanIndex();
            LoadClockInfo();
            RefreshLive();
            DiscoverUnifiedFans();
        }

        private void RefreshIdentity()
        {
            string n = _nvmlDevice != IntPtr.Zero ? _nvml.GetName(_nvmlDevice, out int ns) : _nvapi.GetName(_gpuIndex);
            if (string.IsNullOrWhiteSpace(n) || n == "--") n = SelectedTelemetryGpu()?.Name ?? "--";
            _name.Text = n;
            _driver.Text = _nvml.IsAvailable ? _nvml.GetDriverVersion() : "--";
            _vbios.Text = _nvmlDevice != IntPtr.Zero ? _nvml.GetVbiosVersion(_nvmlDevice, out int vs) : "--";
            UpdateSelectedGpuPcieInfo();
            RefreshGpuDetails();
        }

        private void RefreshGpuDetails()
        {
            var sb = new StringBuilder();
            void Add(string label, object value) => sb.AppendLine($"{label,-28}: {value ?? "--"}");

            Add("Name", _name.Text);
            Add("Driver", _driver.Text);
            Add("VBIOS", _vbios.Text);
            Add("PCIe current", _gpuPcieCurrent.Text);
            Add("PCIe maximum", _gpuPcieMax.Text);
            Add("Live temperature", _temp.Text);
            Add("GPU usage", _load.Text);
            Add("Core clock", _core.Text);
            Add("Memory clock", _mem.Text);
            Add("Memory usage", _memLoad.Text);
            Add("Power", _power.Text);
            Add("VRAM", _vram.Text);
            Add("Fan", _fan.Text);

            NvidiaLegacyProfile legacy = NvidiaLegacyDiagnostics.Analyze(_name.Text, _driver.Text);
            if (legacy.IsKepler)
            {
                sb.AppendLine();
                sb.AppendLine("[NVIDIA legacy compatibility]");
                Add("Generation", legacy.Generation);
                Add("Architecture", legacy.Architecture);
                Add("Reference specs", legacy.ReferenceSpecifications);
                Add("Driver support", legacy.DriverSupport);
                Add("Telemetry notes", legacy.TelemetryNotes);
            }

            if (_nvmlDevice != IntPtr.Zero)
            {
                sb.AppendLine();
                sb.AppendLine("[NVIDIA NVML]");
                if (_nvml.TryGetTemperature(_nvmlDevice, out uint nt, out _)) Add("NVML temperature", nt + " °C");
                if (_nvml.TryGetClock(_nvmlDevice, 0, out uint nc, out _)) Add("NVML core clock", nc + " MHz");
                if (_nvml.TryGetClock(_nvmlDevice, 2, out uint nm, out _)) Add("NVML memory clock", nm + " MHz");
                if (_nvml.TryGetUtil(_nvmlDevice, out NvmlNative.Utilization nu, out _))
                {
                    Add("NVML GPU utilization", nu.gpu + " %");
                    Add("NVML memory utilization", nu.memory + " %");
                }
                if (_nvml.TryGetMemory(_nvmlDevice, out NvmlNative.MemoryInfo nmem, out _))
                    Add("NVML memory", $"{nmem.used / 1024 / 1024} / {nmem.total / 1024 / 1024} MiB");
                if (_nvml.TryGetPower(_nvmlDevice, out uint np, out _)) Add("NVML power", (np / 1000.0).ToString("0.0") + " W");
                if (_nvml.TryGetPowerLimit(_nvmlDevice, out uint npl, out _)) Add("NVML power limit", (npl / 1000.0).ToString("0.0") + " W");
                if (_nvml.TryGetNumFans(_nvmlDevice, out uint nf, out _)) Add("NVML fan count", nf);
                if (_nvml.TryGetPcieLink(_nvmlDevice, out uint? cg, out uint? cw, out uint? mg, out uint? mw))
                    Add("NVML PCIe raw", $"current Gen{cg} x{cw}; max Gen{mg} x{mw}");
                Add("NVML capabilities", _nvml.Capabilities().Replace(Environment.NewLine, " | "));
            }

            if (_nvapi.GpuCount > _gpuIndex)
            {
                sb.AppendLine();
                sb.AppendLine("[NVIDIA NVAPI]");
                Add("NVAPI name", _nvapi.GetName(_gpuIndex));
                if (_nvapi.TryGetTemperature(_gpuIndex, out uint at, out _)) Add("NVAPI temperature", at + " °C");
                if (_nvapi.TryGetFanState(_gpuIndex, out NvapiDirect.FanState af, out string fanError))
                    Add("NVAPI fan", $"{af.Rpm} RPM, {af.CurrentLevel}% ({af.Mode})");
                else
                    Add("NVAPI fan status", fanError);
                int tachStatus = _nvapi.ProbeLegacyTach(_gpuIndex, out uint tachRpm);
                Add("NVAPI tachometer", tachStatus == 0 ? tachRpm + " RPM" : _nvapi.Describe(tachStatus));
            }

            if (_amdAdlx.IsInitialized)
            {
                sb.AppendLine();
                sb.AppendLine("[AMD ADLX]");
                Add("ADLX runtime", _amdAdlx.Version);
                foreach (AmdAdlxNative.Adapter adapter in _amdAdlx.Adapters)
                {
                    Add("ADLX adapter", adapter.Name);
                    Add("ADLX PCI IDs", $"{adapter.VendorId}:{adapter.DeviceId} rev {adapter.RevisionId}");
                    Add("ADLX PNP", adapter.PnpString);
                    Add("ADLX VRAM", adapter.TotalVramMb > 0 ? adapter.TotalVramMb + " MB " + adapter.VramType : "--");
                    Add("ADLX BIOS", $"{adapter.BiosVersion} / {adapter.BiosDate}");
                    Add("ADLX driver path", adapter.DriverPath);
                    if (_amdAdlx.TryGetMetrics(adapter, out AmdAdlxNative.MetricsSnapshot am, out _))
                    {
                        Add("ADLX usage", am.UsagePercent.HasValue ? am.UsagePercent.Value.ToString("0.0") + " %" : "--");
                        Add("ADLX temperature", am.TemperatureC.HasValue ? am.TemperatureC.Value.ToString("0.0") + " °C" : "--");
                        Add("ADLX hotspot", am.HotspotTemperatureC.HasValue ? am.HotspotTemperatureC.Value.ToString("0.0") + " °C" : "--");
                        Add("ADLX intake", am.IntakeTemperatureC.HasValue ? am.IntakeTemperatureC.Value.ToString("0.0") + " °C" : "--");
                        Add("ADLX clocks", $"core {am.CoreClockMhz} MHz; memory {am.MemoryClockMhz} MHz");
                        Add("ADLX power", $"GPU {am.PowerW} W; board {am.TotalBoardPowerW} W");
                        Add("ADLX fan", am.FanRpm.HasValue ? am.FanRpm + " RPM" : "--");
                        Add("ADLX voltage", am.VoltageMv.HasValue ? am.VoltageMv + " mV" : "--");
                    }
                }
            }

            if (_amdAdl.IsAvailable)
            {
                sb.AppendLine();
                sb.AppendLine("[AMD ADL fallback]");
                foreach (AmdAdlNative.Adapter adapter in _amdAdl.Adapters)
                {
                    Add("ADL adapter", adapter.Name);
                    Add("ADL PCI", adapter.PciLocation);
                    Add("ADL PNP", adapter.PnpString);
                    if (_amdAdl.TryGetTemperature(adapter, out float temp, out _)) Add("ADL temperature", temp + " °C");
                    if (_amdAdl.TryGetActivity(adapter, out AmdAdlNative.ActivitySnapshot activity, out _))
                        Add("ADL activity", $"GPU {activity.UtilizationPercent}%; core {activity.CoreClockMhz} MHz; memory {activity.MemoryClockMhz} MHz");
                    if (_amdAdl.TryGetFanPercent(adapter, out float fan, out _)) Add("ADL fan", fan + " %");
                    if (_amdAdl.TryGetFanRpm(adapter, out float rpm, out _)) Add("ADL fan RPM", rpm);
                }
            }

            _systemTelemetry.Refresh();
            foreach (SystemTelemetryBackend.DeviceTelemetry gpu in _systemTelemetry.Devices.Where(d => d.Kind == "GPU"))
            {
                sb.AppendLine();
                bool intelGpu = gpu.Key.IndexOf("GpuIntel:", StringComparison.OrdinalIgnoreCase) >= 0;
                sb.AppendLine(intelGpu ? "[Intel GPU backend / LibreHardwareMonitor]" : "[LibreHardwareMonitor / AMD-NVIDIA]");
                if (intelGpu)
                    Add("Intel backend", "Active; driver-dependent sensor set");
                Add("LHM key", gpu.Key);
                Add("LHM GPU", gpu.Name);
                Add("LHM temperature", gpu.TemperatureC.HasValue ? gpu.TemperatureC.Value.ToString("0.0") + " °C" : "--");
                Add("LHM usage", gpu.UsagePercent.HasValue ? gpu.UsagePercent.Value.ToString("0.0") + " %" : "--");
                Add("LHM core clock", gpu.ClockMhz.HasValue ? gpu.ClockMhz.Value.ToString("0") + " MHz" : "--");
                Add("LHM memory clock", gpu.MemoryClockMhz.HasValue ? gpu.MemoryClockMhz.Value.ToString("0") + " MHz" : "--");
                Add("LHM power", gpu.PowerW.HasValue ? gpu.PowerW.Value.ToString("0.0") + " W" : "--");
                Add("LHM fan", gpu.FanRpm.HasValue ? gpu.FanRpm.Value.ToString("0") + " RPM" : "--");
                foreach (SystemTelemetryBackend.SensorTelemetry sensor in gpu.Details
                    .Where(s => s.Type == "Fan" || s.Type == "Control" || s.Type == "Power" || s.Type == "Temperature")
                    .Take(12))
                    Add("LHM " + sensor.Type + " / " + sensor.Name, sensor.Value + " " + sensor.Unit);
            }

            SetGpuDetailsText(sb.ToString());
        }

        private void SetGpuDetailsText(string value)
        {
            string[] lines = NormalizeGpuDetails(value)
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            var rows = new List<string[]>();
            foreach (string line in lines)
            {
                if (line.StartsWith("[", StringComparison.Ordinal))
                    rows.Add(new[] { "#" + line.Trim('[', ']'), "Backend telemetry" });
                else
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0)
                        rows.Add(new[] { line.Substring(0, colon).Trim(), line.Substring(colon + 1).Trim() });
                }
            }

            string signature = string.Join("\n", rows.Select(r => r[0]));
            int topIndex = _gpuDetails.TopItem?.Index ?? 0;
            bool rebuild = !string.Equals(_gpuDetails.Tag as string, signature, StringComparison.Ordinal) ||
                           _gpuDetails.Items.Count != rows.Count;
            _gpuDetails.BeginUpdate();
            if (rebuild)
            {
                _gpuDetails.Items.Clear();
                foreach (string[] rowData in rows)
                {
                    bool section = rowData[0].StartsWith("#", StringComparison.Ordinal);
                    var item = new ListViewItem(section ? rowData[0].Substring(1) : rowData[0]);
                    item.SubItems.Add(rowData[1]);
                    if (section)
                    {
                        item.BackColor = _darkMode ? Color.FromArgb(45, 75, 105) : Color.FromArgb(220, 235, 248);
                        item.ForeColor = _darkMode ? Color.White : Color.FromArgb(0, 65, 120);
                        item.Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold);
                    }
                    _gpuDetails.Items.Add(item);
                }
            }
            else
            {
                for (int i = 0; i < rows.Count; i++)
                    if (_gpuDetails.Items[i].SubItems[1].Text != rows[i][1])
                        _gpuDetails.Items[i].SubItems[1].Text = rows[i][1];
            }
            _gpuDetails.Tag = signature;
            _gpuDetails.EndUpdate();
            if (_gpuDetails.Items.Count > 0)
                _gpuDetails.Items[Math.Min(topIndex, _gpuDetails.Items.Count - 1)].EnsureVisible();
        }

        private static string NormalizeGpuDetails(string value)
        {
            return (value ?? "")
                .Replace("Â°C", "°C", StringComparison.Ordinal)
                .Replace("Ã‚Â°C", "°C", StringComparison.Ordinal)
                .Replace("Â·", "·", StringComparison.Ordinal)
                .Replace("Ã‚Â·", "·", StringComparison.Ordinal)
                .Replace("Ã‚Â", "", StringComparison.Ordinal);
        }

        private void ApplyNativeGpuPcieLink()
        {
            // NVIDIA exposes live PCIe generation/width directly through NVML.
            // Refine the Windows row when that native telemetry is available.
            if (_nvmlDevice == IntPtr.Zero || !_nvml.CanReadPcieLink) return;
            if (!_nvml.TryGetPcieLink(_nvmlDevice, out uint? currentGen, out uint? currentWidth, out uint? maxGen, out uint? maxWidth)) return;

            var device = _pcie.FindLikelyDisplayDevice(_name.Text);
            if (device == null) return;
            if (currentGen.HasValue) device.CurrentLinkSpeedCode = currentGen;
            if (currentWidth.HasValue) device.CurrentLinkWidth = currentWidth;
            if (maxGen.HasValue) device.MaxLinkSpeedCode = maxGen;
            if (maxWidth.HasValue) device.MaxLinkWidth = maxWidth;
        }

        private void UpdateSelectedGpuPcieInfo()
        {
            if (_pcie.Devices.Count == 0) _pcie.Refresh();
            else _pcie.RefreshLinkStates();
            ApplyNativeGpuPcieLink();
            var device = _pcie.FindLikelyDisplayDevice(_name.Text);
            _gpuPcieCurrent.Text = device?.CurrentLinkText ?? "--";
            _gpuPcieMax.Text = device?.MaxLinkText ?? "--";
        }

        private void UpdateFanIndex()
        {
            if (_nvmlDevice != IntPtr.Zero && _nvml.TryGetNumFans(_nvmlDevice, out uint c, out int s) && c > 0)
            {
                _fanIndex.Maximum = c - 1;
                if (_fanIndex.Value > _fanIndex.Maximum) _fanIndex.Value = 0;
            }
            else { _fanIndex.Maximum = 0; _fanIndex.Value = 0; }
        }

        private uint? CurrentTemperature()
        {
            if (_nvmlDevice != IntPtr.Zero && _nvml.TryGetTemperature(_nvmlDevice, out uint t, out int s) && t > 0 && t <= 200)
                return t;

            if (_nvapi.TryGetTemperature(_gpuIndex, out uint nvapiTemperature, out _))
                return nvapiTemperature;

            // Modern Radeon path first: use ADLX performance monitoring when available.
            if (_amdAdlx.IsInitialized)
            {
                foreach (AmdAdlxNative.Adapter adapter in _amdAdlx.Adapters)
                {
                    if (_amdAdlx.TryGetMetrics(adapter, out AmdAdlxNative.MetricsSnapshot metrics, out _) &&
                        metrics.TemperatureC.HasValue)
                    {
                        return (uint)Math.Clamp((int)Math.Round(metrics.TemperatureC.Value), 0, 200);
                    }
                }
            }

            // Legacy AMD fallback for GPUs/drivers where ADLX metrics are unavailable.
            if (_amdAdl.IsAvailable)
            {
                foreach (AmdAdlNative.Adapter adapter in _amdAdl.Adapters)
                {
                    if (_amdAdl.TryGetTemperature(adapter, out float amdTemp, out _))
                        return (uint)Math.Clamp((int)Math.Round(amdTemp), 0, 200);
                }
            }

            _systemTelemetry.Refresh();
            var telemetryGpu = SelectedTelemetryGpu();
            if (telemetryGpu?.TemperatureC.HasValue == true)
                return (uint)Math.Clamp((int)Math.Round(telemetryGpu.TemperatureC.Value), 0, 200);

            return null;
        }

        private void RefreshLive()
        {
            SetSensorRedraw(false);
            _systemTelemetry.Refresh();
            RefreshCpuTelemetryUi();
            UpdateTrayTelemetry();
            var telemetryGpu = SelectedTelemetryGpu();

            if (_nvmlDevice != IntPtr.Zero)
            {
                if (_nvml.TryGetTemperature(_nvmlDevice, out uint t, out int ts) && t > 0 && t <= 200) _temp.Text = t + " °C"; else _temp.Text = "-- °C";
                if (_nvml.TryGetClock(_nvmlDevice, 0, out uint c, out int cs)) _core.Text = c + " MHz"; else _core.Text = "--";
                if (_nvml.TryGetClock(_nvmlDevice, 2, out uint m, out int ms)) _mem.Text = m + " MHz"; else _mem.Text = "--";
                if (_nvml.TryGetUtil(_nvmlDevice, out NvmlNative.Utilization u, out int us))
                {
                    _load.Text = u.gpu + "%";
                    _memLoad.Text = u.memory + "%";
                }
                else
                {
                    _load.Text = "--";
                    _memLoad.Text = "--";
                }
                if (_nvml.TryGetPower(_nvmlDevice, out uint pw, out int ps))
                {
                    string s = (pw/1000.0).ToString("0.0") + " W";
                    if (_nvml.TryGetPowerLimit(_nvmlDevice, out uint pl, out int pls)) s += " / " + (pl/1000.0).ToString("0") + " W";
                    _power.Text = s;
                }
                else _power.Text = "--";

                if (_nvml.TryGetMemory(_nvmlDevice, out NvmlNative.MemoryInfo mi, out int mis))
                    _vram.Text = $"{mi.used/1024/1024} / {mi.total/1024/1024} MiB";
                else _vram.Text = "--";
            }
            else if (_amdAdlx.IsInitialized && _amdAdlx.Adapters.Count > 0 &&
                     _amdAdlx.TryGetMetrics(_amdAdlx.Adapters[0], out AmdAdlxNative.MetricsSnapshot amdMetrics, out _))
            {
                AmdAdlxNative.Adapter amdAdapter = _amdAdlx.Adapters[0];
                _temp.Text = amdMetrics.TemperatureC.HasValue ? amdMetrics.TemperatureC.Value.ToString("0.0") + " °C" : "-- °C";
                _core.Text = amdMetrics.CoreClockMhz.HasValue ? amdMetrics.CoreClockMhz.Value + " MHz" : "--";
                _mem.Text = amdMetrics.MemoryClockMhz.HasValue ? amdMetrics.MemoryClockMhz.Value + " MHz" : "--";
                _load.Text = amdMetrics.UsagePercent.HasValue ? amdMetrics.UsagePercent.Value.ToString("0.#") + "%" : "--";
                _memLoad.Text = "--";
                if (amdMetrics.TotalBoardPowerW.HasValue)
                    _power.Text = amdMetrics.TotalBoardPowerW.Value.ToString("0.0") + " W TBP";
                else if (amdMetrics.PowerW.HasValue)
                    _power.Text = amdMetrics.PowerW.Value.ToString("0.0") + " W";
                else
                    _power.Text = "--";

                if (amdMetrics.VramMb.HasValue && amdAdapter.TotalVramMb > 0)
                    _vram.Text = $"{amdMetrics.VramMb.Value} / {amdAdapter.TotalVramMb} MiB";
                else if (amdAdapter.TotalVramMb > 0)
                    _vram.Text = amdAdapter.TotalVramMb + " MiB";
                else
                    _vram.Text = "--";
            }

            // NVAPI remains useful on older 470-era drivers when NVML reports
            // thermal or utilization sensors as unsupported.
            if (_temp.Text.StartsWith("--", StringComparison.Ordinal) &&
                _nvapi.TryGetTemperature(_gpuIndex, out uint nvapiTemp, out _))
                _temp.Text = nvapiTemp + " °C - NVAPI";

            if ((_load.Text == "--" || _memLoad.Text == "--") &&
                _nvapi.TryGetDynamicPstates(_gpuIndex, out uint nvapiGpuLoad, out uint nvapiMemoryLoad))
            {
                if (_load.Text == "--") _load.Text = nvapiGpuLoad + "% - NVAPI";
                if (_memLoad.Text == "--") _memLoad.Text = nvapiMemoryLoad + "% - NVAPI";
            }

            // GTX 700/Kepler drivers can expose telemetry through LHM even when
            // the corresponding NVML call returns NOT_SUPPORTED.
            if (telemetryGpu != null)
            {
                if (_temp.Text.StartsWith("--", StringComparison.Ordinal) && telemetryGpu.TemperatureC.HasValue)
                    _temp.Text = telemetryGpu.TemperatureC.Value.ToString("0.0") + " °C";
                if (_core.Text == "--" && telemetryGpu.ClockMhz.HasValue)
                    _core.Text = telemetryGpu.ClockMhz.Value.ToString("0") + " MHz";
                if (_mem.Text == "--" && telemetryGpu.MemoryClockMhz.HasValue)
                    _mem.Text = telemetryGpu.MemoryClockMhz.Value.ToString("0") + " MHz";
                if (_load.Text == "--" && telemetryGpu.UsagePercent.HasValue)
                    _load.Text = telemetryGpu.UsagePercent.Value.ToString("0.#") + "%";
                if (_memLoad.Text == "--" && telemetryGpu.MemoryUsagePercent.HasValue)
                    _memLoad.Text = telemetryGpu.MemoryUsagePercent.Value.ToString("0.#") + "% - LHM";
                if (_power.Text == "--" && telemetryGpu.PowerW.HasValue)
                    SetLabelText(_power, telemetryGpu.PowerW.Value.ToString("0.0") + " W - LHM");
            }

            if (_nvmlDevice != IntPtr.Zero)
            {
                if (_temp.Text.StartsWith("--", StringComparison.Ordinal))
                    _temp.Text = "N/A (driver)";
                if (_power.Text == "--")
                    _power.Text = "N/A (driver)";
            }

            if (_nvapi.TryGetFanState(_gpuIndex, out NvapiDirect.FanState fs, out string fe))
                _fan.Text = $"{fs.Rpm} RPM · {fs.CurrentLevel}%";
            else if (_nvmlDevice != IntPtr.Zero && _nvml.TryGetFanSpeed(_nvmlDevice, (uint)_fanIndex.Value, out uint fp, out int fps))
                _fan.Text = fp + "%";
            else if (_amdAdlx.IsInitialized && _amdAdlx.Adapters.Count > 0 &&
                     _amdAdlx.TryGetMetrics(_amdAdlx.Adapters[0], out AmdAdlxNative.MetricsSnapshot amdFanMetrics, out _) &&
                     amdFanMetrics.FanRpm.HasValue)
                _fan.Text = amdFanMetrics.FanRpm.Value + " RPM · ADLX";
            else _fan.Text = "--";

            if (_fan.Text == "--" && telemetryGpu?.FanRpm.HasValue == true)
                _fan.Text = telemetryGpu.FanRpm.Value.ToString("0") + " RPM · LHM";

            if (telemetryGpu?.FanRpm.HasValue == true && telemetryGpu.FanRpm.Value > 0 &&
                (string.IsNullOrWhiteSpace(_fan.Text) || _fan.Text.StartsWith("--", StringComparison.Ordinal) || _fan.Text.StartsWith("0 RPM", StringComparison.Ordinal)))
                _fan.Text = telemetryGpu.FanRpm.Value.ToString("0") + " RPM · LHM";

            string fanPwm = ExtractFanPwm(_fan.Text);
            if (fanPwm == "N/A" && telemetryGpu?.FanControlPercent.HasValue == true)
                fanPwm = telemetryGpu.FanControlPercent.Value.ToString("0") + "% · LHM";
            SetLabelText(_fanPwm, fanPwm);
            RefreshFan();
            RefreshGpuDetails();
            UpdateFanCenterTelemetry();
            SetSensorRedraw(true);
        }

        private static string ExtractFanPwm(string fanText)
        {
            int end = (fanText ?? "").LastIndexOf('%');
            if (end <= 0) return "N/A";

            int start = end - 1;
            while (start >= 0 && char.IsDigit(fanText[start])) start--;
            return start < end - 1 ? fanText.Substring(start + 1, end - start) : "N/A";
        }

        private void RefreshFan()
        {
            var sb = new StringBuilder();
            uint fi = (uint)_fanIndex.Value;

            if (_nvmlDevice != IntPtr.Zero)
            {
                if (_nvml.TryGetNumFans(_nvmlDevice, out uint nf, out int nfs)) sb.AppendLine($"NVML fans: {nf}");
                else sb.AppendLine("NVML NumFans: " + _nvml.Describe(nfs));

                if (_nvml.TryGetFanSpeed(_nvmlDevice, fi, out uint fp, out int fps)) sb.AppendLine($"NVML fan[{fi}] speed: {fp}%");
                else sb.AppendLine("NVML FanSpeed: " + _nvml.Describe(fps));

                if (_nvml.TryGetTargetFanSpeed(_nvmlDevice, fi, out uint ft, out int fts)) sb.AppendLine($"NVML target: {ft}%");
                if (_nvml.TryGetFanRange(_nvmlDevice, out uint min, out uint max, out int frs)) sb.AppendLine($"NVML range: {min}% .. {max}%");
            }

            if (_nvapi.TryGetFanState(_gpuIndex, out NvapiDirect.FanState st, out string err))
            {
                sb.AppendLine($"NVAPI ID: {st.Id}");
                sb.AppendLine($"NVAPI maxRPM: {st.MaxRpm}");
                sb.AppendLine($"NVAPI RPM: {st.Rpm}");
                sb.AppendLine($"NVAPI CurrentLevel: {st.CurrentLevel}%");
                sb.AppendLine($"NVAPI Control: {(st.Mode==0 ? "AUTO" : "MANUAL")} {st.ControlLevel}%");
            }
            else sb.AppendLine("NVAPI: " + err);

            _fanState.Text = sb.ToString();
        }

        private void FanSet(uint pct)
        {
            if (_fanBackend.SelectedIndex == 0)
            {
                int r = _nvml.SetFanSpeed(_nvmlDevice, (uint)_fanIndex.Value, pct);
                MessageBox.Show(_nvml.Describe(r), $"NVML fan {pct}%");
            }
            else
            {
                int r = _nvapi.SetFan(_gpuIndex, false, pct, out string d);
                MessageBox.Show(d, $"NVAPI fan {pct}%");
            }
            RefreshFan();
        }

        private void FanAuto()
        {
            if (_fanBackend.SelectedIndex == 0)
            {
                int r = _nvml.RestoreFan(_nvmlDevice, (uint)_fanIndex.Value);
                MessageBox.Show(_nvml.Describe(r), "NVML Auto");
            }
            else
            {
                _nvapi.SetFan(_gpuIndex, true, 0, out string d);
                MessageBox.Show(d, "NVAPI Auto");
            }
            RefreshFan();
        }

        private void LoadClockInfo()
        {
            if (_nvmlDevice == IntPtr.Zero) return;
            var sb = new StringBuilder();

            if (_nvml.TryGetCoreOffsetRange(_nvmlDevice, out int cmin, out int cmax, out int cr))
            {
                _coreOffset.Minimum = Math.Max(-10000, cmin);
                _coreOffset.Maximum = Math.Min(10000, cmax);
                sb.AppendLine($"Core range: {cmin} .. {cmax} MHz");
            }
            else sb.AppendLine("Core range: " + _nvml.Describe(cr));

            if (_nvml.TryGetMemOffsetRange(_nvmlDevice, out int mmin, out int mmax, out int mr))
            {
                _memOffset.Minimum = Math.Max(-10000, mmin);
                _memOffset.Maximum = Math.Min(10000, mmax);
                sb.AppendLine($"Memory range: {mmin} .. {mmax} MHz");
            }
            else sb.AppendLine("Memory range: " + _nvml.Describe(mr));

            if (_nvml.TryGetCoreOffset(_nvmlDevice, out int co, out int cos))
            {
                sb.AppendLine($"Core offset actual: {co} MHz");
                if (co >= _coreOffset.Minimum && co <= _coreOffset.Maximum) _coreOffset.Value = co;
            }
            if (_nvml.TryGetMemOffset(_nvmlDevice, out int mo, out int mos))
            {
                sb.AppendLine($"Memory offset actual: {mo} MHz");
                if (mo >= _memOffset.Minimum && mo <= _memOffset.Maximum) _memOffset.Value = mo;
            }

            _clockInfo.Text = sb.ToString();
        }

        private void ApplyOffsets()
        {
            int rc = _nvml.SetCoreOffset(_nvmlDevice, (int)_coreOffset.Value);
            int rm = _nvml.SetMemOffset(_nvmlDevice, (int)_memOffset.Value);
            string s = $"Core: {_nvml.Describe(rc)}\nMemory: {_nvml.Describe(rm)}";
            MessageBox.Show(s, "Clock offsets");
            AppendDiag(s);
            LoadClockInfo();
        }

        #if false // Public build: OpenCL Stress removed.
        private async Task StartStress()
        {
            if (_clDevice.SelectedIndex < 0) { MessageBox.Show("No hay dispositivo OpenCL."); return; }
            try
            {
                await _opencl.StartAsync(
                    _clDevice.SelectedIndex,
                    (int)_stressSeconds.Value,
                    (int)_stressBuffer.Value,
                    (int)_stressRounds.Value,
                    CurrentTemperature,
                    (uint)_stressTempLimit.Value);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "OpenCL stress"); }
        }

        #endif

        private void Snapshot()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON snapshot ===");
            sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("GPU: " + _name.Text);
            sb.AppendLine("Driver: " + _driver.Text);
            sb.AppendLine("VBIOS: " + _vbios.Text);
            sb.AppendLine($"Temp={_temp.Text} Core={_core.Text} Mem={_mem.Text} Load={_load.Text} Power={_power.Text} VRAM={_vram.Text}");
            sb.AppendLine(_nvml.Capabilities());
            sb.AppendLine(_amdAdlx.StatusText());
            sb.AppendLine(_amdAdl.StatusText());
            sb.AppendLine(CapabilityInventoryText());
            sb.AppendLine(_fanState.Text);
            sb.AppendLine(_motherboard.StatusText());
            _superIo.Refresh(false);
            sb.AppendLine(_superIo.StatusText(false));
            AppendDiag(sb.ToString());
        }

        private void AppendDiag(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return;
            _diagLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {s.TrimEnd()}\r\n\r\n");
        }

        private void SaveLog()
        {
            using var dlg = new SaveFileDialog { Filter = "Text (*.txt)|*.txt", FileName = $"VYRON-{DateTime.Now:yyyyMMdd-HHmmss}.txt" };
            if (dlg.ShowDialog(this) == DialogResult.OK) File.WriteAllText(dlg.FileName, _diagLog.Text, Encoding.UTF8);
        }

        private void SaveHardwareDiagnosticJson()
        {
            using var dlg = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = $"VYRON-hardware-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            var report = new
            {
                application = "VYRON",
                timestamp = DateTimeOffset.Now,
                cpuIdentity = _cpuIdentityCache,
                cpuSensors = _systemTelemetry.Devices.Where(x => x.Kind == "CPU"),
                gpuSensors = _systemTelemetry.Devices.Where(x => x.Kind == "GPU"),
                gpu = new { name = _name.Text, driver = _driver.Text, vbios = _vbios.Text, fan = _fan.Text, fanPwm = _fanPwm.Text },
                nvidiaLegacy = NvidiaLegacyDiagnostics.Analyze(_name.Text, _driver.Text),
                backends = new { nvml = _nvml.Capabilities(), nvapi = _nvapi.RawSnapshot(_gpuIndex), amdAdl = _amdAdl.StatusText(), amdAdlx = _amdAdlx.StatusText() }
            };
            File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }), Encoding.UTF8);
        }

        private void ConsoleKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RunConsoleCommand();
            }
        }

        private void ConsoleWrite(string s)
        {
            _consoleOut.AppendText(s + "\r\n");
        }

        private void RunConsoleCommand()
        {
            string line = (_consoleIn.Text ?? "").Trim();
            _consoleIn.Clear();
            if (line.Length == 0) return;
            ConsoleWrite("> " + line);

            string[] a = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string cmd = a[0].ToLowerInvariant();

            try
            {
                if (cmd == "help")
                {
                    ConsoleWrite(
@"Comandos:
 help
 gpu
 sensors
 vbios
 nvml caps
 caps list
 caps refresh
 nvapi raw
 nvapi scan
 nvapi tach
 amd status
 adlx status
 fan status
 fan nvml set <0-100>
 fan nvml auto
 fan nvapi set <0-100>
 fan nvapi auto
 mb list
 mb status
 board status
 pcie status
 superio status
 superio raw
 sandbox status
 sandbox reload
 sandbox restore
 deps status
 deps ensure
 mb set <controlId> <0-100>
 mb auto <controlId>
 mb auto-all
 fans list
 fans auto-all
 fans set <index> <0-100>
 fans curve <index>
 diag snapshot
 clear");
                }
                else if (cmd == "gpu")
                    ConsoleWrite($"GPU={_name.Text}\nDriver={_driver.Text}\nVBIOS={_vbios.Text}");
                else if (cmd == "sensors")
                    ConsoleWrite($"Temp={_temp.Text} Core={_core.Text} Mem={_mem.Text} Load={_load.Text} Power={_power.Text} VRAM={_vram.Text} Fan={_fan.Text}");
                else if (cmd == "vbios")
                    ConsoleWrite("VBIOS: " + _vbios.Text);
                else if (cmd == "nvml" && a.Length >= 2 && a[1].Equals("caps", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_nvml.Capabilities());
                else if (cmd == "caps" && a.Length >= 2 && a[1].Equals("list", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(CapabilityInventoryText());
                else if (cmd == "caps" && a.Length >= 2 && a[1].Equals("refresh", StringComparison.OrdinalIgnoreCase))
                {
                    RefreshCapabilitiesUi();
                    ConsoleWrite(CapabilityInventoryText());
                }
                else if (cmd == "nvapi" && a.Length >= 2 && a[1].Equals("raw", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_nvapi.RawSnapshot(_gpuIndex));
                else if (cmd == "nvapi" && a.Length >= 2 && a[1].Equals("scan", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_nvapi.ApiScan(_gpuIndex));
                else if (cmd == "nvapi" && a.Length >= 2 && a[1].Equals("tach", StringComparison.OrdinalIgnoreCase))
                {
                    int r = _nvapi.ProbeLegacyTach(_gpuIndex, out uint rpm);
                    ConsoleWrite($"{_nvapi.Describe(r)} RPM={rpm}");
                }
                else if (cmd == "amd" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_amdAdlx.StatusText() + Environment.NewLine + Environment.NewLine + _amdAdl.StatusText());
                else if (cmd == "adlx" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_amdAdlx.StatusText());
                else if (cmd == "fan" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_fanState.Text);
                else if (cmd == "fan" && a.Length >= 4 && a[1].Equals("nvml", StringComparison.OrdinalIgnoreCase) && a[2].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    uint p = uint.Parse(a[3]); if (p > 100) throw new ArgumentOutOfRangeException("0-100");
                    int r = _nvml.SetFanSpeed(_nvmlDevice, (uint)_fanIndex.Value, p);
                    ConsoleWrite(_nvml.Describe(r)); RefreshFan();
                }
                else if (cmd == "fan" && a.Length >= 3 && a[1].Equals("nvml", StringComparison.OrdinalIgnoreCase) && a[2].Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    ConsoleWrite(_nvml.Describe(_nvml.RestoreFan(_nvmlDevice, (uint)_fanIndex.Value))); RefreshFan();
                }
                else if (cmd == "fan" && a.Length >= 4 && a[1].Equals("nvapi", StringComparison.OrdinalIgnoreCase) && a[2].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    uint p = uint.Parse(a[3]); if (p > 100) throw new ArgumentOutOfRangeException("0-100");
                    _nvapi.SetFan(_gpuIndex, false, p, out string d); ConsoleWrite(d); RefreshFan();
                }
                else if (cmd == "fan" && a.Length >= 3 && a[1].Equals("nvapi", StringComparison.OrdinalIgnoreCase) && a[2].Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    _nvapi.SetFan(_gpuIndex, true, 0, out string d); ConsoleWrite(d); RefreshFan();
                }
                #if false // Public build: clock controls and OpenCL stress commands removed.
                else if (cmd == "clock" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                    LoadClockInfo(); ConsoleWrite(_clockInfo.Text);
                }
                else if (cmd == "clock" && a.Length >= 3 && a[1].Equals("core", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_nvml.Describe(_nvml.SetCoreOffset(_nvmlDevice, int.Parse(a[2]))));
                else if (cmd == "clock" && a.Length >= 3 && a[1].Equals("mem", StringComparison.OrdinalIgnoreCase))
                    ConsoleWrite(_nvml.Describe(_nvml.SetMemOffset(_nvmlDevice, int.Parse(a[2]))));
                else if (cmd == "clock" && a.Length >= 2 && a[1].Equals("reset", StringComparison.OrdinalIgnoreCase))
                {
                    ConsoleWrite("Core: " + _nvml.Describe(_nvml.SetCoreOffset(_nvmlDevice, 0)));
                    ConsoleWrite("Mem: " + _nvml.Describe(_nvml.SetMemOffset(_nvmlDevice, 0)));
                }
                else if (cmd == "stress" && a.Length >= 2 && a[1].Equals("list", StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < _opencl.Devices.Count; i++) ConsoleWrite($"[{i}] {_opencl.Devices[i]}");
                }
                else if (cmd == "stress" && a.Length >= 2 && a[1].Equals("start", StringComparison.OrdinalIgnoreCase))
                {
                    if (_opencl.IsRunning) { ConsoleWrite("Stress ya está corriendo."); return; }
                    int sec = a.Length >= 3 ? int.Parse(a[2]) : (int)_stressSeconds.Value;
                    _ = _opencl.StartAsync(_clDevice.SelectedIndex, sec, (int)_stressBuffer.Value, (int)_stressRounds.Value, CurrentTemperature, (uint)_stressTempLimit.Value);
                    ConsoleWrite("Stress iniciado.");
                }
                else if (cmd == "stress" && a.Length >= 2 && a[1].Equals("stop", StringComparison.OrdinalIgnoreCase))
                {
                    _opencl.Stop(); ConsoleWrite("Stop solicitado.");
                }
                #endif
                else if (cmd == "board" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                    RefreshBoardPlatformUi();
                    ConsoleWrite(_boardInfo.StatusText(_pcie, _motherboard));
                }
                else if (cmd == "pcie" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                    _pcie.Refresh();
                    RefreshPcieListFromCache();
                    ConsoleWrite(_pcie.StatusText(true));
                }
                else if (cmd == "superio" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                    _superIo.Refresh(true);
                    RefreshSuperIoUi(false);
                    ConsoleWrite(_superIo.StatusText(true));
                }
                else if (cmd == "superio" && a.Length >= 2 && a[1].Equals("raw", StringComparison.OrdinalIgnoreCase))
                {
                    _superIo.Refresh(true);
                    ConsoleWrite(_superIo.RawStatusText());
                }
                else if (cmd == "sandbox" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                    RefreshSandboxUi(true);
                    ConsoleWrite(_sandbox.SummaryText());
                }
                else if (cmd == "sandbox" && a.Length >= 2 && a[1].Equals("reload", StringComparison.OrdinalIgnoreCase))
                {
                    _sandbox.RestoreSession(out string _);
                    if (_sandbox.Reload(out string msg))
                    {
                        BuildSandboxChannels();
                        RefreshSandboxUi(true);
                    }
                    ConsoleWrite(msg);
                }
                else if (cmd == "sandbox" && a.Length >= 2 && a[1].Equals("restore", StringComparison.OrdinalIgnoreCase))
                {
                    bool ok = _sandbox.RestoreSession(out string msg);
                    RefreshSandboxUi(true);
                    ConsoleWrite((ok ? "OK: " : "REVIEW: ") + msg);
                }
                else if (cmd == "deps" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                    ConsoleWrite(DependencyManager.Shared.StatusText());
                }
                else if (cmd == "deps" && a.Length >= 2 && a[1].Equals("ensure", StringComparison.OrdinalIgnoreCase))
                {
                    DependencyManager.Shared.EnsureCoreDependencies();
                    ConsoleWrite(DependencyManager.Shared.StatusText());
                }
                else if (cmd == "lab" && a.Length >= 2 && a[1].Equals("status", StringComparison.OrdinalIgnoreCase))
                {
                }
                else if (cmd == "lab" && a.Length >= 2 && a[1].Equals("send", StringComparison.OrdinalIgnoreCase))
                {
                }
                else if (cmd == "lab" && a.Length >= 2 && a[1].Equals("flush", StringComparison.OrdinalIgnoreCase))
                {
                }
                else if (cmd == "mb" && a.Length >= 2 &&
                    (a[1].Equals("list", StringComparison.OrdinalIgnoreCase) ||
                     a[1].Equals("status", StringComparison.OrdinalIgnoreCase)))
                {
                    _motherboard.Refresh();
                    ConsoleWrite(_motherboard.StatusText());
                }
                else if (cmd == "mb" && a.Length >= 4 &&
                    a[1].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    int id = int.Parse(a[2]);
                    float pct = float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture);
                    bool ok = _motherboard.SetManual(id, pct, out string msg);
                    ConsoleWrite((ok ? "OK: " : "ERROR: ") + msg);
                    RefreshMotherboardUi();
                }
                else if (cmd == "mb" && a.Length >= 3 &&
                    a[1].Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    int id = int.Parse(a[2]);
                    bool ok = _motherboard.SetDefault(id, out string msg);
                    ConsoleWrite((ok ? "OK: " : "ERROR: ") + msg);
                    RefreshMotherboardUi();
                }
                else if (cmd == "mb" && a.Length >= 2 &&
                    a[1].Equals("auto-all", StringComparison.OrdinalIgnoreCase))
                {
                    _motherboard.RestoreAllDefault();
                    ConsoleWrite("Todos los controles de motherboard devueltos a Default/BIOS.");
                    RefreshMotherboardUi();
                }
                else if (cmd == "fans" && a.Length >= 2 &&
                    a[1].Equals("list", StringComparison.OrdinalIgnoreCase))
                {
                    UpdateUnifiedFanTelemetry();
                    for (int i = 0; i < _fanManager.Fans.Count; i++)
                    {
                        var f = _fanManager.Fans[i];
                        ConsoleWrite($"[{i}] {f.DisplayName} | {f.Subtitle} | mode={f.Mode} | RPM={(f.Rpm.HasValue ? f.Rpm.Value.ToString("0") : "--")} | pct={(f.ReportedPercent.HasValue ? f.ReportedPercent.Value.ToString("0") : "--")}%");
                    }
                }
                else if (cmd == "fans" && a.Length >= 2 &&
                    a[1].Equals("auto-all", StringComparison.OrdinalIgnoreCase))
                {
                    SetAllFansAuto();
                    ConsoleWrite("Todos los endpoints enviados a AUTO/Default.");
                }
                else if (cmd == "fans" && a.Length >= 4 &&
                    a[1].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = int.Parse(a[2]);
                    int pct = int.Parse(a[3]);
                    if (idx < 0 || idx >= _fanManager.Fans.Count) throw new ArgumentOutOfRangeException("fan index");
                    pct = Math.Clamp(pct, 0, 100);
                    var f = _fanManager.Fans[idx];
                    f.Mode = UnifiedFanManager.FanMode.Manual;
                    f.ManualPercent = pct;
                    ApplyUnifiedFanPercent(f, pct);
                    UpdateFanCardsVisuals();
                    ConsoleWrite($"{f.DisplayName} -> Manual {pct}%");
                }
                else if (cmd == "fans" && a.Length >= 3 &&
                    a[1].Equals("curve", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = int.Parse(a[2]);
                    if (idx < 0 || idx >= _fanManager.Fans.Count) throw new ArgumentOutOfRangeException("fan index");
                    _fanManager.Fans[idx].Mode = UnifiedFanManager.FanMode.Curve;
                    _curveFanSelect.SelectedIndex = idx;
                    UpdateFanCardsVisuals();
                    ConsoleWrite($"{_fanManager.Fans[idx].DisplayName} -> Curve");
                }
                else if (cmd == "diag" && a.Length >= 2 && a[1].Equals("snapshot", StringComparison.OrdinalIgnoreCase))
                {
                    Snapshot(); ConsoleWrite("Snapshot agregado al log.");
                }
                else if (cmd == "clear")
                    _consoleOut.Clear();
                else
                    ConsoleWrite("Comando desconocido. Usa help.");
            }
            catch (Exception ex)
            {
                ConsoleWrite("ERROR: " + ex.Message);
            }
        }

        #if false // Public build: no LabLink status, snapshot or remote endpoint code.
        private void LabTelemetryStatusChanged()
        {
            if (IsDisposed || Disposing) return;
            try
            {
                if (InvokeRequired)
                    BeginInvoke(new Action(RefreshLabUplinkUi));
                else
                    RefreshLabUplinkUi();
            }
            catch { }
        }

        private void RefreshLabUplinkUi()
        {
            if (IsDisposed || Disposing) return;
            var lab = LabTelemetryClient.Shared;
            _labEnabled.Checked = lab.Settings.Enabled;
            _labEndpoint.Text = lab.Settings.Endpoint ?? "--";
            if (!_labStationLabel.Focused) _labStationLabel.Text = lab.Settings.StationLabel ?? "";
            _labPending.Text = lab.PendingCount.ToString();
            _labLastSend.Text = lab.LastSuccessUtc.HasValue
                ? lab.LastSuccessUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                : "--";

            if (!lab.Settings.Enabled)
                _labStatus.Text = "DESACTIVADO";
            else if (!string.IsNullOrWhiteSpace(lab.LastError))
                _labStatus.Text = "Esperando / reintento: " + lab.LastError;
            else
                _labStatus.Text = "Activo · station " + (lab.Settings.StationLabel?.Length > 0 ? lab.Settings.StationLabel : lab.StationId.Substring(0, Math.Min(12, lab.StationId.Length))) + " · " + lab.LastEvent;
        }

        private string LabTelemetryStatusText()
        {
            var lab = LabTelemetryClient.Shared;
            return $"Enabled={lab.Settings.Enabled}\nEndpoint={lab.Settings.Endpoint}\nStation={lab.StationId}\nStationLabel={lab.Settings.StationLabel}\nSession={lab.SessionId}\nPending={lab.PendingCount}\nLastSuccess={lab.LastSuccessUtc?.ToString("O") ?? "--"}\nLastEvent={lab.LastEvent}\nLastError={lab.LastError}";
        }

        private object BuildLabTelemetrySnapshot()
        {
            if (InvokeRequired)
            {
                try { return Invoke(new Func<object>(BuildLabTelemetrySnapshot)); }
                catch { return new { capture = "ui-unavailable" }; }
            }

            try { _boardInfo.Refresh(); } catch { }
            try { if (_motherboard.IsOpen) _motherboard.Refresh(); } catch { }
            try { _superIo.Refresh(false); } catch { }
            try { _pcie.RefreshLinkStates(); } catch { }
            try { if (_systemTelemetry.IsOpen) _systemTelemetry.Refresh(); } catch { }

            var board = new
            {
                manufacturer = _boardInfo.BaseBoardManufacturer,
                product = _boardInfo.BaseBoardProduct,
                version = _boardInfo.BaseBoardVersion,
                systemManufacturer = _boardInfo.SystemManufacturer,
                systemProduct = _boardInfo.SystemProductName,
                systemFamily = _boardInfo.SystemFamily,
                systemSku = _boardInfo.SystemSku,
                biosVendor = _boardInfo.BiosVendor,
                biosVersion = _boardInfo.BiosVersion,
                biosDate = _boardInfo.BiosReleaseDate,
                firmwareMode = _boardInfo.FirmwareMode
            };

            var telemetry = _systemTelemetry.Devices.Select(d => new
            {
                kind = d.Kind,
                name = d.Name,
                temperatureC = d.TemperatureC,
                clockMhz = d.ClockMhz
            }).ToArray();

            var pcie = _pcie.Devices.Select(d => new
            {
                name = d.Name,
                vendor = d.Manufacturer,
                className = d.ClassName,
                pciId = d.VendorDeviceId,
                deviceType = d.DeviceTypeText,
                currentLink = d.CurrentLinkText,
                maximumLink = d.MaxLinkText,
                currentSpeedCode = d.CurrentLinkSpeedCode,
                currentWidth = d.CurrentLinkWidth,
                maxSpeedCode = d.MaxLinkSpeedCode,
                maxWidth = d.MaxLinkWidth,
                infrastructure = d.IsInfrastructure
            }).ToArray();

            var superIo = _superIo.Nodes.Select(n => new
            {
                kind = n.Kind,
                name = n.Name,
                vendor = n.Vendor,
                family = n.Family,
                chipSymbol = n.ChipSymbol,
                chipId = n.ChipId,
                chipIdSource = n.ChipIdSource,
                ports = n.PortSummary,
                access = n.AccessPath,
                support = n.Support,
                temperatures = n.Temperatures,
                fans = n.Fans,
                controls = n.Controls,
                voltages = n.Voltages,
                sensors = n.Sensors.Take(64).Select(x => new
                {
                    type = x.Type,
                    name = x.Name,
                    value = x.Value,
                    identifier = x.Identifier
                }).ToArray()
            }).ToArray();

            var motherboardFans = _motherboard.Fans.Select(f => new
            {
                id = f.Id,
                hardware = f.Hardware,
                name = f.Name,
                rpm = f.Sensor?.Value
            }).ToArray();

            var motherboardControls = _motherboard.Controls.Select(c => new
            {
                id = c.Id,
                hardware = c.Hardware,
                name = c.Name,
                percent = c.Sensor?.Value,
                mode = c.Control?.ControlMode.ToString()
            }).ToArray();

            var capabilities = _hardwareInventory.Devices.Select(d => new
            {
                kind = d.Kind.ToString(),
                vendor = d.Vendor.ToString(),
                name = d.Name,
                backends = d.Backends.ToArray(),
                capabilities = Enum.GetValues(typeof(HardwareCapability))
                    .Cast<HardwareCapability>()
                    .Where(c => c != HardwareCapability.None && d.Has(c))
                    .Select(HardwareCapabilityNames.Display)
                    .ToArray(),
                notes = d.Notes.Select(SanitizeLabNote).ToArray()
            }).ToArray();

            return new
            {
                privacy = new
                {
                    usernameIncluded = false,
                    machineNameIncluded = false,
                    ipIncluded = false,
                    macIncluded = false,
                    serialNumbersIncluded = false
                },
                runtime = new
                {
                    os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                    osArchitecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
                    processArchitecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
                    framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                    app = "VYRON",
                    appVersion = "1.0.0"
                },
                board,
                telemetry,
                motherboard = new
                {
                    open = _motherboard.IsOpen,
                    temperatureCount = _motherboard.TemperatureCount,
                    voltageCount = _motherboard.VoltageCount,
                    fans = motherboardFans,
                    controls = motherboardControls,
                    hardwareTree = _motherboard.HardwareNames.Take(32).ToArray()
                },
                superIo,
                pcie,
                capabilities
            };
        }

        private static string SanitizeLabNote(string note)
        {
            if (string.IsNullOrWhiteSpace(note)) return note ?? "";
            string value = note;
            try
            {
                string user = Environment.UserName;
                if (!string.IsNullOrWhiteSpace(user)) value = value.Replace(user, "<redacted>", StringComparison.OrdinalIgnoreCase);
                string machine = Environment.MachineName;
                if (!string.IsNullOrWhiteSpace(machine)) value = value.Replace(machine, "<redacted>", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            return value;
        }

        #endif

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            SavePreferences();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayMenu.Dispose();
            _timer.Stop();
            _pcieLiveTimer.Stop();
            _fanCurveTimer.Stop();
            _fintekLiveTimer.Stop();

            // Best effort: devolver fan a automático por ambas rutas.
            try
            {
                if (_nvmlDevice != IntPtr.Zero)
                {
                    uint count = 1;
                    if (_nvml.TryGetNumFans(_nvmlDevice, out uint c, out int s) && c > 0) count = c;
                    for (uint i = 0; i < count; i++) _nvml.RestoreFan(_nvmlDevice, i);
                }
            }
            catch { }

            try { _nvapi.SetFan(_gpuIndex, true, 0, out string d); } catch { }

            // AMD ADL endpoints are only created when a driver-supported restore-to-default
            // path exists. Return any endpoint touched by VYRON before unloading ADL.
            foreach (var fan in _fanManager.Fans)
            {
                if (fan.Backend != UnifiedFanManager.FanBackend.AmdAdl || !fan.LastCommandPercent.HasValue)
                    continue;
                try { fan.Driver?.SetAuto(fan, out string _); } catch { }
            }

            try { _sandbox.RestoreSession(out string _); } catch { }
            try { _sandbox.Dispose(); } catch { }
            try { _acpiEc.RestoreSession(out string _); } catch { }
            try { _acpiEc.Dispose(); } catch { }
            try { _fintekProbe.RestoreAll(out string _); } catch { }

            _systemTelemetry.Dispose();
            _motherboard.Dispose();
            _amdAdlx.Dispose();
            _amdAdl.Dispose();
            _nvapi.Dispose();
            _nvml.Dispose();
        }
    }
}
