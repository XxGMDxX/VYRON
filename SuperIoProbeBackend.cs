using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace GPUControlLab
{
    /// <summary>
    /// Read-only discovery layer for motherboard Super I/O and EC devices.
    /// It intentionally does not perform register writes. It combines the
    /// public LibreHardwareMonitor hardware tree with its diagnostic report so
    /// VYRON can identify known chips and preserve useful information about
    /// unknown/partially supported chips for later driver work.
    /// </summary>
    internal sealed class SuperIoProbeBackend
    {
        private readonly MotherboardPawnBackend _motherboard;
        private readonly List<ProbeNode> _nodes = new List<ProbeNode>();
        private readonly List<LowLevelObservation> _observations = new List<LowLevelObservation>();
        private readonly HashSet<LowLevelObservation> _matchedObservations = new HashSet<LowLevelObservation>();
        private string _rawExcerpt = "";

        public IReadOnlyList<ProbeNode> Nodes => _nodes;
        public IReadOnlyList<LowLevelObservation> Observations => _observations;
        public string RawExcerpt => _rawExcerpt;
        public DateTime LastRefresh { get; private set; }
        public string LastError { get; private set; } = "";

        public sealed class ProbeNode
        {
            public string Name = "--";
            public string Vendor = "Unknown";
            public string Family = "Unknown";
            public string Kind = "Unknown";
            public string Identifier = "--";
            public string ChipSymbol = "--";
            public string ChipId = "--";
            public string ChipIdSource = "--";
            public string ConfigPort = "--";
            public string HardwareMonitorPort = "--";
            public int Temperatures;
            public int Fans;
            public int Controls;
            public int Voltages;
            public int OtherSensors;
            public string AccessPath = "LibreHardwareMonitor / PawnIO";
            public string Support = "Read-only discovery";
            public readonly List<MotherboardPawnBackend.SensorSnapshot> Sensors = new List<MotherboardPawnBackend.SensorSnapshot>();
            public readonly Dictionary<string, string> Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public string PortSummary
            {
                get
                {
                    if (ConfigPort == "--" && HardwareMonitorPort == "--") return "--";
                    if (ConfigPort == "--") return "HWM " + HardwareMonitorPort;
                    if (HardwareMonitorPort == "--") return "CFG " + ConfigPort;
                    return "CFG " + ConfigPort + " · HWM " + HardwareMonitorPort;
                }
            }
        }

        public sealed class LowLevelObservation
        {
            public string ProbeFamily = "Unknown";
            public string ConfigPort = "--";
            public string HardwareMonitorPort = "--";
            public string DeviceId = "--";
            public string Version = "--";
            public string ChipHint = "--";
            public readonly List<string> Lines = new List<string>();
        }

        private sealed class CatalogEntry
        {
            public string Vendor;
            public string Family;
            public string Support;
            public CatalogEntry(string vendor, string family, string support)
            {
                Vendor = vendor;
                Family = family;
                Support = support;
            }
        }

        private static readonly Dictionary<string, CatalogEntry> Catalog = BuildCatalog();

        public SuperIoProbeBackend(MotherboardPawnBackend motherboard)
        {
            _motherboard = motherboard;
        }

        public bool Refresh(bool deepProbe = true)
        {
            _nodes.Clear();
            _matchedObservations.Clear();
            if (deepProbe)
            {
                _observations.Clear();
                _rawExcerpt = "";
            }
            LastError = "";

            if (!_motherboard.IsOpen)
            {
                LastError = string.IsNullOrWhiteSpace(_motherboard.LastError)
                    ? "Motherboard/PawnIO backend is not open."
                    : _motherboard.LastError;
                LastRefresh = DateTime.Now;
                return false;
            }

            try
            {
                _motherboard.Refresh();

                foreach (var hw in _motherboard.HardwareNodes)
                {
                    if (!IsProbeRelevant(hw.HardwareType)) continue;
                    _nodes.Add(CreateNode(hw));
                }

                if (deepProbe)
                {
                    string report = _motherboard.GetLibreHardwareMonitorReport();
                    ParseLowLevelReport(report);
                }
                if (_observations.Count > 0)
                    CorrelateLowLevelData();

                // If LHM's low-level report saw a family/ID but the chip was not
                // promoted to a SuperIO hardware node, keep it as an unknown probe.
                AddObservationOnlyNodes();

                LastRefresh = DateTime.Now;
                return _nodes.Count > 0 || _observations.Count > 0;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                LastRefresh = DateTime.Now;
                return false;
            }
        }

        private static bool IsProbeRelevant(string hardwareType)
        {
            return string.Equals(hardwareType, "SuperIO", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(hardwareType, "EmbeddedController", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(hardwareType, "PowerMonitor", StringComparison.OrdinalIgnoreCase);
        }

        private static ProbeNode CreateNode(MotherboardPawnBackend.HardwareNodeSnapshot hw)
        {
            string symbol = ExtractChipSymbol(hw.Identifier);
            Catalog.TryGetValue(symbol, out CatalogEntry entry);

            var node = new ProbeNode
            {
                Name = hw.Name,
                Kind = hw.HardwareType,
                Identifier = hw.Identifier,
                ChipSymbol = string.IsNullOrWhiteSpace(symbol) ? "--" : symbol,
                Vendor = entry?.Vendor ?? GuessVendor(hw.Name, symbol, hw.HardwareType),
                Family = entry?.Family ?? GuessFamily(hw.Name, symbol, hw.HardwareType),
                Support = entry?.Support ?? (string.Equals(hw.HardwareType, "EmbeddedController", StringComparison.OrdinalIgnoreCase)
                    ? "EC sensor discovery"
                    : "Read-only discovery"),
                Temperatures = hw.Count("Temperature"),
                Fans = hw.Count("Fan"),
                Controls = hw.Count("Control"),
                Voltages = hw.Count("Voltage")
            };

            node.OtherSensors = Math.Max(0, hw.Sensors.Count - node.Temperatures - node.Fans - node.Controls - node.Voltages);
            node.Sensors.AddRange(hw.Sensors);
            foreach (var kv in hw.Properties) node.Properties[kv.Key] = kv.Value;
            return node;
        }

        private void ParseLowLevelReport(string report)
        {
            if (string.IsNullOrWhiteSpace(report)) return;

            var interesting = new List<string>();
            var parsed = new List<LowLevelObservation>();
            var currentByFamily = new Dictionary<string, LowLevelObservation>(StringComparer.OrdinalIgnoreCase);
            string[] lines = report.Replace("\r", "").Split('\n');

            Regex generic = new Regex(@"^(?<family>ITE|Winbond|Fintek|SMSC|ASpeed)\s+SuperIO\s+(?<field>Port|HWMonitor Port(?:/60|/64)?|Device ID|Version)\s*=\s*(?<value>.*)$", RegexOptions.IgnoreCase);
            Regex nuvotonIsa = new Regex(@"^Nuvoton\s+ISA\s+Sensor\s+Device\s+at\s+(?<port>[0-9A-Fa-f]+)", RegexOptions.IgnoreCase);

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;

                Match m = generic.Match(line);
                if (m.Success)
                {
                    string family = CanonicalFamily(m.Groups["family"].Value);
                    string field = m.Groups["field"].Value;
                    string value = m.Groups["value"].Value.Trim();

                    currentByFamily.TryGetValue(family, out LowLevelObservation obs);
                    string incomingPort = field.Equals("Port", StringComparison.OrdinalIgnoreCase) ? FirstHex(value) : "--";
                    if (obs == null || (field.Equals("Port", StringComparison.OrdinalIgnoreCase) &&
                                        obs.ConfigPort != "--" && incomingPort != "--" &&
                                        !obs.ConfigPort.Equals(incomingPort, StringComparison.OrdinalIgnoreCase)))
                    {
                        obs = new LowLevelObservation { ProbeFamily = family };
                        currentByFamily[family] = obs;
                        parsed.Add(obs);
                    }

                    obs.Lines.Add(line);
                    interesting.Add(line);

                    if (field.Equals("Port", StringComparison.OrdinalIgnoreCase))
                    {
                        string port = FirstHex(value);
                        if (!IsZeroHex(port)) obs.ConfigPort = port;
                    }
                    else if (field.StartsWith("HWMonitor Port", StringComparison.OrdinalIgnoreCase))
                    {
                        string port = FirstHex(value);
                        if (!IsZeroHex(port)) obs.HardwareMonitorPort = port;
                    }
                    else if (field.Equals("Device ID", StringComparison.OrdinalIgnoreCase))
                    {
                        string id = FirstHex(value);
                        if (!IsZeroHex(id)) obs.DeviceId = id;
                        string hint = ExtractParentheticalChipHint(value);
                        if (!string.IsNullOrWhiteSpace(hint)) obs.ChipHint = hint;
                    }
                    else if (field.Equals("Version", StringComparison.OrdinalIgnoreCase))
                    {
                        string version = FirstHex(value);
                        if (!IsZeroHex(version)) obs.Version = version;
                    }
                    continue;
                }

                Match n = nuvotonIsa.Match(line);
                if (n.Success)
                {
                    if (!currentByFamily.TryGetValue("Nuvoton", out LowLevelObservation obs))
                    {
                        obs = new LowLevelObservation { ProbeFamily = "Nuvoton" };
                        currentByFamily["Nuvoton"] = obs;
                        parsed.Add(obs);
                    }
                    obs.HardwareMonitorPort = "0x" + n.Groups["port"].Value.ToUpperInvariant();
                    obs.Lines.Add(line);
                    interesting.Add(line);
                    continue;
                }

                if (line.IndexOf("SuperIO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("Super I/O", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("ISA Sensor Device", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    interesting.Add(line);
                }
            }

            _observations.AddRange(parsed.Where(IsMeaningfulObservation));
            _rawExcerpt = string.Join(Environment.NewLine, interesting.Distinct(StringComparer.OrdinalIgnoreCase));
        }

        private void CorrelateLowLevelData()
        {
            foreach (ProbeNode node in _nodes)
            {
                LowLevelObservation best = FindBestObservation(node);
                if (best == null) continue;
                _matchedObservations.Add(best);

                if (best.DeviceId != "--")
                {
                    node.ChipId = best.DeviceId;
                    node.ChipIdSource = "LHM low-level probe";
                }
                if (best.ConfigPort != "--") node.ConfigPort = best.ConfigPort;
                if (best.HardwareMonitorPort != "--") node.HardwareMonitorPort = best.HardwareMonitorPort;
            }
        }

        private LowLevelObservation FindBestObservation(ProbeNode node)
        {
            // Prefer a line that explicitly names the detected chip.
            foreach (LowLevelObservation obs in _observations)
            {
                if (_matchedObservations.Contains(obs)) continue;
                if (obs.ChipHint != "--" && ContainsChipHint(obs.ChipHint, node.Name, node.ChipSymbol))
                    return obs;
            }

            foreach (LowLevelObservation obs in _observations)
            {
                if (_matchedObservations.Contains(obs)) continue;
                if (VendorFamiliesCompatible(node.Vendor, obs.ProbeFamily)) return obs;
            }
            return null;
        }

        private void AddObservationOnlyNodes()
        {
            foreach (LowLevelObservation obs in _observations)
            {
                if (_matchedObservations.Contains(obs)) continue;
                bool already = _nodes.Any(n =>
                    (obs.DeviceId != "--" && n.ChipId.Equals(obs.DeviceId, StringComparison.OrdinalIgnoreCase)) ||
                    (obs.ChipHint != "--" && ContainsChipHint(obs.ChipHint, n.Name, n.ChipSymbol)));
                if (already) continue;

                _nodes.Add(new ProbeNode
                {
                    Name = obs.ChipHint != "--" ? obs.ChipHint : obs.ProbeFamily + " Super I/O probe",
                    Vendor = obs.ProbeFamily == "Winbond" ? "Winbond / Nuvoton" : obs.ProbeFamily,
                    Family = obs.ProbeFamily,
                    Kind = "LowLevelProbe",
                    Identifier = "probe:" + obs.ProbeFamily.ToLowerInvariant(),
                    ChipSymbol = "--",
                    ChipId = obs.DeviceId,
                    ChipIdSource = obs.DeviceId == "--" ? "--" : "LHM low-level probe",
                    ConfigPort = obs.ConfigPort,
                    HardwareMonitorPort = obs.HardwareMonitorPort,
                    Support = "Unknown/partial chip · report preserved",
                    AccessPath = "PawnIO/LPC diagnostic probe"
                });
            }
        }

        public string StatusText(bool includeSensors = true)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON SUPER I/O / EC READ-ONLY PROBE ===");
            sb.AppendLine($"Refreshed: {LastRefresh:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("Safety: read-only discovery layer; VYRON does not write Super I/O registers in this probe.");
            if (!string.IsNullOrWhiteSpace(LastError)) sb.AppendLine("Error: " + LastError);
            sb.AppendLine($"Detected nodes: {_nodes.Count} · low-level observations: {_observations.Count}");

            foreach (ProbeNode n in _nodes)
            {
                sb.AppendLine();
                sb.AppendLine($"[{n.Kind}] {n.Name}");
                sb.AppendLine($"  Vendor/family: {n.Vendor} / {n.Family}");
                sb.AppendLine($"  Identifier: {n.Identifier}");
                sb.AppendLine($"  Chip symbol: {n.ChipSymbol}");
                sb.AppendLine($"  Chip ID: {n.ChipId} ({n.ChipIdSource})");
                sb.AppendLine($"  Ports: {n.PortSummary}");
                sb.AppendLine($"  Sensors: temp={n.Temperatures}, fan={n.Fans}, pwm/control={n.Controls}, voltage={n.Voltages}, other={n.OtherSensors}");
                sb.AppendLine($"  Access: {n.AccessPath}");
                sb.AppendLine($"  Support: {n.Support}");

                if (includeSensors && n.Sensors.Count > 0)
                {
                    foreach (var s in n.Sensors.Take(48))
                    {
                        string value = s.Value.HasValue ? s.Value.Value.ToString("0.###") : "--";
                        sb.AppendLine($"    - {s.Type}: {s.Name} = {value} [{s.Identifier}]");
                    }
                }
            }

            if (_observations.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Low-level LPC/PawnIO observations:");
                foreach (LowLevelObservation o in _observations)
                    sb.AppendLine($"  {o.ProbeFamily}: cfg={o.ConfigPort}, hwm={o.HardwareMonitorPort}, id={o.DeviceId}, version={o.Version}, hint={o.ChipHint}");
            }
            return sb.ToString();
        }

        public string RawStatusText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== VYRON SUPER I/O RAW DIAGNOSTIC EXCERPT ===");
            sb.AppendLine("Only Super I/O/LPC related lines from LibreHardwareMonitor report are included.");
            sb.AppendLine();
            sb.AppendLine(string.IsNullOrWhiteSpace(_rawExcerpt) ? "-- no low-level Super I/O lines found --" : _rawExcerpt);
            return sb.ToString();
        }

        public string DetailsText(ProbeNode n)
        {
            if (n == null) return "Select a Super I/O / EC node.";
            var sb = new StringBuilder();
            sb.AppendLine(n.Name);
            sb.AppendLine(new string('=', Math.Min(72, Math.Max(8, n.Name.Length))));
            sb.AppendLine($"Type: {n.Kind}");
            sb.AppendLine($"Vendor: {n.Vendor}");
            sb.AppendLine($"Family: {n.Family}");
            sb.AppendLine($"Identifier: {n.Identifier}");
            sb.AppendLine($"Chip symbol: {n.ChipSymbol}");
            sb.AppendLine($"Chip ID: {n.ChipId}");
            sb.AppendLine($"Chip ID source: {n.ChipIdSource}");
            sb.AppendLine($"Configuration port: {n.ConfigPort}");
            sb.AppendLine($"Hardware-monitor base: {n.HardwareMonitorPort}");
            sb.AppendLine($"Access path: {n.AccessPath}");
            sb.AppendLine($"Support: {n.Support}");
            sb.AppendLine();
            sb.AppendLine($"Temperatures: {n.Temperatures}");
            sb.AppendLine($"Fan tachometers: {n.Fans}");
            sb.AppendLine($"PWM/control channels: {n.Controls}");
            sb.AppendLine($"Voltages: {n.Voltages}");
            sb.AppendLine($"Other sensors: {n.OtherSensors}");

            if (n.Properties.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Properties:");
                foreach (var kv in n.Properties) sb.AppendLine($"  {kv.Key}: {kv.Value}");
            }

            if (n.Sensors.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Sensors:");
                foreach (var s in n.Sensors)
                {
                    string value = s.Value.HasValue ? s.Value.Value.ToString("0.###") : "--";
                    sb.AppendLine($"  [{s.Type}] {s.Name}: {value} · {s.Identifier}");
                }
            }

            return sb.ToString();
        }

        private static string ExtractChipSymbol(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier)) return "";
            string[] parts = identifier.Split('/', StringSplitOptions.RemoveEmptyEntries);
            int lpc = Array.FindIndex(parts, x => x.Equals("lpc", StringComparison.OrdinalIgnoreCase));
            if (lpc >= 0 && lpc + 1 < parts.Length) return parts[lpc + 1].ToLowerInvariant();
            return parts.Length > 0 ? parts.Last().ToLowerInvariant() : "";
        }

        private static string GuessVendor(string name, string symbol, string hardwareType)
        {
            string text = (name + " " + symbol).ToLowerInvariant();
            if (text.Contains("nct")) return "Nuvoton";
            if (text.Contains("ite") || Regex.IsMatch(text, @"\bit8[0-9]{3}")) return "ITE";
            if (text.Contains("fintek") || text.Contains("f718")) return "Fintek";
            if (text.Contains("winbond") || text.Contains("w836")) return "Winbond";
            if (text.Contains("atk0110") || text.Contains("asus")) return "ASUS";
            if (text.Contains("smsc")) return "SMSC";
            if (text.Contains("aspeed")) return "ASPEED";
            if (text.Contains("ipmi")) return "IPMI/BMC";
            if (string.Equals(hardwareType, "EmbeddedController", StringComparison.OrdinalIgnoreCase)) return "EC/OEM";
            return "Unknown";
        }

        private static string GuessFamily(string name, string symbol, string hardwareType)
        {
            string text = (name + " " + symbol).ToLowerInvariant();
            if (text.Contains("nct67")) return "NCT67xx";
            if (text.Contains("nct66")) return "NCT66xx";
            if (text.Contains("nct61")) return "NCT61xx";
            if (text.Contains("it86")) return "ITE IT86xx";
            if (text.Contains("it87")) return "ITE IT87xx";
            if (text.Contains("f718")) return "Fintek F718xx";
            if (text.Contains("w836")) return "Winbond W836xx";
            if (string.Equals(hardwareType, "EmbeddedController", StringComparison.OrdinalIgnoreCase)) return "Embedded Controller";
            return "Unknown";
        }

        private static Dictionary<string, CatalogEntry> BuildCatalog()
        {
            var d = new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);
            void Add(string vendor, string family, string support, params string[] symbols)
            {
                foreach (string s in symbols) d[s.ToLowerInvariant()] = new CatalogEntry(vendor, family, support);
            }

            Add("Fintek", "F718xx", "Sensor/control mapping via LHM; GPULAB probe is read-only",
                "f71808e", "f71811", "f71858", "f71862", "f71869", "f71869a", "f71878ad", "f71882", "f71889ad", "f71889ed", "f71889f");
            Add("ITE", "IT86xx", "Sensor/control mapping via LHM; GPULAB probe is read-only",
                "it8613e", "it8620e", "it8625e", "it8628e", "it8631e", "it8638e", "it8655e", "it8665e", "it8686e", "it8688e", "it8689e", "it8696e", "it87952e");
            Add("ITE", "IT87xx", "Sensor/control mapping via LHM; GPULAB probe is read-only",
                "it8705f", "it8712f", "it8716f", "it8718f", "it8720f", "it8721f", "it8726f", "it8728f", "it8771e", "it8772e", "it8790e", "it8792e");
            Add("Nuvoton", "NCT61xx", "Sensor/control mapping via LHM; GPULAB probe is read-only", "nct610xd");
            Add("Nuvoton", "NCT67xx", "Sensor/control mapping via LHM; GPULAB probe is read-only",
                "nct6771f", "nct6776f", "nct6779d", "nct6791d", "nct6792d", "nct6792da", "nct6793d", "nct6795d", "nct6796d", "nct6796dr", "nct6796ds", "nct6797d", "nct6798d", "nct6799d", "nct6701d");
            Add("Nuvoton", "NCT66xx", "Sensor/control mapping via LHM; GPULAB probe is read-only", "nct6683d", "nct6686d", "nct6687d", "nct6687dr");
            Add("Nuvoton", "NCT55xx", "Sensor/control mapping via LHM; GPULAB probe is read-only", "nct5585d");
            Add("Winbond", "W836xx", "Sensor/control mapping via LHM; GPULAB probe is read-only",
                "w83627dhg", "w83627dhgp", "w83627ehf", "w83627hf", "w83627thf", "w83667hg", "w83667hgb", "w83687thf");
            Add("ASUS", "ATK0110", "Legacy ASUS sensor interface", "atk0110");
            Add("IPMI/BMC", "IPMI", "BMC/IPMI sensor interface", "ipmi");
            return d;
        }

        private static bool IsMeaningfulObservation(LowLevelObservation obs)
        {
            if (obs == null) return false;
            return !IsZeroHex(obs.ConfigPort) ||
                   !IsZeroHex(obs.HardwareMonitorPort) ||
                   !IsZeroHex(obs.DeviceId) ||
                   !IsZeroHex(obs.Version) ||
                   (obs.ChipHint != "--" && !string.IsNullOrWhiteSpace(obs.ChipHint));
        }

        private static bool IsZeroHex(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "--") return true;
            string x = value.Trim();
            if (x.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) x = x.Substring(2);
            x = x.TrimStart('0');
            return x.Length == 0;
        }

        private static string CanonicalFamily(string family)
        {
            if (family.Equals("Winbond", StringComparison.OrdinalIgnoreCase)) return "Winbond";
            if (family.Equals("ITE", StringComparison.OrdinalIgnoreCase)) return "ITE";
            if (family.Equals("Fintek", StringComparison.OrdinalIgnoreCase)) return "Fintek";
            if (family.Equals("SMSC", StringComparison.OrdinalIgnoreCase)) return "SMSC";
            if (family.Equals("ASpeed", StringComparison.OrdinalIgnoreCase)) return "ASPEED";
            return family;
        }

        private static string FirstHex(string text)
        {
            Match m = Regex.Match(text ?? "", @"(?<![0-9A-Fa-f])(?<hex>[0-9A-Fa-f]{2,8})h?\b");
            return m.Success ? "0x" + m.Groups["hex"].Value.ToUpperInvariant().PadLeft(4, '0') : "--";
        }

        private static string ExtractParentheticalChipHint(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            MatchCollection matches = Regex.Matches(value, @"\((?<x>[^()]*)\)");
            if (matches.Count == 0) return "";
            for (int i = matches.Count - 1; i >= 0; i--)
            {
                string x = matches[i].Groups["x"].Value.Trim();
                if (Regex.IsMatch(x, @"NCT|IT8|F718|W836|ATK|IPMI", RegexOptions.IgnoreCase)) return x;
            }
            return "";
        }

        private static bool ContainsChipHint(string hint, string name, string symbol)
        {
            string h = Normalize(hint);
            if (h.Length == 0) return false;
            string n = Normalize(name);
            string s = Normalize(symbol);
            return (s.Length > 3 && h.Contains(s)) || (s.Length > 3 && n.Contains(s)) ||
                   (n.Length > 3 && h.Contains(n));
        }

        private static string Normalize(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        }

        private static bool VendorFamiliesCompatible(string vendor, string family)
        {
            if (string.IsNullOrWhiteSpace(vendor) || string.IsNullOrWhiteSpace(family)) return false;
            if (vendor.Equals(family, StringComparison.OrdinalIgnoreCase)) return true;
            // LHM's historical Winbond probe path is also used for Nuvoton chips.
            if (vendor.Equals("Nuvoton", StringComparison.OrdinalIgnoreCase) && family.Equals("Winbond", StringComparison.OrdinalIgnoreCase)) return true;
            if (vendor.Equals("Winbond", StringComparison.OrdinalIgnoreCase) && family.Equals("Nuvoton", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
