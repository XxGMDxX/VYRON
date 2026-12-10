using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text;

namespace GPUControlLab
{
    /// <summary>
    /// Read-only OEM/WMI discovery layer for VYRON OEM / EC Lab.
    ///
    /// E1 intentionally does not invoke vendor Set methods. It discovers the interfaces and
    /// exports enough named properties/methods to create board-specific Sandbox recipes later.
    /// </summary>
    internal sealed class OemEcProbeBackend
    {
        private static readonly TimeSpan WmiTimeout = TimeSpan.FromSeconds(3);

        public OemProbeReport LastReport { get; private set; }

        public OemProbeReport Probe(BoardInfoBackend board)
        {
            board.Refresh();
            var report = new OemProbeReport
            {
                GeneratedAt = DateTime.Now,
                BoardManufacturer = Clean(board.BaseBoardManufacturer),
                BoardProduct = Clean(board.BaseBoardProduct),
                BoardVersion = Clean(board.BaseBoardVersion),
                SystemManufacturer = Clean(board.SystemManufacturer),
                SystemProduct = Clean(board.SystemProductName),
                BiosVendor = Clean(board.BiosVendor),
                BiosVersion = Clean(board.BiosVersion)
            };

            string vendor = (report.BoardManufacturer + " " + report.SystemManufacturer).Trim();
            report.DetectedVendor = DetectVendor(vendor);

            // Generic ACPI thermal zones are useful even when no OEM provider is installed.
            ProbeGenericAcpiThermal(report);

            // Probe the vendor-specific namespaces relevant to the detected system. We also
            // permit a second path when the board manufacturer is generic but the system OEM
            // identifies the machine.
            if (Contains(vendor, "HP") || Contains(vendor, "Hewlett"))
                ProbeHp(report);
            else if (Contains(vendor, "Dell"))
                ProbeDell(report);
            else if (Contains(vendor, "Acer") || Contains(vendor, "Gateway") || Contains(vendor, "Packard Bell"))
                ProbeAcer(report);
            else
                report.Notes.Add("OEM no reconocido como HP/Dell/Acer. Se mantiene disponible ACPI genérico + EC RAW del laboratorio.");

            LastReport = report;
            return report;
        }

        private static void ProbeGenericAcpiThermal(OemProbeReport report)
        {
            const string ns = @"root\WMI";
            const string className = "MSAcpi_ThermalZoneTemperature";
            if (!TryQuery(ns, className, 32, out List<ManagementBaseObject> rows, out string error))
            {
                report.Sources.Add(OemProbeSource.CreateUnavailable("ACPI Thermal WMI", ns, className, error));
                return;
            }

            report.Sources.Add(OemProbeSource.CreateAvailable("ACPI Thermal WMI", ns, className, rows.Count));
            foreach (ManagementBaseObject row in rows)
            {
                string instance = ReadString(row, "InstanceName");
                string raw = ReadString(row, "CurrentTemperature");
                string value = raw;
                string unit = "0.1 K";
                if (double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double tenthsK))
                {
                    value = (tenthsK / 10.0 - 273.15).ToString("0.0", CultureInfo.InvariantCulture);
                    unit = "°C";
                }
                report.Sensors.Add(new OemSensorRow
                {
                    Source = "ACPI",
                    Name = string.IsNullOrWhiteSpace(instance) ? "Thermal zone" : instance,
                    Kind = "Temperature",
                    Value = value,
                    Unit = unit,
                    State = "",
                    Namespace = ns,
                    ClassName = className
                });
                report.RawObservations.Add(FormatSelected(row, "ACPI Thermal", ns, className,
                    "InstanceName", "CurrentTemperature", "PassiveTripPoint", "CriticalTripPoint", "ActiveTripPoint"));
            }
        }

        private static void ProbeHp(OemProbeReport report)
        {
            const string ns = @"root\HP\InstrumentedBIOS";
            const string className = "HPBIOS_BIOSNumericSensor";
            if (!TryQuery(ns, className, 128, out List<ManagementBaseObject> rows, out string error))
            {
                report.Sources.Add(OemProbeSource.CreateUnavailable("HP Instrumented BIOS", ns, className, error));
                // Some machines publish HP classes under root\WMI. Probe read-only fallback.
                const string fallbackNs = @"root\WMI";
                if (!TryQuery(fallbackNs, className, 128, out rows, out error))
                {
                    report.Sources.Add(OemProbeSource.CreateUnavailable("HP WMI fallback", fallbackNs, className, error));
                    report.Notes.Add("No apareció HPBIOS_BIOSNumericSensor. El equipo puede usar otro método HP/EC; usar EC RAW + Diff para caracterizarlo.");
                    return;
                }
                ReadHpSensors(report, fallbackNs, className, rows);
                return;
            }

            ReadHpSensors(report, ns, className, rows);
        }

