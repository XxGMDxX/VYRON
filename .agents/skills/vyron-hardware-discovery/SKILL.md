---
name: vyron-hardware-discovery
description: Read-only discovery workflow for Vyron hardware and capability providers.
---

# Vyron hardware discovery

Use the existing provider/capability layer first. Separate identity, capability, telemetry and write support. Prefer documented Windows APIs, WMI as a bounded complement, CPUID only when supported, and LibreHardwareMonitor for live sensors. Unknown hardware is compatible when a generic provider can observe it; never turn a model list into a compatibility gate.

Validation: record source, status, timestamp and failure reason; never probe hardware with exploratory writes.

## Procedure

- Start with `graphify query`/`outline` and existing providers before adding raw hardware code.
- Build one snapshot per refresh cycle and let the common UI consume it; legacy vendor fallbacks may remain for provider-specific gaps but must label their source and must not contradict the consolidated snapshot silently.
- Give each property its own source priority and preserve `Available`, `Unsupported`, `NotAvailable`, `PermissionDenied`, `ReadError`, `Estimated` and the implementation's stale equivalent (`TemporarilyUnavailable`) distinctly.
- Merge providers by stable logical device key, union capabilities, and record vendor/name/property conflicts.
- Keep discovery and telemetry read-only; capability detection never grants write permission.

## Validation

Run root and public builds/tests and `graphify update .` after source changes. A backend is incomplete until its failure path, stale behavior, source evidence and absence of exploratory writes are tested or documented.
