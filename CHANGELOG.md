# Changelog

## VYRON 1.0.15

- Reduced GPU/CPU tab flicker during live refresh.
- Preserved user-adjusted Propiedad/Valor column separation.
- Enabled double buffering for detail lists.

## VYRON 1.0.14

- Added recovery for legacy updater arguments that merge `--restart` into an installation path containing spaces.

## VYRON 1.0.13

- Fixed elevated updater argument quoting for installation paths containing spaces.

## VYRON 1.0.12

- Fixed startup crash in the About section for single-file published builds where `Assembly.Location` is empty.

## VYRON 1.0.11


## Próxima versión

- El actualizador muestra las notas de la release antes de descargarla.
- Se añadió la pestaña Acerca de con versión instalada, runtime, sistema operativo, arquitecturas y ruta de instalación.
- Se corrigió la metadata del instalador para usar la versión real del producto.
- Se mantiene el criterio de no inventar temperaturas Intel cuando el driver o el backend no exponen un sensor verificable.

## VYRON 1.0.6

- Added visible download progress and staged update logging.
- Accepted Dell ACPI management interface variants such as `PNP0C14\\0` and `PNP0C14\\OPT1`.
- Removed the commercial CPU specification catalog; CPU identity now reports only values obtained from WMI, Windows fallbacks, CPUID or live providers.

## VYRON 1.0.5

- Published the Dell SMM/ACPI fan backend in the installer and ZIP package.

## VYRON 1.0.4

- Fixed first-hop updates from older installations by launching the updater extracted from the downloaded package.
- Added broad read-only Dell SMM/ACPI bridge discovery for `BDat`, `BFn`, `DoBFn` and `PNP0C14`, in addition to DCIM and OMCI.

## VYRON 1.0.3

- Fixed updater replacement flow, retry diagnostics and updater log reporting.
- Preserved live PCIe values during transient Windows property failures and improved native refresh handling.
- Added read-only OEM/EC/USB/SMBus/I2C and driver inventory to exported board reports.
- Added a reduced WMI CPU fallback for older Intel systems.

## VYRON 1.0.2

- Added Inno Setup installer with elevated installation and uninstallation.
- Fixed the VYRON icon in desktop and Start Menu shortcuts with a valid ICO resource.
- Added automatic GitHub Release checks and user notification for new versions.
- Added the external SHA-256-verified updater and reduced self-contained package layout.
- Added `VYRON.Updater.exe`, logo, icon and sandbox recipes to the end-user package. (The CPU catalog mentioned by this historical entry is no longer shipped.)

## VYRON 1.0.0

- Reworked the main tab into independent responsive GPU and CPU columns using nested WinForms layout containers.
- CPU primary identification now uses the same label/value hierarchy as GPU identification; advanced fields remain in CPU details.
- CPU WMI reads now have local registry/environment fallbacks and are loaded once asynchronously into a cache.
- CPU sensor rows update values in place and preserve table structure while LibreHardwareMonitor refreshes.
- Renamed the main `Graphics Card` tab to `GPU / CPU`.
- Added CPU identification, CPU Sensors and CPU details/telemetry views.
- Added static CPU fields from `Win32_Processor` and dynamic CPU values from the existing LibreHardwareMonitor session.
- Historical legacy note: this release added guarded CPUID leaf parsing, Windows CPU-set probing and an offline CPU specification catalog. The catalog has since been removed; current Vyron relies on runtime discovery only.
- Added source/error provenance to CPU diagnostics and hardware JSON export.
- Improved legacy NVIDIA fan fallback so valid LibreHardwareMonitor RPM readings are used when NVAPI reports zero/unavailable tachometer data.
- Unsupported CPU fields remain `N/A`; no base frequency, turbo, TDP or hybrid-core values are fabricated.
- Public product identity changed to VYRON.
- Removed LabLink and private remote telemetry from the public edition.
- Removed OpenCL stress files from the public source/build.
- Added Intel GPU telemetry capability discovery through LibreHardwareMonitor.
- Added GPU-Z-style stable GPU details view without periodic layout resets.
- Added NVIDIA, AMD and Intel GPU details where the installed driver exposes them.
- Public edition no longer downloads or installs PawnIO automatically.
- Added GitHub Actions build workflow and self-contained Windows publishing scripts.
# 1.0.10

- Added optional Intel IGCL telemetry and capability-gated fan endpoints with automatic-mode restore.
- Added universal Windows GPU identity discovery for Intel, AMD and NVIDIA adapters.
- Preserved read-only behavior when the Intel driver does not expose a verified adapter or fan-control path.

