using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GPUControlLab.Core
{
    internal sealed class HardwareDeviceInfo
    {
        private readonly HashSet<string> _backends = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _notes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<HardwareCapability, HashSet<string>> _capabilitySources = new Dictionary<HardwareCapability, HashSet<string>>();

        public string Key { get; set; } = "";
        public HardwareDeviceKind Kind { get; set; } = HardwareDeviceKind.Unknown;
        public HardwareVendor Vendor { get; set; } = HardwareVendor.Unknown;
        public string Name { get; set; } = "Unknown device";
        public HardwareCapability Capabilities { get; set; } = HardwareCapability.None;

        public IReadOnlyCollection<string> Backends => _backends;
        public IReadOnlyCollection<string> Notes => _notes;

        public void AddBackend(string backend)
        {
            if (!string.IsNullOrWhiteSpace(backend))
                _backends.Add(backend.Trim());
        }

        public void AddNote(string note)
        {
            if (!string.IsNullOrWhiteSpace(note))
                _notes.Add(note.Trim());
        }

        public void RecordCapabilitySources(string backend)
        {
            if (string.IsNullOrWhiteSpace(backend)) return;
            foreach (HardwareCapability capability in Enum.GetValues(typeof(HardwareCapability)))
            {
                if (capability == HardwareCapability.None || !Has(capability)) continue;
                if (!_capabilitySources.TryGetValue(capability, out HashSet<string> sources))
                    _capabilitySources[capability] = sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                sources.Add(backend.Trim());
            }
        }

        public IReadOnlyCollection<string> SourcesFor(HardwareCapability capability) =>
            _capabilitySources.TryGetValue(capability, out HashSet<string> sources)
                ? sources
                : Array.Empty<string>();

        public void MergeFrom(HardwareDeviceInfo other)
        {
            if (other == null) return;

            Capabilities |= other.Capabilities;
            if (Kind != HardwareDeviceKind.Unknown && other.Kind != HardwareDeviceKind.Unknown && Kind != other.Kind)
                AddNote($"Provider kind conflict: retained {Kind}, also reported {other.Kind} from {string.Join(" + ", other.Backends)}.");
            if (Vendor != HardwareVendor.Unknown && other.Vendor != HardwareVendor.Unknown && Vendor != other.Vendor)
                AddNote($"Provider vendor conflict: retained {Vendor}, ignored {other.Vendor} from {string.Join(" + ", other.Backends)}.");
            if (!string.IsNullOrWhiteSpace(Name) && Name != "Unknown device" &&
                !string.IsNullOrWhiteSpace(other.Name) && other.Name != "Unknown device" &&
                !string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase))
                AddNote($"Provider name conflict: retained '{Name}', also reported '{other.Name}'.");
            if (!string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase))
                AddNote($"Identity correlation: merged provider key '{other.Key}'.");
            if (Vendor == HardwareVendor.Unknown && other.Vendor != HardwareVendor.Unknown)
                Vendor = other.Vendor;
            if ((string.IsNullOrWhiteSpace(Name) || Name == "Unknown device") && !string.IsNullOrWhiteSpace(other.Name))
                Name = other.Name;

            foreach (string backend in other.Backends)
                AddBackend(backend);
            foreach (string note in other.Notes)
                AddNote(note);
            foreach (var source in other._capabilitySources)
            {
                if (!_capabilitySources.TryGetValue(source.Key, out HashSet<string> targets))
                    _capabilitySources[source.Key] = targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string backend in source.Value)
                    targets.Add(backend);
            }
        }

        public bool Has(HardwareCapability capability) =>
            (Capabilities & capability) == capability;

        public int CapabilityCount()
        {
            int count = 0;
            foreach (HardwareCapability cap in Enum.GetValues(typeof(HardwareCapability)))
            {
                if (cap != HardwareCapability.None && Has(cap))
                    count++;
            }
            return count;
        }

        public string CapabilitySummary()
        {
            return string.Join(", ", Enum.GetValues(typeof(HardwareCapability))
                .Cast<HardwareCapability>()
                .Where(c => c != HardwareCapability.None && Has(c))
                .Select(HardwareCapabilityNames.Display));
        }

        public string ToDetailedText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Name);
            sb.AppendLine(new string('=', Math.Max(8, Math.Min(72, Name.Length))));
            sb.AppendLine($"Type: {Kind}");
            sb.AppendLine($"Vendor: {Vendor}");
            sb.AppendLine($"Logical key: {Key}");
            sb.AppendLine($"Backends: {(Backends.Count > 0 ? string.Join(" + ", Backends) : "--")}");
            sb.AppendLine();
            sb.AppendLine("Capabilities:");

            foreach (HardwareCapability cap in Enum.GetValues(typeof(HardwareCapability)))
            {
                if (cap == HardwareCapability.None) continue;
                string source = SourcesFor(cap).Count > 0 ? " (source: " + string.Join(" + ", SourcesFor(cap)) + ")" : "";
                sb.AppendLine($"  {(Has(cap) ? "[x]" : "[ ]")} {HardwareCapabilityNames.Display(cap)}{source}");
            }

            if (Notes.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Notes:");
                foreach (string note in Notes)
                    sb.AppendLine("  - " + note);
            }

            return sb.ToString();
        }
    }

    internal static class HardwareCapabilityNames
    {
        public static string Display(HardwareCapability capability)
        {
            return capability switch
            {
                HardwareCapability.Identity => "Identity",
                HardwareCapability.TemperatureRead => "Temperature read",
                HardwareCapability.CoreClockRead => "Core clock read",
                HardwareCapability.MemoryClockRead => "Memory clock read",
                HardwareCapability.UtilizationRead => "Utilization read",
                HardwareCapability.VramRead => "VRAM read",
                HardwareCapability.PowerRead => "Power read",
                HardwareCapability.PowerLimitRead => "Power limit read",
                HardwareCapability.VbiosRead => "VBIOS read",
                HardwareCapability.FanRpmRead => "Fan RPM read",
                HardwareCapability.FanPwmRead => "Fan PWM read",
                HardwareCapability.FanPwmWrite => "Fan PWM write",
                HardwareCapability.FanAutoRestore => "Fan auto/default restore",
                HardwareCapability.CoreClockOffsetRead => "Core offset read",
                HardwareCapability.CoreClockOffsetWrite => "Core offset write",
                HardwareCapability.MemoryClockOffsetRead => "Memory offset read",
                HardwareCapability.MemoryClockOffsetWrite => "Memory offset write",
                HardwareCapability.OpenClCompute => "OpenCL compute",
                HardwareCapability.FanCurve => "Software fan curve",
                HardwareCapability.HotspotTemperatureRead => "Hotspot temperature read",
                HardwareCapability.VoltageRead => "Voltage read",
                HardwareCapability.IntakeTemperatureRead => "Intake temperature read",
                HardwareCapability.ManualFanTuningSupport => "Manual fan tuning support detected",
                HardwareCapability.ManualGfxTuningSupport => "Manual GFX tuning support detected",
                HardwareCapability.ManualVramTuningSupport => "Manual VRAM tuning support detected",
                HardwareCapability.ManualPowerTuningSupport => "Manual power tuning support detected",
                HardwareCapability.MotherboardIdentityRead => "Motherboard identity read",
                HardwareCapability.BiosInfoRead => "BIOS/UEFI information read",
                HardwareCapability.PciExpressTopologyRead => "PCI/PCIe topology read",
                HardwareCapability.PciExpressLinkRead => "PCIe current/max link read",
                HardwareCapability.SuperIoSensorRead => "Super I/O sensor tree read",
                HardwareCapability.ChipsetInfoRead => "Chipset/platform controller information",
                HardwareCapability.SuperIoIdentityRead => "Super I/O / EC identity read",
                HardwareCapability.EmbeddedControllerRead => "Embedded controller sensor access",
                HardwareCapability.SuperIoProbeReport => "Super I/O low-level diagnostic probe",
                _ => capability.ToString()
            };
        }
    }
}
