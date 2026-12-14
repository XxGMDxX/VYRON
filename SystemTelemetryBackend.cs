using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace GPUControlLab
{
    internal sealed class SystemTelemetryBackend : IDisposable
    {
        internal enum MetricStatus
        {
            Available,
            UnsupportedByHardware,
            UnsupportedByDriver,
            TemporarilyUnavailable,
            InitializationError,
            PermissionDenied,
            Specification
        }

        internal sealed class MetricReading
        {
            public float? Value;
            public string Unit;
            public string Provider;
            public MetricStatus Status;
            public DateTimeOffset UpdatedAtUtc;
            public string Reason;
        }

        public sealed class DeviceTelemetry
        {
            public string Key;
            public string Kind;
            public string Name;
            public float? TemperatureC;
            public float? ClockMhz;
            public float? MemoryClockMhz;
            public float? UsagePercent;
            public float? MemoryUsagePercent;
            public float? FanRpm;
            public float? FanControlPercent;
            public float? PowerW;
            public float? PackageTemperatureC;
            public float? EffectiveClockMhz;
            public string EffectiveClockSource;
            public float? VoltageV;
            public float? MaxTemperatureC;
            public DateTimeOffset UpdatedAtUtc;
            public bool IsStale;
            public Dictionary<string, MetricReading> Metrics = new Dictionary<string, MetricReading>(StringComparer.OrdinalIgnoreCase);
            public List<SensorTelemetry> Details = new List<SensorTelemetry>();
        }

        public sealed class SensorTelemetry
        {
            public string Name;
            public string Type;
            public float? Value;
            public string Unit;
            public string Provider;
            public MetricStatus Status;
            public DateTimeOffset UpdatedAtUtc;
            public string Reason;
        }

        private readonly Computer _computer;
        private readonly List<DeviceTelemetry> _devices = new List<DeviceTelemetry>();
        private readonly object _refreshGate = new object();

        public IReadOnlyList<DeviceTelemetry> Devices
        {
            get { lock (_refreshGate) return _devices.ToArray(); }
        }
        public bool IsOpen { get; private set; }
        public string LastError { get; private set; } = "";
        public double LastRefreshDurationMs { get; private set; }
        public long RefreshCount { get; private set; }

        public SystemTelemetryBackend()
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true
            };
        }

        public bool Open()
        {
            lock (_refreshGate)
            {
                if (IsOpen) return true;

                try
                {
                    _computer.Open();
                    IsOpen = true;
                    LastError = "";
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
        }

        public IReadOnlyList<DeviceTelemetry> Refresh()
        {
            lock (_refreshGate)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                try
                {
                    _devices.Clear();
                    if (!IsOpen) return _devices.ToArray();

                    try
                    {
                        bool updateFailed = false;
                        foreach (IHardware hw in _computer.Hardware)
                        {
                            if (!IsTelemetryHardware(hw.HardwareType))
                                continue;

                            UpdateTree(hw, ref updateFailed);
                            _devices.Add(CreateSnapshot(hw, updateFailed));
                        }

                        LastError = updateFailed ? "One or more telemetry providers returned an update error; values may be stale." : "";
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.Message;
                    }

                    return _devices.ToArray();
                }
                finally
                {
                    stopwatch.Stop();
                    LastRefreshDurationMs = stopwatch.Elapsed.TotalMilliseconds;
                    RefreshCount++;
                }
            }
        }

        private static bool IsTelemetryHardware(HardwareType type)
        {
            return type == HardwareType.Cpu ||
                   type == HardwareType.GpuNvidia ||
                   type == HardwareType.GpuAmd ||
                   type == HardwareType.GpuIntel;
        }

        private static void UpdateTree(IHardware hw, ref bool updateFailed)
        {
            try { hw.Update(); } catch { updateFailed = true; }
            foreach (IHardware sub in hw.SubHardware)
                UpdateTree(sub, ref updateFailed);
        }

        private static DeviceTelemetry CreateSnapshot(IHardware hw, bool stale)
        {
            List<ISensor> sensors = EnumerateSensors(hw).ToList();
            bool cpu = hw.HardwareType == HardwareType.Cpu;

            float? effectiveClock = null;
            string effectiveClockSource = null;
            if (cpu && CpuEffectiveClockBackend.TryRead(sensors, out float effectiveValue, out string source))
            {
                effectiveClock = effectiveValue;
                effectiveClockSource = source;
            }

            DateTimeOffset updatedAt = DateTimeOffset.UtcNow;
            var snapshot = new DeviceTelemetry
            {
                Key = hw.HardwareType + ":" + hw.Identifier,
                Kind = cpu ? "CPU" : "GPU",
                Name = hw.Name,
                TemperatureC = cpu ? ReadCpuTemperature(sensors) : ReadGpuTemperature(sensors),
                ClockMhz = cpu ? ReadCpuClock(sensors) : ReadGpuClock(sensors),
                EffectiveClockMhz = effectiveClock,
                EffectiveClockSource = effectiveClockSource,
                MemoryClockMhz = cpu ? null : ReadGpuMemoryClock(sensors),
                UsagePercent = cpu ? ReadCpuUsage(sensors) : ReadGpuUsage(sensors),
                MemoryUsagePercent = cpu ? null : ReadGpuMemoryUsage(sensors),
                FanRpm = cpu ? null : ReadGpuFanRpm(sensors),
                FanControlPercent = cpu ? null : ReadGpuFanControl(sensors),
                PowerW = cpu ? ReadCpuPower(sensors) : ReadGpuPower(sensors),
                PackageTemperatureC = cpu ? ReadCpuPackageTemperature(sensors) : null,
                VoltageV = cpu ? ReadCpuVoltage(sensors) : null,
                MaxTemperatureC = cpu ? MaxValid(sensors.Where(s => s.SensorType == SensorType.Temperature)) : null,
                UpdatedAtUtc = updatedAt,
                IsStale = stale,
                Details = CreateDetails(sensors, updatedAt, stale)
            };
            snapshot.Metrics = BuildMetrics(snapshot, cpu, effectiveClockSource, updatedAt, stale);
            return snapshot;
        }

        internal static Dictionary<string, MetricReading> BuildMetrics(
            DeviceTelemetry device, bool cpu, string effectiveClockSource, DateTimeOffset updatedAt, bool stale)
        {
            var metrics = new Dictionary<string, MetricReading>(StringComparer.OrdinalIgnoreCase);
            if (cpu)
            {
                AddMetric(metrics, "temperature", device.TemperatureC, "°C", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "package_temperature", device.PackageTemperatureC, "°C", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "clock", device.ClockMhz, "MHz", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "effective_clock", device.EffectiveClockMhz, "MHz", effectiveClockSource ?? "LibreHardwareMonitor", updatedAt,
                    "No APERF/MPERF-derived sensor exposed by the provider");
                AddMetric(metrics, "usage", device.UsagePercent, "%", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "power", device.PowerW, "W", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "voltage", device.VoltageV, "V", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "max_temperature", device.MaxTemperatureC, "°C", "LibreHardwareMonitor", updatedAt);
            }
            else
            {
                AddMetric(metrics, "temperature", device.TemperatureC, "°C", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "core_clock", device.ClockMhz, "MHz", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "memory_clock", device.MemoryClockMhz, "MHz", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "gpu_load", device.UsagePercent, "%", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "memory_load", device.MemoryUsagePercent, "%", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "power", device.PowerW, "W", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "fan_rpm", device.FanRpm, "RPM", "LibreHardwareMonitor", updatedAt);
                AddMetric(metrics, "fan_control", device.FanControlPercent, "%", "LibreHardwareMonitor", updatedAt);
            }
            if (stale)
            {
                foreach (MetricReading metric in metrics.Values)
                {
                    if (metric.Value.HasValue)
                    {
                        metric.Status = MetricStatus.TemporarilyUnavailable;
                        metric.Reason = "Hardware update failed; value may be stale";
                    }
                }
            }

            return metrics;
        }

        private static void AddMetric(Dictionary<string, MetricReading> metrics, string name, float? value,
            string unit, string provider, DateTimeOffset updatedAt, string unavailableReason = "Sensor not exposed by the backend")
        {
            metrics[name] = new MetricReading
            {
                Value = value,
                Unit = unit,
                Provider = provider,
                Status = value.HasValue ? MetricStatus.Available : MetricStatus.UnsupportedByHardware,
                UpdatedAtUtc = updatedAt,
                Reason = value.HasValue ? "" : unavailableReason
            };
        }

        private static List<SensorTelemetry> CreateDetails(List<ISensor> sensors, DateTimeOffset updatedAt, bool stale)
        {
            return sensors
                .Where(s => s.Value.HasValue)
                .Select(s => new SensorTelemetry
                {
                    Name = s.Name,
                    Type = s.SensorType.ToString(),
                    Value = s.Value,
                    Unit = SensorUnit(s.SensorType),
                    Provider = "LibreHardwareMonitor",
                    Status = stale ? MetricStatus.TemporarilyUnavailable : MetricStatus.Available,
                    UpdatedAtUtc = updatedAt,
                    Reason = stale ? "Hardware update failed; value may be stale" : ""
                })
                .ToList();
        }

        private static string SensorUnit(SensorType type)
        {
            return type switch
            {
                SensorType.Temperature => "°C",
                SensorType.Clock => "MHz",
                SensorType.Load => "%",
                SensorType.Power => "W",
                SensorType.Voltage => "V",
                SensorType.Fan => "RPM",
                _ => ""
            };
        }

        private static IEnumerable<ISensor> EnumerateSensors(IHardware hw)
        {
            foreach (ISensor sensor in hw.Sensors)
                yield return sensor;

            foreach (IHardware sub in hw.SubHardware)
            {
                foreach (ISensor sensor in EnumerateSensors(sub))
                    yield return sensor;
            }
        }

        private static float? ReadCpuTemperature(List<ISensor> sensors)
        {
            ISensor preferred = FindTemperature(sensors,
                "CPU Package",
                "Core (Tctl/Tdie)",
                "CPU (Tctl/Tdie)",
                "Core Average",
                "CPU Core");

            if (preferred?.Value != null)
                return preferred.Value.Value;

            return MaxValid(sensors.Where(s => s.SensorType == SensorType.Temperature));
        }

        private static float? ReadCpuPackageTemperature(List<ISensor> sensors)
        {
            return FindTemperature(sensors, "CPU Package", "Package", "Tdie", "Tctl")?.Value;
        }

        private static float? ReadCpuUsage(List<ISensor> sensors)
        {
            ISensor preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Load && s.Value.HasValue &&
                (s.Name.IndexOf("CPU Total", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 string.Equals(s.Name, "CPU", StringComparison.OrdinalIgnoreCase) ||
                 s.Name.IndexOf("Total", StringComparison.OrdinalIgnoreCase) >= 0));
            return preferred?.Value ?? sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Value.HasValue)?.Value;
        }

        private static float? ReadCpuPower(List<ISensor> sensors)
        {
            ISensor preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Power && s.Value.HasValue && s.Value.Value >= 0 &&
                (s.Name.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0));
            return preferred?.Value ?? sensors.FirstOrDefault(s => s.SensorType == SensorType.Power && s.Value.HasValue && s.Value.Value >= 0)?.Value;
        }

        private static float? ReadCpuVoltage(List<ISensor> sensors)
        {
            ISensor preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Voltage && s.Value.HasValue && s.Value.Value > 0 &&
                (s.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("VCore", StringComparison.OrdinalIgnoreCase) >= 0));
            return preferred?.Value;
        }

        private static float? ReadGpuTemperature(List<ISensor> sensors)
        {
            ISensor preferred = FindTemperature(sensors,
                "GPU Core",
                "GPU Temperature",
                "Core",
                "GPU Hot Spot");

            if (preferred?.Value != null)
                return preferred.Value.Value;

            return MaxValid(sensors.Where(s => s.SensorType == SensorType.Temperature));
        }

        private static ISensor FindTemperature(IEnumerable<ISensor> sensors, params string[] names)
        {
            foreach (string name in names)
            {
                ISensor exact = sensors.FirstOrDefault(s =>
                    s.SensorType == SensorType.Temperature &&
                    s.Value.HasValue &&
                    string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;
            }

            foreach (string name in names)
            {
                ISensor partial = sensors.FirstOrDefault(s =>
                    s.SensorType == SensorType.Temperature &&
                    s.Value.HasValue &&
                    s.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
                if (partial != null) return partial;
            }

            return null;
        }

        private static float? ReadCpuClock(List<ISensor> sensors)
        {
            List<float> coreClocks = sensors
                .Where(s => s.SensorType == SensorType.Clock &&
                            s.Value.HasValue &&
                            s.Value.Value > 0 &&
                            s.Name.IndexOf("Bus", StringComparison.OrdinalIgnoreCase) < 0 &&
                            s.Name.IndexOf("Memory", StringComparison.OrdinalIgnoreCase) < 0 &&
                            s.Name.IndexOf("Uncore", StringComparison.OrdinalIgnoreCase) < 0 &&
                            s.Name.IndexOf("Fabric", StringComparison.OrdinalIgnoreCase) < 0 &&
                            s.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(s => s.Value.Value)
                .ToList();

            if (coreClocks.Count > 0)
                return coreClocks.Average();

            List<float> clocks = sensors
                .Where(s => s.SensorType == SensorType.Clock && s.Value.HasValue && s.Value.Value > 0)
                .Select(s => s.Value.Value)
                .ToList();

            return clocks.Count > 0 ? clocks.Average() : null;
        }

        private static float? ReadGpuClock(List<ISensor> sensors)
        {
            ISensor preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Clock &&
                s.Value.HasValue &&
                s.Value.Value > 0 &&
                (string.Equals(s.Name, "GPU Core", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(s.Name, "Core", StringComparison.OrdinalIgnoreCase)));

            if (preferred?.Value != null)
                return preferred.Value.Value;

            preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Clock &&
                s.Value.HasValue &&
                s.Value.Value > 0 &&
                s.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0);

            if (preferred?.Value != null)
                return preferred.Value.Value;

            return sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Clock && s.Value.HasValue && s.Value.Value > 0)?.Value;
        }

        private static float? ReadGpuUsage(List<ISensor> sensors)
        {
            ISensor preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Load && s.Value.HasValue &&
                s.Name.IndexOf("GPU Core", StringComparison.OrdinalIgnoreCase) >= 0);
            if (preferred?.Value != null) return preferred.Value.Value;

            return sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Load && s.Value.HasValue)?.Value;
        }

        private static float? ReadGpuMemoryClock(List<ISensor> sensors)
        {
            ISensor preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Clock && s.Value.HasValue && s.Value.Value > 0 &&
                (s.Name.IndexOf("Memory", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("Mem", StringComparison.OrdinalIgnoreCase) >= 0));
            return preferred?.Value;
        }

        private static float? ReadGpuMemoryUsage(List<ISensor> sensors)
        {
            return sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Load && s.Value.HasValue &&
                (s.Name.IndexOf("Memory Controller", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("GPU Memory", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("Memory Usage", StringComparison.OrdinalIgnoreCase) >= 0))?.Value;
        }

        private static float? ReadGpuFanRpm(List<ISensor> sensors)
        {
            return sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Fan && s.Value.HasValue && s.Value.Value >= 0)?.Value;
        }

        private static float? ReadGpuFanControl(List<ISensor> sensors)
        {
            return sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Control && s.Value.HasValue &&
                s.Value.Value >= 0 && s.Value.Value <= 100)?.Value;
        }

        private static float? ReadGpuPower(List<ISensor> sensors)
        {
            ISensor preferred = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Power && s.Value.HasValue && s.Value.Value >= 0 &&
                (s.Name.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 s.Name.IndexOf("Board", StringComparison.OrdinalIgnoreCase) >= 0));
            if (preferred?.Value != null) return preferred.Value.Value;

            return sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Power && s.Value.HasValue && s.Value.Value >= 0)?.Value;
        }

        private static float? MaxValid(IEnumerable<ISensor> sensors)
        {
            List<float> values = sensors
                .Where(s => s.Value.HasValue)
                .Select(s => s.Value.Value)
                .Where(v => v > -50 && v < 150)
                .ToList();

            return values.Count > 0 ? values.Max() : null;
        }

        public void Dispose()
        {
            lock (_refreshGate)
            {
                try { _computer.Close(); } catch { }
                IsOpen = false;
                _devices.Clear();
            }
        }
    }
}
