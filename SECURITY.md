# Security policy

## Supported versions

SmartFlow is a portfolio project that runs locally with Docker Compose. Security fixes are made on `main`
and released as a new version; older releases are not patched.

| Version | Supported |
|---|---|
| Latest release and `main` | ✅ |
| Older releases | ❌ |

## Reporting a vulnerability

Please **do not open a public issue** for a security problem.

Report it privately through GitHub instead:
[**Report a vulnerability**](https://github.com/erimcahitnurcan/smartflow-ai-automation/security/advisories/new)
(Security tab → Advisories → Report a vulnerability).

Helpful details:

- the affected component (API, n8n workflow, Docker Compose setup, CI) and version or commit,
- steps to reproduce, and what an attacker could achieve,
- whether the issue needs a non-default setup (for example ports exposed beyond `127.0.0.1`).

Reports are handled on a best-effort basis. You will get an answer in the advisory, and fixed issues are
credited in the release notes unless you prefer otherwise.

## Scope

In scope: the code and configuration in this repository.

Known limitations of the intended local deployment – for example prompt injection, no TLS and no user
accounts – are documented in the [threat model](docs/security/THREAT-MODEL.md) and the README. Reports that
show a practical impact beyond what is documented there are still welcome.

Out of scope: vulnerabilities in n8n, Ollama, .NET or other third-party software itself. Please report those
to their maintainers.

## Security documentation

- [Threat model](docs/security/THREAT-MODEL.md) – STRIDE analysis, findings and decisions
- [Security requirements](docs/security/SECURITY-REQUIREMENTS.md) – testable requirements and how each is verified
- [Security architecture](docs/security/SECURITY-ARCHITECTURE.md) – layers, secrets, network exposure, personal data
- [Security checklist](docs/security/SECURITY-CHECKLIST.md) – review against the OWASP API Security Top 10 (2023)
