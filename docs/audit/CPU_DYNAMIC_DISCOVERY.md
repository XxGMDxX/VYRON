# CPU dynamic discovery

## Current pipeline

1. `Win32_Processor` supplies Windows identity, socket label, WMI-reported cores, logical processors and nominal frequency.
2. Registry and environment fallbacks preserve basic identity when WMI fails.
3. Guarded CPUID reads vendor, brand, family/model/stepping, supported leaves, cache descriptors, virtualization and exposed frequency leaves on x86/x64.
4. Windows processor-group APIs read total logical processors, logical processors per group, physical-core records, packages and NUMA-node records. `RelationNumaNodeEx` is preferred for cross-group NUMA affinity, with the older relationship as a fallback. Microsoft documents `GetLogicalProcessorInformationEx` as the API for processor-group, NUMA, cache and package relationships, including systems beyond the legacy 64-logical-processor view.
5. CPUID.07H hybrid indication and the raw CPUID.1AH core-type value are reported separately from Windows CPU-set efficiency classes. Vyron preserves the numeric CPUID.1AH value and does not relabel it as P-core/E-core without an explicit, validated mapping. Windows defines `EfficiencyClass` as an intrinsic efficiency value for heterogeneous processors; the implementation treats it as an observed class only.
6. LibreHardwareMonitor remains the live sensor provider; static identity is not re-read during normal sensor polling.
7. A read-only `GetSystemFirmwareTable('RSMB', ...)` path parses SMBIOS Type 4 processor strings as a complementary source for manufacturer, version and socket. SMBIOS values are never used as a commercial SKU catalog or as an authority over contradictory runtime data.
8. Windows architecture APIs report process, OS and native architecture separately, including a best-effort WOW64/emulation indicator. CPUID remains guarded by `X86Base.IsSupported`, and the product remains x64-only until ARM64 dependencies and runtime behavior are separately validated.

## Unknown hardware policy

Unknown commercial names are accepted. Unsupported or unavailable values remain `N/A`. No TDP, turbo, microarchitecture, cache or core count is fabricated from a model string.

The UI now exposes source status for WMI, CPUID and Windows topology as `Available`, `Unsupported`, `NotAvailable` or `ReadError`. `CpuIdentityInfo.Evidence` also records per-property value, source, status, confidence, reason and UTC capture time; merged sources are labelled as merged rather than attributed to a single provider. Process bitness is never used as a substitute for physical CPU architecture; when CPUID/WMI are unavailable, Windows native architecture is used explicitly or the value remains `N/A`.

## Architecture boundary

CPUID is skipped when `X86Base.IsSupported` is false. Windows `RelationCache` records are also parsed for a non-commercial cache topology summary (level, type, size, line size and record count). The release is currently published as x64. Both projects declare `win-arm64` runtime assets and compile/publish self-contained with `-r win-arm64` using a conditional `AnyCPU` target, but ARM64 runtime support is not claimed until native providers, telemetry and hardware execution are validated.

## Primary references

- Microsoft Learn: [GetLogicalProcessorInformationEx](https://learn.microsoft.com/en-us/windows/desktop/api/sysinfoapi/nf-sysinfoapi-getlogicalprocessorinformationex), including processor-group, NUMA, package and cache relationship types.
- Microsoft Learn: [GetSystemCpuSetInformation](https://learn.microsoft.com/en-us/windows/win32/procthread/getsystemcpusetinformation) and [SYSTEM_CPU_SET_INFORMATION](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-system_cpu_set_information), including variable-size records and `EfficiencyClass`.
- Microsoft Learn: [Processor Groups](https://learn.microsoft.com/en-us/windows/win32/procthread/processor-groups) and [CPU Sets](https://learn.microsoft.com/en-us/windows/win32/procthread/cpu-sets), used to document the limits of group-relative and heterogeneous scheduling data.
- Intel: [Architecture Instruction Set Extensions Programming Reference](https://cdrdv2-public.intel.com/932753/319433-063-architecture-instruction-set-extensions-programming-reference.pdf), CPUID leaf `1Ah`; the documented core-type value is an identification field and must not be treated as an ordering or universal P/E semantic.
- Microsoft Learn: [IsWow64Process2](https://learn.microsoft.com/en-us/windows/win32/api/wow64apiset/nf-wow64apiset-iswow64process2) and [GetNativeSystemInfo](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-getnativesysteminfo), used only for architecture reporting.
