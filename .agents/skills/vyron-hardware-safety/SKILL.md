---
name: vyron-hardware-safety
description: Safety rules for Vyron hardware reads, writes, restore and failure handling.
---

# Vyron hardware safety

Discovery is read-only. Never write unknown EC, Super I/O, SMBus or MSR registers. Preserve thermal guards, restore automatic fan control on close/failure, validate read-back, and keep sandbox allowlists explicit. Do not call a simulated or reverse-engineered path hardware-compatible without physical evidence.

## Failure protocol

On any native or hardware exception, stop the operation, mark the property/backend status, retain the error type and continue only with independent read-only providers. On shutdown or cancellation, attempt restore-to-auto for every touched endpoint, continue after one failure and report it. Never disable thermal protection to improve a test.

Before enabling a write path, require an explicit validated backend, bounded target/range, privilege result, safe acknowledgement and tested restoration. Discovery remains usable when those conditions are absent.
