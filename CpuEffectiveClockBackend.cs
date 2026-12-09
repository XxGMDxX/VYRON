using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace GPUControlLab
{
    internal static class CpuEffectiveClockBackend
    {
        public static bool TryRead(List<ISensor> sensors, out float value, out string source)
        {
            value = 0;
            source = "";
            ISensor sensor = sensors.FirstOrDefault(s =>
                s.SensorType == SensorType.Clock && s.Value.HasValue && s.Value.Value > 0 &&
                (Contains(s.Name, "Effective") || Contains(s.Name, "APERF") || Contains(s.Name, "Average Clock")));
            if (sensor == null) return false;
            value = sensor.Value.Value;
            source = Contains(sensor.Name, "APERF") || Contains(sensor.Name, "Effective")
                ? "LibreHardwareMonitor (APERF/MPERF-derived sensor)"
                : "LibreHardwareMonitor (effective-clock sensor)";
            return true;
        }

        private static bool Contains(string value, string text) =>
            value?.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
