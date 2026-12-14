# Ponytail / REA audit report

## Ponytail

The repository-local Ponytail skill was available and applied in Full mode. The official Ponytail marketplace/plugin was then installed at version 5.4.0, including `ponytail-audit`, `ponytail-review` and `ponytail-debt`. The first implementation removes the smallest complete dependency surface: backend field, calls, project content item, publish copy, catalog source/data, and stale current documentation. The debt scan found no `shortcut:` or `ponytail:` markers.

## REA / ReVa

- REA MCP server is available in the agent environment (`rea-agents 7.1.0`).
- Ghidra is reported available as an REA provider candidate.
- No `ghidra` or `reva` executable is available on the Windows PATH.
- A binary inspection was not used for this source-only CPU change; the required built artifact is on a Windows path not accessible to the Linux-hosted REA provider in this session.
- No proprietary decompiled code was added.

Ponytail review caught and corrected one regression during this pass: package count was initially written into the socket-designation field; it is now exposed separately.

The follow-up review found two concrete issues and fixed them: capability merges now record conflicting provider names/vendors, and shutdown attempts automatic fan restoration for every touched endpoint while continuing after individual failures. Tests cover both paths.

The lean pass then removed five non-compiling `#if false` blocks from the public WinForms form. The corresponding laboratory features were left intact in the root edition.

The security pass removed the committed lab token, added environment overrides, and added a passing token-gating test. The old server-side credential still needs rotation if it was ever shared.

The final publish check completed the public application, updater and root laboratory executable outputs. The expected output trees contain no retired CPU catalog file.

The native interop audit also verified idempotent cleanup paths for NVML, NVAPI, ADL and ADLX. ADLX required-export and initialization-failure branches now release a loaded DLL and partial state immediately instead of waiting for process shutdown.

Dependency check: both root and public projects resolve `System.Management` 10.0.2; NuGet reports 11.0.1 as newer. It was not upgraded automatically because the projects target .NET 10 and the compatibility/native WMI impact requires a separate validation pass. No redundant MCP, REA or Ponytail dependency is added to the product.

Remote telemetry security review: runtime tokens are now environment/session-only, are not serialized by settings save, and are redacted from sanitized diagnostic text. The default endpoint is blank and transport policy is enforced before upload.

The follow-up consolidation removed the reduced root-only telemetry implementation: both root and public projects now link the same metric-status, stale-value and effective-clock backend. Hybrid CPU reporting also preserves the raw CPUID.1A core-type value without relabeling it as P-core/E-core, process bitness is not used as a physical-architecture fallback, and unsupported CPUID leaves are covered by an injected fixture. The resulting suites pass 45/45 public tests and 40/40 laboratory tests.

The native interop follow-up bounds Windows topology/CPU-set buffer sizes before allocation and validates returned lengths, reducing overflow and malformed-response risk without changing the read-only discovery path.

Ponytail update audit: the published ZIP was inspected and the stale catalog was reproduced through the real updater in an isolated target. The smallest complete repair cleans publish outputs, generates the expected ZIP, validates stable GitHub candidates/digests and download length, validates archive paths, verifies required executables/version after copy and surfaces post-confirmation failures. ReVa was not needed because the updater issue was fully explained by managed source and package evidence.

Follow-up review found one remaining CI packaging path that still copied the retired catalog and one unconditional x64 project target that blocked ARM64 publication. Both were repaired and rechecked; the CI workflow now rejects the catalog, and root/public ARM64 publish probes complete successfully. These changes do not claim ARM64 runtime or native-driver compatibility.

## Persistent Vyron skills

The six repository skills under `.agents/skills/` now include reproducible procedures, evidence requirements, failure/safety boundaries and validation layers for CPU architecture, discovery, hardware research, safety, native interop and regression testing. They are development guidance only and are not product runtime dependencies.

## Other tools

`dotnet` and `gh` are available. `dotnet-counters`, `dotnet-trace` and `dotnet-dump` are not on PATH. No Git metadata is present in the working directory.
