# Performance report — initial pass

No percentage improvement is claimed because no before/after runtime trace has been collected.

## Current host sample

The public Release test run on this Windows host opened the read-only LibreHardwareMonitor session and performed ten additional refreshes after the initial open refresh. It recorded 11 total refreshes, 3 logical devices, a median refresh duration of 106.394 ms and a final refresh duration of 96.951 ms. This is a single-run observation on the current machine, not a baseline comparison or a representative performance guarantee.

The current design already loads CPU identity asynchronously through `CpuIdentityController` and keeps live telemetry in the existing LibreHardwareMonitor session. The controller now shares a single in-flight/completed task across callers, so a repeated UI initialization cannot start another WMI/CPUID discovery. The topology snapshot is performed with the identity read, not on every sensor refresh.

The telemetry backend now records `LastRefreshDurationMs` and `RefreshCount` for diagnostic exports in both root and public trees. This is instrumentation, not a claimed improvement: idle CPU time, allocations, UI refresh duration and native-call counts over the same polling interval still require a controlled before/after run.

`Open`, `Refresh`, snapshot reads and `Dispose` now share a synchronization gate; callers receive array snapshots instead of the mutable backing list, preventing concurrent refresh/close races without changing the synchronous API.

Within the WinForms live-refresh cycle, the telemetry snapshot is now passed to the Fan Center instead of calling `Refresh()` a second time. This removes a known duplicate polling call; no percentage improvement is claimed without controlled runtime measurements.

Fan-curve evaluation now takes one telemetry snapshot per curve run and reuses it for all endpoints, avoiding one sensor refresh per controlled fan.

## Controlled before/after sample

A temporary reflection-based read-only harness measured the previous remote commit (`09a0841`) and the merged implementation (`586961c`). Each version ran in a separate process on this Windows host, opened the same LibreHardwareMonitor backend, performed 12 refreshes, and observed 3 devices. Five runs per version produced these medians (milliseconds):

| Implementation | Run medians | Mean of run medians |
| --- | --- | ---: |
| Previous commit | 94.506, 94.544, 93.667, 95.100, 100.078 | 95.579 |
| Merged implementation | 94.056, 94.914, 94.240, 100.035, 94.551 | 95.559 |

The observed difference is approximately -0.02%, which is within normal run-to-run noise. No performance improvement is claimed. The measurement confirms comparable behavior on this host; allocation, CPU-idle and native-call profiling remain outside this sample.
