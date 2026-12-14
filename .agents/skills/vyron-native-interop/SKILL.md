---
name: vyron-native-interop
description: Safe native Windows and vendor-library interop workflow for Vyron.
---

# Vyron native interop

Keep dynamic DLL loading, ABI structs, calling conventions, error codes and resource release explicit. Inspect read paths before write paths. A capability query never authorizes a write; fan writes require validated restore-to-auto behavior. Use REA/Ghidra only for shipped binaries or native behavior not established by source, and do not copy proprietary decompiled code.

## Checklist

Confirm ABI width, packing, signedness, calling convention, buffer length, ownership and release path. Check every native return code and convert failures to structured `ReadError` or `PermissionDenied` state. Bound variable-length allocations and restore affinity or processor-group state in `finally` blocks. A DLL loading successfully does not prove sensor or write support.
