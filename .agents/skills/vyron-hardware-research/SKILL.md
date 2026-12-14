---
name: vyron-hardware-research
description: Evidence-based research workflow for adding support for new hardware.
---

# Vyron hardware research

Prefer official Windows, vendor SDK and DMTF/SMBIOS documentation. Record what is observed, derived and unknown. Reuse an existing provider before adding a dependency. A fixture or physical capture must identify the hardware, access path, privilege requirement, license and safety boundary.

## Research record

For every proposed backend, record the question, authoritative source URL/version, observed fields, architecture scope, privilege requirement, failure modes, license, existing Vyron equivalent and independent implementation plan. Distinguish documented facts, measurements, inferences and unknowns.

## Stop conditions

Do not add a commercial model table, vendor decompilation, firmware change or exploratory write. If documentation is insufficient, use a read-only fixture or authorized REA/Ghidra inspection and document the limitation instead of guessing. Compilation or simulation alone never verifies compatibility.
