# Public source audit

- The public build does not compile the private LabLink/remote telemetry module.
- Private LabLink configuration, endpoint IPs and shared secrets are not included.
- The updater uses `HttpClient` only for the fixed public GitHub Releases endpoint `XxGMDxX/VYRON`; it does not contact LabLink, local IPs or private endpoints.
- Update packages require the GitHub asset SHA-256 digest before the external updater is launched.
- PawnIO is detected locally only; the public edition does not download or install it automatically.
- GPU vendor libraries are loaded from the local driver installation and are not downloaded by VYRON.
- `bin/`, `obj/`, logs, dumps, local settings and graph data are excluded by `.gitignore`.
- Do not publish the parent work tree; publish only this `GitHub_Public` folder.
- Before the first push, run a repository-wide search for private URLs, IPs, tokens and certificates.
