---
name: vyron-regression-testing
description: Regression and fixture workflow for Vyron hardware compatibility.
---

# Vyron regression testing

Separate unit, fixture, integration and physical-hardware tests. Fixtures may describe unknown CPUs and provider failures, but runtime identification must not depend on them. Cover unsupported CPUID leaves, WMI failure, hybrid/group topology, stale sensors, native DLL failure, suspend/resume and fan restoration. Report untested physical hardware explicitly.

## Test layers

- Unit: parsers, unit conversion, capability arbitration and safety invariants.
- Fixture: CPUID/SMBIOS/CPU-set/topology records, unknown CPUs, malformed buffers, provider failures, unsupported metrics and stale snapshots (`TemporarilyUnavailable` only for values that were previously measured).
- Integration: provider merge, WinForms snapshot flow, suspend/resume recovery and native DLL absence.
- Physical: named hardware, driver/OS version, privilege, date, read-only/write scope and observed restore result.

Run both root and `GitHub_Public` builds/tests, scan outputs for retired catalog files, and run `graphify update .` after source changes. Simulated compatibility is never physical verification.
