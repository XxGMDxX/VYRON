# Regression report — initial pass

## Automated checks

- Root Release build: passed, 0 errors, 0 warnings.
- Public Release build: passed, 0 errors, 0 warnings.
- ARM64 RID compile/publish probe: root and public projects compiled and published self-contained with `-r win-arm64`; the project selects `AnyCPU` for that RID. Default x64 builds and both test suites remain green. This proves packaging only, not ARM64 execution or native-driver compatibility.
- Public CPU discovery includes a read-only Windows topology path and source-status fields; compile verification passed.
- Added `GitHub_Public\Tests\CpuDiscoveryTests.cs`, `HardwareInventoryTests.cs` and telemetry/presentation coverage for read-only Windows topology, unsupported CPUID-leaf fixtures, cache relation parsing and SMBIOS length clamping, raw CPUID core-type presentation without P/E relabeling, architecture no-fabrication, injected WMI failure/runtime-source/no-fabrication invariants, single-flight CPU identity loading, authoritative-provider resolution, per-capability source provenance, multi-provider arbitration including device-kind contradictions, failed-provider write-safety, malformed variable-record fixtures, concurrent `Dispose`/`Refresh` lifecycle races, unsupported-versus-stale metric status and a live telemetry host sample; current result: 45/45 public tests passed on this Windows host.
- Added `Tests\LabTelemetrySettingsTests.cs`, `Tests\CpuDiscoveryLabTests.cs`, and shared `CpuDiscoveryTests.cs`/`HardwareInventoryTests.cs` fixtures with provider-name failure, injected WMI failure, single-flight CPU identity loading, SMBIOS length clamping, authoritative-provider resolution, per-capability source provenance, multi-provider arbitration, concurrent telemetry snapshots and `Dispose`/`Refresh` lifecycle races, remote HTTPS/loopback endpoint policy, shared CPU presentation and telemetry instrumentation coverage; current lab result: 40/40 passed.
- Telemetry update failures now mark root and public snapshots as potentially stale; the public metrics path propagates `TemporarilyUnavailable`. Compile and test verification passed.
- Root and public forms now unsubscribe/subscribe to Windows power-mode events and request a read-only telemetry refresh on resume; physical suspend/resume and driver-reset behavior remains unverified.
- Public self-contained application and updater publishes now complete successfully; both expected executables exist and no `CpuSpecsCatalog.json` remains in the output scan.
- Root laboratory self-contained publish also completes successfully; `bin\Release\net10.0-windows\win-x64\publish\VYRON.exe` exists and contains no retired catalog file.
- Public dead-code cleanup: the five disabled OpenCL/LabLink/clock-control blocks were removed; public build and tests remain green.
- Local safety re-audit: fan restore paths, Sandbox allowlists/readback, native cleanup and Fan Center manual/curve capability exposure were reviewed; physical restore and remote telemetry behavior are not claimed without hardware execution.
- Remote telemetry re-audit: default endpoint is now empty, enabled transport requires HTTPS (or loopback HTTP for local lab use), runtime tokens are not persisted or echoed in sanitized errors, and disabled outbox persistence is honored; server-side credential rotation and live endpoint verification remain required.
- Root laboratory project now links the same read-only CPU discovery providers and exposes `cpu status` asynchronously in its diagnostic console; root Release build and lab test remain green.
- Root laboratory capability inventory now consumes the same asynchronous CPU identity snapshot under `cpu:system:0`, avoiding a second discovery pass; root build and lab suite remain green.
- Stale telemetry capability cleanup: generic and Intel GPU providers now retain identity but suppress dynamic-read capabilities for stale snapshots.
- Retired `CpuSpecsCatalog.json`: no files remain in the repository/output scan; both publish scripts guard against its reappearance.
- The GitHub Actions package path was audited after release publication and no longer copies the retired catalog; it explicitly fails if the catalog enters the package or ZIP.
- Both root and public projects now compile/publish for `win-arm64` after removing the unconditional x64 platform constraint. This is a packaging check, not a claim of runtime compatibility on ARM64 hardware.
- The public GitHub Actions workflow now runs the same ARM64 publish probe and rejects the retired catalog before producing release assets.
- Capability merge regression: provider conflicts are recorded and capabilities are unioned; vendor, name and device-kind contradictions are retained as notes, while provider failures (including provider-name failures) advertise no control capability; public suite now passes 45/45.
- Fan safety regression: the public suite covers restoration attempts for successful and failed endpoint restores; the shutdown path now covers every touched endpoint and preserves existing fallback restores. NVML/NVAPI fan UI, console controls and endpoint drivers, plus NVML offset application, check the selected device and per-operation write exports before invoking native writes; shutdown restores remain best-effort by design.
- CodeContext tests: 45 passed, 1 failed. The failure is `StatsCalculatorTests.Calculate_FormatsTimeCorrectly`, an expected-time formatting assertion outside Vyron. The run also reports NU1603 because `ModelContextProtocol 0.2.0-preview.1` resolves for the requested preview range; this is a tool-repository issue, not a Vyron product dependency.

## Not yet verified

- Physical Fintek, Aura SMBus, Dell, NVIDIA and AMD hardware.
- Suspension/resume and driver reset behavior.
- ARM64 execution.
- Multisocket and multi-group fixtures.
- Fan restoration after every backend failure mode.
