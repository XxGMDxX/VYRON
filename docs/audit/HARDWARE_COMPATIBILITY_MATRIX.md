# Hardware compatibility matrix

This matrix defines validation targets, not a CPU or device whitelist.

| Area | Validation target | Evidence currently available |
| --- | --- | --- |
| CPU identity | Unknown x86/x64 model | Generic WMI/CPUID path plus read-only SMBIOS Type 4 fallback; no physical fixture in this run |
| Hybrid CPU | Windows CPU sets / processor groups | CPUID + CPU-set path reports raw efficiency-class counts; synthetic parser fixture passes, physical fixture still needed |
| Large topology | More than 64 logical processors | New group-count path; needs multisocket fixture |
| NVIDIA | NVML/NVAPI telemetry and fan restore | Existing backend source; no hardware run |
| AMD | ADL/ADLX telemetry and ADL safe fan restore | Existing backend source; no hardware run |
| Fintek | F71869A/F71811 Sandbox and probe | Existing recipes/probe; no hardware run |
| ASUS Aura | B450-F SMBus recipe | Existing recipe/provider; no hardware run |
| Dell | OptiPlex 7090 ACPI/SMM discovery | Existing read-only discovery; no hardware run |
| ARM64 | Windows ARM64 | Architecture reporting path and machine-value fixtures exist; root/public self-contained publish probe passes with `win-arm64` using the conditional `AnyCPU` target; runtime/native support is not claimed |
