# Static CPU database migration

## Result

`GitHub_Public\CpuSpecsCatalog.cs` and `CpuSpecsCatalog.json` were removed from the public build. `CpuIdentityBackend` no longer performs exact-name matching or fills detected fields from SKU data.

## Runtime sources retained

- `Win32_Processor` for Windows-reported identity and topology.
- Registry fallback for basic processor identity and nominal clock.
- CPUID guarded by `X86Base.IsSupported` for x86/x64 vendor, brand, family/model/stepping, caches, virtualization and frequency leaves.
- LibreHardwareMonitor for live sensor values.

## Safety rule

An unavailable value remains `N/A`. TDP, turbo, microarchitecture, codename and missing core counts are not inferred from a commercial model name.

## Remaining work

The runtime migration and fixture coverage are complete for the available test environment. Remaining validation is hardware-dependent: exercise physical CPU/GPU/Super-I/O backends, run controlled before/after polling measurements, and validate ARM64 native-driver behavior. These are validation milestones, not reasons to reintroduce a commercial CPU catalog.
