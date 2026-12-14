---
name: vyron-cpu-architecture
description: Dynamic CPU identity, topology and hybrid-processor investigation for Vyron.
---

# Vyron CPU architecture

Guard CPUID with `X86Base.IsSupported`. Check maximum leaves before every leaf/subleaf. Use Windows processor groups, logical-processor information and CPU sets for topology; do not infer P/E cores from a commercial name. Treat WMI and SMBIOS as evidence with possible inconsistencies. ARM64 must avoid x86 instructions and is not claimed until built and run.

Validation: unknown CPU, unsupported leaves, hybrid sets, groups over 64, multisocket and missing WMI.

## Procedure

1. Establish architecture with `RuntimeInformation`, `GetNativeSystemInfo` and `IsWow64Process2` before selecting an instruction path.
2. Check CPUID support and maximum standard/extended leaves before every read; treat zero or unavailable leaves as `Unsupported`, not as zero-valued features.
3. Read topology from processor groups, `GetLogicalProcessorInformationEx` and CPU sets. Preserve raw efficiency classes; never rename them P-Core/E-Core without documented evidence.
4. Use SMBIOS Type 4 only as complementary evidence and record conflicts with CPUID/WMI.
5. Keep cache topology and identity separate from live clock, load, power and temperature telemetry.

## Evidence

Use Microsoft Learn documentation for processor groups, NUMA, cache relationships and CPU sets; use Intel/AMD architecture references for CPUID semantics. Acceptance requires malformed-record fixtures and explicit unsupported-leaf status. Physical multisocket, ARM64 runtime and heterogeneous-core validation remain unverified until executed.
