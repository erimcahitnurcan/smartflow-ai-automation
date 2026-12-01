# SmartFlow – Security checklist

Version 1.0 · Reviewed 2026-12-01 against the [OWASP API Security Top 10 (2023)](https://owasp.org/API-Security/editions/2023/en/0x11-t10/)

**Status:** ✅ met · ⚠️ partly met · ⏸️ accepted risk · ➖ not applicable.
Evidence points to requirements (`SR-nn`, [security requirements](SECURITY-REQUIREMENTS.md)),
findings (`SF-nn`, [threat model](THREAT-MODEL.md)) or files.

## OWASP API Security Top 10 (2023)

| # | Risk | Status | Evidence and notes |
|---|---|---|---|
| API1 | Broken Object Level Authorization | ➖ | There are no per-user objects: SmartFlow has no user accounts, and every holder of the read key may read every record by design. IDs are random GUIDs, not sequential numbers. Per-user access would be needed with real users (SF-11). |
| API2 | Broken Authentication | ✅ | Separate random keys of 256 bits (SR-07), constant-time comparison independent of length (SR-05), fail closed without configured keys (SR-04), rate limit also for requests without a valid key (SR-14). |
| API3 | Broken Object Property Level Authorization | ✅ | The write DTO contains only the classification fields; `id` and `createdAtUtc` are set by the server and unknown JSON properties are ignored (SR-11). Responses return `senderEmail` only to read-key holders (SR-02). |
| API4 | Unrestricted Resource Consumption | ⚠️ | API: body ≤ 64 KB (SR-12), rate limit per key role (SR-14), `pageSize` ≤ 100 (SR-15). Webhook: key required (SR-06), body ≤ 1 MB (SR-13), Ollama queue ≤ 4 (SR-16). Not covered: a holder of the webhook key can still keep the CPU busy (SF-05 residual). |
| API5 | Broken Function Level Authorization | ✅ | Writing and reading need different keys; neither key can do the other's function (SR-01 to SR-03). `/health` is the only unauthenticated endpoint and returns no data. |
| API6 | Unrestricted Access to Sensitive Business Flows | ⚠️ | The expensive flow (LLM classification) is behind the webhook key and a bounded queue (SR-06, SR-16). There is no per-client quota in front of n8n (SF-05 residual). |
| API7 | Server Side Request Forgery | ✅ | The API makes no outgoing requests. The n8n workflow calls two fixed internal URLs (`http://ollama:11434`, `http://api:8080`); no URL is taken from the request. |
| API8 | Security Misconfiguration | ⚠️ | Met: ports on `127.0.0.1` (SR-21), Ollama not published (SR-22), non-root container (SR-23), n8n telemetry off, generic error messages (SR-18). Accepted: no TLS (SF-10). Note: `AllowedHosts` is `*`, which is harmless here because the API builds no absolute URLs from the `Host` header. |
| API9 | Improper Inventory Management | ✅ | All endpoints are documented in the README and [n8n/README.md](../../n8n/README.md); there is a single API version; the Ollama API is hidden unless explicitly opened for the evaluation (SR-22). |
| API10 | Unsafe Consumption of APIs | ⚠️ | The LLM is treated as an untrusted API: schema-bound output, validated again by the API (SR-09); the Ollama call has a timeout. Requests that look like a prompt injection, or whose output contains a link or markup, are flagged with `needsReview` (SR-28). Accepted: a rephrased injection can still change category and priority unnoticed (SF-08). |

## Additional checks

| Check | Status | Evidence |
|---|---|---|
| No secrets in the repository or its history | ✅ | SR-19; the values from `.env` were searched in every committed diff of this review |
| No personal email address in commits and tags | ✅ | SR-20; old commits with a personal address were removed from the history before v1.0.0 |
| Personal data minimised and retention defined | ⚠️ | n8n keeps no successful executions (SR-17); the API database has no retention period or delete endpoint (SF-12) |
| Dependencies without known vulnerabilities | ✅ | `dotnet list package --vulnerable --include-transitive`: none found (2026-12-01); Dependabot alerts: 0 open; Dependabot weekly (SR-24) |
| Container image without fixable HIGH/CRITICAL vulnerabilities | ✅ | Trivy 0.76.2 on the API image (Ubuntu 24.04, .NET 10.0.15): 0 fixable HIGH/CRITICAL; all severities: 6 LOW, 34 MEDIUM (2026-12-01). n8n: the official 3.4.1 image has 16 fixable HIGH/CRITICAL (2.49.6, 2.49.9 and 3.5.0 too); the hardened image (`n8n/Dockerfile`) has 2, both inside n8n's own dependencies and accepted until 2027-03-01 (SF-07). Enforced in CI (SR-25) |
| Static code analysis | ✅ | CodeQL default setup (C#, GitHub Actions): 0 alerts (2026-12-01) (SR-27) |
| Leaked secrets | ✅ | GitHub secret scanning of the full history: 0 alerts; push protection on (SR-27) |
| `main` protected | ✅ | Ruleset: pull request and passing CI required, no deletion or force push (SR-26) |
| Security behaviour covered by automated tests | ✅ | 89 of the 103 .NET test cases (including the input validation cases) and 13 of the 19 smoke checks are referenced by the security requirements |
| Threats modelled and decisions documented | ✅ | [Threat model](THREAT-MODEL.md): STRIDE, findings SF-01 to SF-12 with decisions |

## How to repeat this review

1. `dotnet test` and `.\scripts\smoke-test.ps1` – both must pass.
2. `dotnet list SmartFlow.slnx package --vulnerable --include-transitive`
3. Walk through the table above and the "Verified by: Review" rows of the security requirements.
4. Add new findings to the threat model before fixing them.
