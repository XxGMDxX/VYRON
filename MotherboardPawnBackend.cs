using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LibreHardwareMonitor.Hardware;

namespace GPUControlLab
{
    internal sealed class MotherboardPawnBackend : IDisposable
    {
        private readonly Computer _computer;
        private readonly List<ControlChannel> _controls = new List<ControlChannel>();
        private readonly List<FanChannel> _fans = new List<FanChannel>();
        private readonly List<ISensor> _temps = new List<ISensor>();
        private readonly List<ISensor> _voltages = new List<ISensor>();
        private readonly HashSet<string> _hardwareNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<HardwareNodeSnapshot> _hardwareNodes = new List<HardwareNodeSnapshot>();

        public sealed class SensorSnapshot
        {
            public string Name;
            public string Type;
            public string Identifier;
            public float? Value;
        }

        public sealed class HardwareNodeSnapshot
        {
            public string Name;
            public string Identifier;
            public string HardwareType;
            public string ParentIdentifier;
            public readonly Dictionary<string, string> Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<SensorSnapshot> Sensors = new List<SensorSnapshot>();

            public int Count(string sensorType) => Sensors.Count(s => string.Equals(s.Type, sensorType, StringComparison.OrdinalIgnoreCase));
        }

        public sealed class ControlChannel
        {
            public int Id;
            public string Hardware;
            public string Name;
            public ISensor Sensor;
            public IControl Control;
        }

        public sealed class FanChannel
        {
            public int Id;
            public string Hardware;
            public string Name;
            public ISensor Sensor;
        }

        public IReadOnlyList<ControlChannel> Controls => _controls;
        public IReadOnlyList<FanChannel> Fans => _fans;
        public int TemperatureCount => _temps.Count;
        public int VoltageCount => _voltages.Count;
        public IReadOnlyCollection<string> HardwareNames => _hardwareNames;
        public IReadOnlyList<HardwareNodeSnapshot> HardwareNodes => _hardwareNodes;
        public bool IsOpen { get; private set; }
        public string LastError { get; private set; } = "";

        public MotherboardPawnBackend()
        {
            _computer = new Computer
            {
                IsMotherboardEnabled = true,
                IsControllerEnabled = true,
                IsCpuEnabled = true
            };
        }

        public bool Open()
        {
            try
            {
                _computer.Open();
                IsOpen = true;
                Refresh();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                IsOpen = false;
                return false;
            }
        }

        public void Refresh()
        {
            if (!IsOpen) return;

            _controls.Clear();
            _fans.Clear();
            _temps.Clear();
            _voltages.Clear();
            _hardwareNames.Clear();
            _hardwareNodes.Clear();

            int controlId = 0;
            int fanId = 0;

            foreach (IHardware hw in _computer.Hardware)
                Visit(hw, ref controlId, ref fanId);
        }

        private void Visit(IHardware hw, ref int controlId, ref int fanId)
        {
            if (!string.IsNullOrWhiteSpace(hw.Name)) _hardwareNames.Add(hw.Name);
            try { hw.Update(); } catch { }

            var node = new HardwareNodeSnapshot
            {
                Name = hw.Name ?? "--",
                Identifier = hw.Identifier?.ToString() ?? "--",
                HardwareType = hw.HardwareType.ToString(),
                ParentIdentifier = hw.Parent?.Identifier?.ToString() ?? "--"
            };
            try
            {
                foreach (var kv in hw.Properties)
                    node.Properties[kv.Key] = kv.Value;
            }
            catch { }

            foreach (ISensor s in hw.Sensors)
            {
                node.Sensors.Add(new SensorSnapshot
                {
                    Name = s.Name ?? "--",
                    Type = s.SensorType.ToString(),
                    Identifier = s.Identifier?.ToString() ?? "--",
                    Value = s.Value
                });
                if (s.SensorType == SensorType.Control && s.Control != null)
                {
                    _controls.Add(new ControlChannel
                    {
                        Id = controlId++,
                        Hardware = hw.Name,
                        Name = s.Name,
                        Sensor = s,
                        Control = s.Control
                    });
                }
                else if (s.SensorType == SensorType.Fan)
                {
                    _fans.Add(new FanChannel
                    {
                        Id = fanId++,
                        Hardware = hw.Name,
                        Name = s.Name,
                        Sensor = s
                    });
                }
                else if (s.SensorType == SensorType.Temperature)
                {
                    _temps.Add(s);
                }
                else if (s.SensorType == SensorType.Voltage)
                {
                    _voltages.Add(s);
                }
            }

            _hardwareNodes.Add(node);

            foreach (IHardware sub in hw.SubHardware)
                Visit(sub, ref controlId, ref fanId);
        }

