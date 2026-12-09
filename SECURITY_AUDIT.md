# Public source audit

- The public build does not compile the private LabLink/remote telemetry module.
- Private LabLink configuration, endpoint IPs and shared secrets are not included.
- The public C# source contains no `HttpClient`, `WebClient`, `WebRequest` or hard-coded private endpoint.
- PawnIO is detected locally only; the public edition does not download or install it automatically.
- GPU vendor libraries are loaded from the local driver installation and are not downloaded by VYRON.
- `bin/`, `obj/`, logs, dumps, local settings and graph data are excluded by `.gitignore`.
- Do not publish the parent work tree; publish only this `GitHub_Public` folder.
- Before the first push, run a repository-wide search for private URLs, IPs, tokens and certificates.
