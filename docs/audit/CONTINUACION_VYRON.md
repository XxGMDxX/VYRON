# Continuación VYRON

## Completed

1. Baseline compilation of root and public projects.
2. Inventory of hardware backends, Sandbox, telemetry and public release tree.
3. Removal of the public commercial CPU specification catalog.
4. Graph update after the code change.
5. Environment-gated lab telemetry configuration and stale-snapshot reporting, with public metric status distinguishing unsupported sensors from stale measured values; remote uplink now requires HTTPS (or loopback HTTP for local lab use) and has no default endpoint.
6. Publish-script guards preventing the retired CPU catalog from returning to output folders.
7. Dynamic CPU identity/topology pipeline using runtime sources only, with property evidence, provider conflicts, SMBIOS fallback, architecture reporting and common inventory key `cpu:system:0`.
8. CPU identity loading now uses a single-flight task so repeated callers reuse one static WMI/CPUID/topology snapshot.
9. Capability arbitration and failure handling hardened: provider kind/name conflicts are recorded, failed providers advertise no control capabilities, `FanCurve` requires verified write plus automatic restore, motherboard PWM bits require actual sensor/control objects, and both root/public suites reuse the inventory fixtures.
10. Aura Sandbox RGB writes and session restores now verify every affected register by readback; allowlists and volatile-only flash protections remain active.
11. Fan endpoints now distinguish manual-control support from curve support; read-only endpoints do not expose a write slider or Manual mode.
12. ADLX required-export and initialization-failure paths now release the loaded native library immediately, preserving safe retries.
13. User-initiated NVML/NVAPI fan and clock-offset writes now check device availability and per-operation write exports in UI, console and endpoint drivers; shutdown restores remain best-effort recovery paths.
14. Root/public x64 publication and self-contained ARM64 publication probes completed with no retired CPU catalog in outputs. ARM64 now also avoids the previous global x64 `PlatformTarget`; runtime/native-driver execution is still not claimed without ARM64 hardware.
15. Root and public projects now share the same telemetry backend, including metric status, effective-clock provenance, detail snapshots and stale-value handling; the former reduced root-only implementation was removed.
16. Native topology and CPU-set buffer sizes are now bounded before `int` conversion/allocation, and returned CPU-set sizes are validated; x64/ARM64 compile probes and both test suites remain green.
17. Update-system audit completed: the published ZIP was inspected, the stale catalog propagation was reproduced in an isolated target, and the updater/publish pipeline was repaired with clean outputs, exact asset/digest validation, safe archive paths, required-file/version verification and visible post-confirmation errors. See `UPDATE_SYSTEM_AUDIT.md`.
18. Final update hardening: v1.0.9 is published as a stable release; successful updater application preserves absolute paths across elevation, removes its temporary package/staging artifacts, and CI checks the release tag against the executable file version in addition to rejecting the retired catalog.

## Next safe milestones

1. Replace string-only CPU identity output with property-level status/source while preserving the current UI. **Completed for UI and root console output through the shared `CpuIdentityPresentation` formatter; diagnostic fixtures are shared across root/public tests.**
2. Add a read-only topology snapshot using documented Windows processor-group, logical-processor, core/package and NUMA APIs. **Completed in the current iteration.**
   The laboratory project now consumes the same providers through `cpu status`; no write capability is exposed by this path.
3. Add test fixtures for WMI failure, unsupported CPUID leaves, hybrid CPU sets, cache relation records and missing sensors. **Basic Windows topology/source, unsupported CPUID-leaf fixture, cache, SMBIOS length clamping, raw CPUID core-type presentation without P/E relabeling, architecture no-fabrication, hybrid-efficiency, injected WMI failure, single-flight CPU identity loading, authoritative-provider resolution, per-capability source provenance, multi-provider arbitration, concurrent telemetry snapshots including Dispose/Refresh races, unsupported-versus-stale metric status, remote endpoint policy, provider-conflict and write-safety fixtures completed; public 45/45 and root/lab 40/40 pass. Physical-backend matrix remains open.**
4. Consolidate provider values before UI rendering; do not add hardware writes.
   CPU identity now enters the common inventory from the existing asynchronous snapshot under `cpu:system:0`; no second discovery pass is performed.
5. Measure polling and UI refresh costs before changing timers. **Refresh count/duration instrumentation and serialized telemetry lifecycle access exist; controlled before/after measurements remain open.**
6. Re-audit fan restore, Sandbox allowlists and remote telemetry before release. **Fan restore, Sandbox allowlists/readback and local capability exposure have been re-audited; remote telemetry and physical restore behavior remain open.**
7. Exercise the new power-resume refresh path on supported Windows hardware and record driver-reset behavior.
8. Continue extracting independent presentation/coordination components from `MainForm` without moving hardware writes into discovery. **CPU presentation and power-resume handling are extracted; the broader WinForms hub remains open.**

## Security warning

The lab branch now requires `VYRON_LAB_TOKEN` and is disabled by default. Rotate the previously committed credential on the paired server before re-enabling laboratory uploads.

## Constraints

Do not use catalog data to recognize CPUs. Do not enable writes from discovery. Do not claim hardware compatibility from compilation or simulated fixtures alone. ARM64 evidence currently proves packaging only, not runtime/native-driver execution. Physical validation remains required for Fintek F71869A/F71811, ASUS B450-F, Dell OptiPlex 7090, NVIDIA/AMD control paths, EC/SMBus and suspension/driver-reset behavior.