        public bool SetManual(int id, float percent, out string message)
        {
            message = "";
            if (id < 0 || id >= _controls.Count)
            {
                message = "Control ID inválido.";
                return false;
            }

            if (_controls[id].Control == null)
            {
                message = "Control channel unavailable; no write was attempted.";
                return false;
            }

            percent = Math.Clamp(percent, 0f, 100f);

            try
            {
                _controls[id].Control.SetSoftware(percent);
                Refresh();
                message = $"{_controls[id].Hardware} / {_controls[id].Name} -> {percent:0}% (Software)";
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }

        public bool SetDefault(int id, out string message)
        {
            message = "";
            if (id < 0 || id >= _controls.Count)
            {
                message = "Control ID inválido.";
                return false;
            }

            if (_controls[id].Control == null)
            {
                message = "Control channel unavailable; no restore was attempted.";
                return false;
            }

            try
            {
                _controls[id].Control.SetDefault();
                Refresh();
                message = $"{_controls[id].Hardware} / {_controls[id].Name} -> Default/BIOS";
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }

        public void RestoreAllDefault()
        {
            foreach (var c in _controls)
            {
                try { c.Control.SetDefault(); } catch { }
            }
        }

        public string GetLibreHardwareMonitorReport()
        {
            if (!IsOpen) return "";
            try { return _computer.GetReport() ?? ""; }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return "";
            }
        }

        public string StatusText()
        {
            Refresh();
            var sb = new StringBuilder();
            sb.AppendLine("=== Motherboard / PawnIO / LibreHardwareMonitor ===");
            sb.AppendLine($"Open: {IsOpen}");
            if (!string.IsNullOrWhiteSpace(LastError))
                sb.AppendLine("LastError: " + LastError);

            sb.AppendLine();
            sb.AppendLine($"Controls ({_controls.Count}):");
            foreach (var c in _controls)
            {
                string mode = c.Control.ControlMode.ToString();
                string value = c.Sensor.Value.HasValue ? c.Sensor.Value.Value.ToString("0.##") : "--";
                string sw = c.Control.ControlMode == ControlMode.Software
                    ? $" software={c.Control.SoftwareValue:0}%"
                    : "";
                sb.AppendLine($"  [{c.Id}] {c.Hardware} / {c.Name} | value={value}% | mode={mode}{sw}");
            }

            sb.AppendLine();
            sb.AppendLine($"Fan sensors ({_fans.Count}):");
            foreach (var f in _fans)
            {
                string rpm = f.Sensor.Value.HasValue ? f.Sensor.Value.Value.ToString("0") : "--";
                sb.AppendLine($"  [{f.Id}] {f.Hardware} / {f.Name} | RPM={rpm}");
            }

            sb.AppendLine();
            sb.AppendLine($"Hardware tree ({_hardwareNames.Count}):");
            foreach (string name in _hardwareNames.Take(20))
                sb.AppendLine($"  {name}");

            sb.AppendLine();
            sb.AppendLine("Temperatures:");
            foreach (var t in _temps.Take(32))
            {
                string temp = t.Value.HasValue ? t.Value.Value.ToString("0.##") : "--";
                sb.AppendLine($"  {t.Hardware.Name} / {t.Name} = {temp} °C");
            }

            sb.AppendLine();
            sb.AppendLine("Voltages:");
            foreach (var v in _voltages.Take(32))
            {
                string value = v.Value.HasValue ? v.Value.Value.ToString("0.###") : "--";
                sb.AppendLine($"  {v.Hardware.Name} / {v.Name} = {value} V");
            }

            return sb.ToString();
        }

        public void Dispose()
        {
            try { RestoreAllDefault(); } catch { }
            try { _computer.Close(); } catch { }
            IsOpen = false;
        }
    }
}