        private static void ReadHpSensors(OemProbeReport report, string ns, string className, List<ManagementBaseObject> rows)
        {
            report.Sources.Add(OemProbeSource.CreateAvailable("HP Instrumented BIOS", ns, className, rows.Count));
            report.Capabilities.Add("HP BIOS numeric sensors (read-only)");

            foreach (ManagementBaseObject row in rows)
            {
                string name = FirstNonEmpty(ReadString(row, "Name"), ReadString(row, "Description"), "HP sensor");
                string sensorTypeRaw = ReadString(row, "SensorType");
                string kind = HpSensorTypeName(sensorTypeRaw);
                string readingRaw = ReadString(row, "CurrentReading");
                string modifierRaw = ReadString(row, "UnitModifier");
                string baseUnitsRaw = ReadString(row, "BaseUnits");
                string value = ScaleReading(readingRaw, modifierRaw);
                string unit = BaseUnitName(baseUnitsRaw);
                string state = FirstNonEmpty(ReadString(row, "CurrentState"), ReadString(row, "OperationalStatus"), "");

                report.Sensors.Add(new OemSensorRow
                {
                    Source = "HP WMI",
                    Name = name,
                    Kind = kind,
                    Value = value,
                    Unit = unit,
                    State = state,
                    Namespace = ns,
                    ClassName = className
                });
                report.RawObservations.Add(FormatSelected(row, "HP", ns, className,
                    "Name", "Description", "SensorType", "OtherSensorType", "OperationalStatus",
                    "CurrentState", "BaseUnits", "UnitModifier", "CurrentReading", "RateUnits"));
            }
        }

        private static void ProbeDell(OemProbeReport report)
        {
            const string ns = @"root\dcim\sysman";
            bool anyCurrent = false;

            // Many older Dell notebooks do not expose DCIM/OMCI sensors. They use
            // the common Dell SMM bridge published as root\WMI BDat/BFn instead.
            ProbeDellSmiBridge(report);

            anyCurrent |= ProbeDellClass(report, ns, "DCIM_FAN", "Dell Command | Monitor · Fan", 64,
                new[] { "ElementName", "Name", "DeviceID", "HealthState", "PrimaryStatus", "VariableSpeed", "DesiredSpeed", "OperationalStatus" },
                "Fan");
            anyCurrent |= ProbeDellClass(report, ns, "DCIM_NumericSensor", "Dell Command | Monitor · NumericSensor", 128,
                new[] { "ElementName", "Name", "DeviceID", "SensorType", "CurrentReading", "BaseUnits", "UnitModifier", "CurrentState", "HealthState", "OperationalStatus" },
                "NumericSensor");
            anyCurrent |= ProbeDellClass(report, ns, "DCIM_ThermalInformation", "Dell Command | Monitor · ThermalInformation", 64,
                new[] { "AttributeName", "CurrentValue", "CurrentValueDescription", "PossibleValues", "PossibleValuesDescription" },
                "ThermalConfig");

            if (anyCurrent)
            {
                report.Capabilities.Add("Dell Command | Monitor WMI (read-only discovery)");
                return;
            }

            report.Notes.Add("root\\dcim\\sysman no expuso las clases térmicas esperadas. Se buscará el namespace Dell OMCI legado para equipos antiguos.");
            ProbeDellLegacy(report);
        }

