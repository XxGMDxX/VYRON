# VYRON

VYRON 1.0.9 is a Windows hardware telemetry and control utility for GPU, CPU, fans, PCIe and Super I/O diagnostics.

## Public build

This repository is the public edition. It does not include LabLink, remote telemetry, private endpoints, IP addresses or shared secrets. The public UI focuses on:

- hardware summary and live sensors;
- combined `GPU / CPU` identification and live monitoring on the main tab;
- GPU details for NVIDIA, AMD and Intel when the installed driver exposes them;
- CPU identification from `Win32_Processor` and CPU telemetry from LibreHardwareMonitor;
- fan controls and fan-curve sensor selection;
- optional GitHub Release updates with SHA-256 verification;
- PCIe information;
- Super I/O read-only diagnostics.

Some readings are driver- or hardware-dependent. Run VYRON as administrator when Windows or the selected backend requires it.

CPU identification is read once asynchronously from Windows `Win32_Processor`, with local registry/environment fallbacks for basic identity. Live CPU values are read from the existing LibreHardwareMonitor session; unsupported values are shown as `N/A`. Base frequency, turbo frequency and TDP are not inferred when the installed firmware or backend does not expose a reliable value. Hybrid reporting shows observed Windows CPU-set efficiency classes and does not assume that a class is a commercial P-core/E-core label.

The CPU identity pipeline checks guarded CPUID leaves for family/model/stepping, brand, cache topology, nominal frequency, virtualization and hybrid CPU-set information. Values not exposed reliably by Windows, CPUID or the active hardware provider remain `N/A`; Vyron does not use a commercial CPU model catalog or fabricate TDP, turbo, cache or core-count values.

Diagnostics provides NVAPI/NVML/AMD backend status and `HW JSON` export. The export includes CPU identity provenance, WMI/CPUID errors, sensor names/identifiers and the values used by the GPU/CPU views.

The Diagnostics tab also includes `OEM/EC dump`. It runs only when pressed, asks for a destination and saves a read-only inventory of ACPI/EC, SMBus, USB, I2C, Dell/OMCI and related Windows PnP/drivers.

Dell systems additionally receive read-only discovery for the common Dell SMM/ACPI bridge (`root\\WMI` classes `BDat` and `BFn`, including `DoBFn` and `PNP0C14` instances) alongside Dell Command | Monitor and legacy OMCI. Unsupported interfaces are reported with their reason; VYRON does not invoke unknown SMM commands during detection.

## Requirements

- Windows x64
- .NET SDK 10 for development, or the self-contained publish for end users
- A compatible GPU/driver and, for some motherboard controls, PawnIO

## Build

```powershell
dotnet restore GPUControlLab.csproj
dotnet build GPUControlLab.csproj -c Release
```

The executable is `bin/Release/net10.0-windows/VYRON.exe`. `BUILD.bat` performs the same clean Release build.

## Publish

Run `PUBLISH_EXE.bat` to create a clean self-contained `win-x64` package and the matching `VYRON-win-x64.zip` update asset. The script removes stale publish outputs and rejects the retired CPU catalog; review the resulting folder and ZIP before distributing them.

For end users, the recommended artifact is `VYRON-1.0.9-Setup.exe`, generated from `Installer/VYRON.iss` with Inno Setup. The installed folder is intentionally small: the self-contained `VYRON.exe`, `VYRON.Updater.exe`, the icon, logo and sandbox recipes.

The updater checks only the public `XxGMDxX/VYRON` GitHub Releases endpoint. It downloads a release asset only after the user requests the update, verifies its SHA-256 digest, closes VYRON and uses `VYRON.Updater.exe` to replace the installation.

## GitHub checklist

1. Create a GitHub repository and choose its visibility.
2. Copy the contents of `GitHub_Public` into the repository root.
3. Confirm that `.gitignore` excludes `bin/`, `obj/`, local settings, dumps and logs.
4. Review `SECURITY_AUDIT.md` and search the source for private URLs, IPs, tokens and local paths.
5. Commit the source, `README.md`, `LICENSE` and the current version (`1.0.9`). This repository uses the MIT license; review third-party dependency notices separately.
6. Build and test the Release artifact before creating a GitHub release/tag such as `v1.0.9`.

### Optional GitHub CLI flow

After installing GitHub CLI, authenticate locally with `gh auth login`. Then, from the repository root:

```powershell
gh auth status
git init
git add .
git commit -m "VYRON 1.0.3"
gh repo create VYRON --public --source . --remote origin --push
git tag v1.0.3
git push origin v1.0.3
gh release create v1.0.3 --generate-notes
```

Replace `VYRON` and `--public` if you choose another repository name or visibility.

No GitHub account, repository URL or release is created by the local build scripts; those require the maintainer's explicit repository choice and credentials.

## License and safety

VYRON is distributed under the MIT license. Hardware writes can be vendor- and board-specific. Keep the application in read-only/automatic mode until the reported backend and target are verified. NVIDIA, AMD and LibreHardwareMonitor components retain their respective third-party licenses.
