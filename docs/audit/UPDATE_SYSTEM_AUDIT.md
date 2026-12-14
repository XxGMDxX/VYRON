# Vyron update system audit

## Evidence

- The initial GitHub Releases endpoint returned stable tag `v1.0.6` with asset `VYRON-win-x64.zip` and a valid SHA-256 digest.
- The published ZIP was downloaded and its digest matched the GitHub API digest.
- That published ZIP contained the retired `CpuSpecsCatalog.json`. This was the concrete packaging defect: the updater was correctly copying an obsolete file that had been left in the release artifact.
- The released updater was exercised against an isolated temporary target and returned exit code 0, proving the copy path itself worked while also reproducing the stale-file propagation.

## Root causes and repairs

| ID | Severity | Finding | Repair |
| --- | --- | --- | --- |
| UPD-001 | High | Publish output directories were not fully cleaned, allowing stale files to enter a new ZIP. | `PUBLISH_EXE.bat` now removes complete publish/package outputs before publishing and rejects the retired catalog in the final package. |
| UPD-002 | High | The local publish script did not generate the exact `VYRON-win-x64.zip` asset expected by `UpdateService`. | The script now creates and verifies that ZIP from the clean package directory. |
| UPD-003 | High | Update availability could be reported without a valid HTTPS GitHub asset or SHA-256 digest. | Candidate availability now requires a stable, newer version, exact GitHub HTTPS asset URL and a canonical 64-hex SHA-256 digest. |
| UPD-004 | Medium | Download completion was not checked against the advertised content length. | Incomplete downloads now fail before extraction. Temporary package names are unique. |
| UPD-005 | High | The updater had no required-file or post-copy version verification. | The staging archive must contain both executables; after copy, both are checked and `VYRON.exe` is compared with the expected release version. |
| UPD-006 | High | Archive extraction had no explicit path traversal validation. | Every ZIP entry is validated to remain under the staging directory before extraction. |
| UPD-007 | Medium | Update failures after user confirmation were swallowed by the automatic-check catch block. | Failures are logged to `%TEMP%\VYRON-update.log` and shown to the user; network checks remain non-fatal until an update is selected. |
| UPD-008 | Low | Successful updates left temporary ZIP/staging directories behind. | The updater now removes its temporary package and staging directory after successful copy/version verification; cleanup is best-effort and never masks the update result. |
| UPD-009 | Medium | CI could publish an executable whose file version did not match the release tag. | The workflow now compares `VYRON.exe` file version with `GITHUB_REF_NAME` for tag builds before creating release assets. |

## Verification

- Public Release build: 0 errors, 0 warnings.
- Updater Release build: 0 errors, 0 warnings.
- Public test suite: 45/45 passed.
- Final v1.0.8 ZIP: `bin\Release\VYRON-win-x64.zip`, SHA-256 `592599bf4277778061082c7600b34a58c1477689d0e17aabd2ada0d6aacd4984`.
- New ZIP contains `VYRON.exe`, `VYRON.Updater.exe`, resources and sandbox recipes; it contains no `CpuSpecsCatalog.json`.
- The v1.0.7 ZIP was applied successfully to an isolated temporary target with `--expected-version 1.0.7`. The v1.0.8 ZIP was then applied to an isolated target on a volume with sufficient space using `--expected-version 1.0.8`: exit code 0, both executables present, catalog absent, and the temporary package removed after success.

## Not claimed

The test did not replace a live installation, invoke UAC, or restart the real Vyron process. Those steps require a user-controlled installed copy. The repaired v1.0.8 ZIP is the intended update release; live UAC/restart behavior remains a user-environment validation item.