        private static void ProbeDellSmiBridge(OemProbeReport report)
        {
            const string ns = @"root\WMI";
            const string dataClass = "BDat";
            const string functionClass = "BFn";

            try
            {
                ManagementScope scope = CreateScope(ns);
                scope.Connect();

                using var data = new ManagementClass(scope, new ManagementPath(dataClass), null);
                data.Get();
                string dataProperties = string.Join(", ", data.Properties.Cast<PropertyData>()
                    .Select(p => p.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
                report.Sources.Add(OemProbeSource.CreateAvailable("Dell SMM bridge data", ns, dataClass, 1));
                report.RawObservations.Add($"[Dell SMM] {ns}:{dataClass} properties: {dataProperties}");

                using var functions = new ManagementClass(scope, new ManagementPath(functionClass), null);
                functions.Get();
                string methods = string.Join(", ", functions.Methods.Cast<MethodData>()
                    .Select(m => m.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
                report.Sources.Add(OemProbeSource.CreateAvailable("Dell SMM bridge functions", ns, functionClass, 1));
                report.RawObservations.Add($"[Dell SMM] {ns}:{functionClass} methods: {methods}");
                report.Capabilities.Add("Dell SMM/ACPI bridge detected (BDat/BFn; commands not invoked)");

                if (methods.IndexOf("DoBFn", StringComparison.OrdinalIgnoreCase) >= 0)
                    report.Capabilities.Add("Dell DoBFn SMI transport detected (read-only inventory)");

                if (TryQuery(ns, functionClass, 16, out List<ManagementBaseObject> rows, out string error))
                {
                    foreach (ManagementBaseObject row in rows)
                    {
                        string instance = ReadString(row, "InstanceName");
                        report.RawObservations.Add(FormatSelected(row, "Dell SMM instance", ns, functionClass,
                            "InstanceName", "Active", "Status", "ID"));
                        if (instance.IndexOf("PNP0C14", StringComparison.OrdinalIgnoreCase) >= 0)
                            report.Capabilities.Add("Dell ACPI management interface PNP0C14 detected");
                    }
                }
                else
                {
                    report.RawObservations.Add("[Dell SMM] BFn instance query failed: " + error);
                }
            }
            catch (Exception ex)
            {
                report.Sources.Add(OemProbeSource.CreateUnavailable("Dell SMM/ACPI bridge", ns, dataClass + "/" + functionClass, BaseMessage(ex)));
                report.Notes.Add("No se pudo enumerar el puente Dell SMM/ACPI. No se invocaron métodos ni se escribieron registros.");
            }
        }

        private static bool ProbeDellClass(OemProbeReport report, string ns, string className, string label, int maxRows, string[] properties, string defaultKind)
        {
            if (!TryQuery(ns, className, maxRows, out List<ManagementBaseObject> rows, out string error))
            {
                report.Sources.Add(OemProbeSource.CreateUnavailable(label, ns, className, error));
                return false;
            }

            report.Sources.Add(OemProbeSource.CreateAvailable(label, ns, className, rows.Count));
            foreach (ManagementBaseObject row in rows)
            {
                string name = FirstNonEmpty(ReadString(row, "ElementName"), ReadString(row, "Name"), ReadString(row, "AttributeName"), className);
                string kind = defaultKind;
                if (className.Equals("DCIM_NumericSensor", StringComparison.OrdinalIgnoreCase))
                {
                    string n = name.ToLowerInvariant();
                    if (n.Contains("fan")) kind = "Fan/Tachometer";
                    else if (n.Contains("temp")) kind = "Temperature";
                    else if (n.Contains("volt")) kind = "Voltage";
                }

                string value = FirstNonEmpty(ReadString(row, "CurrentReading"), ReadString(row, "CurrentValue"), ReadString(row, "DesiredSpeed"), "");
                string modifier = ReadString(row, "UnitModifier");
                if (!string.IsNullOrWhiteSpace(value) && !string.IsNullOrWhiteSpace(modifier)) value = ScaleReading(value, modifier);
                string unit = BaseUnitName(ReadString(row, "BaseUnits"));
                string state = FirstNonEmpty(ReadString(row, "CurrentState"), ReadString(row, "HealthState"), ReadString(row, "PrimaryStatus"), "");

                report.Sensors.Add(new OemSensorRow
                {
                    Source = "Dell WMI",
                    Name = name,
                    Kind = kind,
                    Value = value,
                    Unit = unit,
                    State = state,
                    Namespace = ns,
                    ClassName = className
                });
                report.RawObservations.Add(FormatSelected(row, "Dell", ns, className, properties));
            }
            return true;
        }

        private static void ProbeDellLegacy(OemProbeReport report)
        {
            const string ns = @"root\dellomci";
            if (!TryListClasses(ns, out List<string> classes, out string error))
            {
                report.Sources.Add(OemProbeSource.CreateUnavailable("Dell OMCI legacy", ns, "meta_class", error));
                report.Notes.Add("No se detectó Dell Command | Monitor/OMCI. En este equipo la ruta de prueba será EC RAW/ACPI hasta identificar una interfaz OEM.");
                return;
            }

            List<string> relevant = classes
                .Where(c => Contains(c, "fan") || Contains(c, "temp") || Contains(c, "thermal") || Contains(c, "sensor") || Contains(c, "cool"))
                .Take(24)
                .ToList();
            report.Sources.Add(OemProbeSource.CreateAvailable("Dell OMCI legacy", ns, "meta_class", relevant.Count));
            report.Capabilities.Add("Dell OMCI legacy namespace detected (read-only discovery)");

            foreach (string className in relevant)
            {
                if (!TryQuery(ns, className, 12, out List<ManagementBaseObject> rows, out string classError))
                {
                    report.RawObservations.Add($"[Dell legacy] {ns}:{className} · query failed: {classError}");
                    continue;
                }
                foreach (ManagementBaseObject row in rows)
                    report.RawObservations.Add(FormatAllSafe(row, "Dell legacy", ns, className, 24));
            }
        }

        private static void ProbeAcer(OemProbeReport report)
        {
            const string ns = @"root\WMI";
            const string className = "AcerGamingFunction";
            try
            {
                ManagementScope scope = CreateScope(ns);
                scope.Connect();
                using var cls = new ManagementClass(scope, new ManagementPath(className), null);
                cls.Get();

                var methods = new List<string>();
                foreach (MethodData method in cls.Methods)
                    methods.Add(method.Name);

                report.Sources.Add(OemProbeSource.CreateAvailable("Acer Gaming WMI", ns, className, methods.Count));
                report.Capabilities.Add("AcerGamingFunction detected (methods are NOT invoked in E1)");
                foreach (string method in methods.OrderBy(v => v, StringComparer.OrdinalIgnoreCase))
                    report.RawObservations.Add($"[Acer WMI] method: {method}");

                if (methods.Any(m => m.IndexOf("Fan", StringComparison.OrdinalIgnoreCase) >= 0))
                    report.Capabilities.Add("Acer gaming fan-related WMI methods detected (read-only method inventory)");

                // Some providers expose one or more instances. Reading properties is safe; no
                // methods are invoked here.
                if (TryQuery(ns, className, 16, out List<ManagementBaseObject> rows, out string _))
                {
                    foreach (ManagementBaseObject row in rows)
                        report.RawObservations.Add(FormatAllSafe(row, "Acer WMI instance", ns, className, 32));
                }
            }
            catch (Exception ex)
            {
                string error = BaseMessage(ex);
                report.Sources.Add(OemProbeSource.CreateUnavailable("Acer Gaming WMI", ns, className, error));
                report.Notes.Add("AcerGamingFunction no está disponible en este modelo/firmware. Usar ACPI thermal + EC RAW/Diff para descubrir el controlador.");
            }
        }

        private static bool TryQuery(string ns, string className, int maxRows, out List<ManagementBaseObject> rows, out string error)
        {
            rows = new List<ManagementBaseObject>();
            error = "";
            try
            {
                ManagementScope scope = CreateScope(ns);
                scope.Connect();
                var options = new EnumerationOptions
                {
                    ReturnImmediately = true,
                    Rewindable = false,
                    Timeout = WmiTimeout
                };
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM " + className), options);
                using ManagementObjectCollection result = searcher.Get();
                foreach (ManagementBaseObject obj in result)
                {
                    rows.Add((ManagementBaseObject)obj.Clone());
                    try { (obj as IDisposable)?.Dispose(); } catch { }
                    if (rows.Count >= maxRows) break;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = BaseMessage(ex);
                foreach (ManagementBaseObject row in rows) try { (row as IDisposable)?.Dispose(); } catch { }
                rows.Clear();
                return false;
            }
        }

        private static bool TryListClasses(string ns, out List<string> classes, out string error)
        {
            classes = new List<string>();
            error = "";
            try
            {
                ManagementScope scope = CreateScope(ns);
                scope.Connect();
                var options = new EnumerationOptions
                {
                    ReturnImmediately = true,
                    Rewindable = false,
                    Timeout = WmiTimeout
                };
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM meta_class"), options);
                using ManagementObjectCollection result = searcher.Get();
                foreach (ManagementBaseObject obj in result)
                {
                    string name = ReadString(obj, "__CLASS");
                    if (!string.IsNullOrWhiteSpace(name)) classes.Add(name);
                    try { (obj as IDisposable)?.Dispose(); } catch { }
                    if (classes.Count >= 1024) break;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = BaseMessage(ex);
                return false;
            }
        }

        private static ManagementScope CreateScope(string ns)
        {
            var options = new ConnectionOptions
            {
                EnablePrivileges = false,
                Impersonation = ImpersonationLevel.Impersonate,
                Authentication = AuthenticationLevel.Default,
                Timeout = WmiTimeout
            };
            return new ManagementScope(@"\\.\" + ns, options);
        }

        private static string FormatSelected(ManagementBaseObject row, string label, string ns, string className, params string[] properties)
        {
            var parts = new List<string>();
            foreach (string property in properties)
            {
                string value = ReadString(row, property);
                if (!string.IsNullOrWhiteSpace(value)) parts.Add(property + "=" + value);
            }
            return $"[{label}] {ns}:{className}" + (parts.Count == 0 ? "" : " · " + string.Join(" · ", parts));
        }

        private static string FormatAllSafe(ManagementBaseObject row, string label, string ns, string className, int maxProperties)
        {
            var parts = new List<string>();
            try
            {
                foreach (PropertyData property in row.Properties)
                {
                    if (parts.Count >= maxProperties) break;
                    string name = property.Name ?? "";
                    if (IsSensitiveOrUniqueProperty(name)) continue;
                    string value = ValueToText(property.Value);
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    parts.Add(name + "=" + value);
                }
            }
            catch { }
            return $"[{label}] {ns}:{className}" + (parts.Count == 0 ? "" : " · " + string.Join(" · ", parts));
        }

        private static bool IsSensitiveOrUniqueProperty(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("serial") || n.Contains("asset") || n.Contains("uuid") || n.Contains("mac") ||
                   n.Contains("address") || n.Contains("tag") || n.Contains("username") || n.Contains("computername");
        }

        private static string ReadString(ManagementBaseObject obj, string property)
        {
            try { return ValueToText(obj[property]); }
            catch { return ""; }
        }

        private static string ValueToText(object value)
        {
            if (value == null) return "";
            if (value is Array array)
            {
                var values = new List<string>();
                foreach (object item in array)
                {
                    string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(text)) values.Add(text);
                    if (values.Count >= 16) break;
                }
                return string.Join(",", values);
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? "";
        }

        private static string DetectVendor(string vendor)
        {
            if (Contains(vendor, "Dell")) return "Dell";
            if (Contains(vendor, "HP") || Contains(vendor, "Hewlett")) return "HP";
            if (Contains(vendor, "Acer") || Contains(vendor, "Gateway") || Contains(vendor, "Packard Bell")) return "Acer";
            return "Generic/OEM";
        }

        private static string HpSensorTypeName(string raw)
        {
            return raw switch
            {
                "2" => "Temperature",
                "3" => "Voltage",
                "4" => "Current",
                "5" => "Tachometer/Fan",
                "12" => "Air Flow",
                "1" => "Other",
                _ => string.IsNullOrWhiteSpace(raw) ? "Sensor" : "SensorType " + raw
            };
        }

        private static string BaseUnitName(string raw)
        {
            return raw switch
            {
                "2" => "°C",
                "4" => "V",
                "5" => "A",
                "19" => "RPM",
                "65" => "%",
                _ => string.IsNullOrWhiteSpace(raw) ? "" : "BaseUnits=" + raw
            };
        }

        private static string ScaleReading(string reading, string modifier)
        {
            if (!double.TryParse(reading, NumberStyles.Any, CultureInfo.InvariantCulture, out double value)) return reading;
            if (!int.TryParse(modifier, NumberStyles.Integer, CultureInfo.InvariantCulture, out int power)) return reading;
            if (power < -12 || power > 12) return reading;
            return (value * Math.Pow(10, power)).ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
                if (!string.IsNullOrWhiteSpace(value)) return value;
            return "";
        }

        private static bool Contains(string text, string value) =>
            (text ?? "").IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? "--" : value.Trim();
        private static string BaseMessage(Exception ex) => ex?.GetBaseException()?.Message ?? "Unknown WMI error";
    }

    internal sealed class OemProbeReport
    {
        public DateTime GeneratedAt { get; set; }
        public string DetectedVendor { get; set; } = "Generic/OEM";
        public string BoardManufacturer { get; set; } = "--";
        public string BoardProduct { get; set; } = "--";
        public string BoardVersion { get; set; } = "--";
        public string SystemManufacturer { get; set; } = "--";
        public string SystemProduct { get; set; } = "--";
        public string BiosVendor { get; set; } = "--";
        public string BiosVersion { get; set; } = "--";
        public List<string> Capabilities { get; set; } = new List<string>();
        public List<string> Notes { get; set; } = new List<string>();
        public List<OemProbeSource> Sources { get; set; } = new List<OemProbeSource>();
        public List<OemSensorRow> Sensors { get; set; } = new List<OemSensorRow>();
        public List<string> RawObservations { get; set; } = new List<string>();

        public string ToSummaryText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON OEM / EC PROBE ===");
            sb.AppendLine($"Generated: {GeneratedAt:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"OEM family: {DetectedVendor}");
            sb.AppendLine($"Board: {BoardManufacturer} {BoardProduct} {BoardVersion}".Trim());
            sb.AppendLine($"System: {SystemManufacturer} {SystemProduct}".Trim());
            sb.AppendLine($"BIOS: {BiosVendor} {BiosVersion}".Trim());
            sb.AppendLine();
            sb.AppendLine("Sources:");
            if (Sources.Count == 0) sb.AppendLine("  --");
            foreach (OemProbeSource source in Sources)
                sb.AppendLine($"  {(source.Available ? "[OK]" : "[--]")} {source.Label} · {source.Namespace}:{source.ClassName} · {(source.Available ? source.ItemCount + " item(s)" : source.Error)}");

            sb.AppendLine();
            sb.AppendLine("Capabilities:");
            if (Capabilities.Count == 0) sb.AppendLine("  --");
            foreach (string capability in Capabilities.Distinct()) sb.AppendLine("  - " + capability);

            sb.AppendLine();
            sb.AppendLine("Sensors / OEM observations:");
            if (Sensors.Count == 0) sb.AppendLine("  -- no named OEM/ACPI sensors returned --");
            foreach (OemSensorRow sensor in Sensors)
                sb.AppendLine($"  {sensor.Source,-10} {sensor.Kind,-18} {sensor.Name} = {sensor.Value}{(string.IsNullOrWhiteSpace(sensor.Unit) ? "" : " " + sensor.Unit)}{(string.IsNullOrWhiteSpace(sensor.State) ? "" : " · state=" + sensor.State)}");

            if (Notes.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Notes:");
                foreach (string note in Notes) sb.AppendLine("  - " + note);
            }
            sb.AppendLine();
            sb.AppendLine("E1 policy: OEM WMI discovery is READ-ONLY. No HP/Dell/Acer Set method is invoked automatically.");
            return sb.ToString();
        }

        public string ToRawText()
        {
            var sb = new StringBuilder(ToSummaryText());
            sb.AppendLine();
            sb.AppendLine("=== RAW OEM/WMI OBSERVATIONS ===");
            if (RawObservations.Count == 0) sb.AppendLine("--");
            foreach (string line in RawObservations) sb.AppendLine(line);
            return sb.ToString();
        }
    }

    internal sealed class OemProbeSource
    {
        public string Label { get; set; } = "";
        public string Namespace { get; set; } = "";
        public string ClassName { get; set; } = "";
        public bool Available { get; set; }
        public int ItemCount { get; set; }
        public string Error { get; set; } = "";

        public static OemProbeSource CreateAvailable(string label, string ns, string cls, int count) =>
            new OemProbeSource { Label = label, Namespace = ns, ClassName = cls, Available = true, ItemCount = count };

        public static OemProbeSource CreateUnavailable(string label, string ns, string cls, string error) =>
            new OemProbeSource { Label = label, Namespace = ns, ClassName = cls, Available = false, Error = error ?? "" };
    }

    internal sealed class OemSensorRow
    {
        public string Source { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Value { get; set; } = "";
        public string Unit { get; set; } = "";
        public string State { get; set; } = "";
        public string Namespace { get; set; } = "";
        public string ClassName { get; set; } = "";
    }
}
