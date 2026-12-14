# Hardware capabilities

The project already uses capability providers for GPU, motherboard, Super I/O, PCIe and fan backends. Discovery is read-only and fan writes are exposed only through validated endpoint drivers with restore paths. `FanCurve` is now advertised only when the provider has both a verified write operation and a verified automatic-restore operation; read-only fan detection does not imply curve control. Motherboard PWM read/write capabilities are likewise derived from actual sensor/control objects, not merely from enumerated channel counts.

The CPU work in this pass removes SKU recognition as a capability gate. CPU identity/topology properties now expose value, source, status, confidence, reason and timestamp through `CpuIdentityInfo.Evidence`; `CpuValueResolver` keeps a deterministic value and records conflicts instead of silently hiding them.

Generic system telemetry now advertises utilization, power and (where the backend exposes it) voltage read capabilities only when the current snapshot is fresh and the corresponding metric exists. Detailed metrics distinguish an absent sensor (`UnsupportedByHardware`) from a previously measured value made stale by a failed update (`TemporarilyUnavailable`); stale snapshots retain identity but do not claim current dynamic-read support.

The dedicated Intel GPU capability provider follows the same rule for temperature, clocks, utilization, power and fan RPM.

CPU identity is now also represented in the common inventory in both root and public applications through `CpuIdentityCapabilityProvider`. It consumes the snapshot loaded by the CPU controller and shares the stable `cpu:system:0` key with generic CPU telemetry, so inventory refreshes do not repeat WMI or CPUID discovery.

When multiple capability providers resolve the same logical device, differing vendor or name values are retained as notes in `HardwareDeviceInfo` instead of being silently discarded; the existing value remains the deterministic winner. CPU property conflicts follow the same evidence-first rule.

Shutdown now asks every touched fan endpoint to return to automatic mode and continues after an individual restore failure. Existing direct NVML/NVAPI/EC/Super-I/O restore paths remain as defensive fallbacks.

No new hardware write path was introduced by this audit. Existing NVML/NVAPI fan controls and NVML clock-offset UI/console commands, endpoint drivers, and motherboard control methods now check device availability, non-null control channels and the individual `CanWrite...` capability before invoking native writes; unsupported operations are reported without attempting a call. Sandbox EC/Fintek/Aura writes remain recipe-allowlisted, volatile where applicable, and verify readback; Aura RGB writes and session restores now verify every affected register. Shutdown restore paths remain intentionally best-effort and preserve the automatic-control recovery behavior.
