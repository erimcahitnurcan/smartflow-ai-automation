# SmartFlow – Threat model

Version 1.0 · Scope: release v1.0.0 (commit `173dae9`) · Method: data flow diagram + STRIDE

This document lists what an attacker could do to SmartFlow, how likely and harmful that is in the intended
deployment, and what is done about it. Each finding has an ID (`SF-nn`) that the other security documents
and the commit history refer to.

## 1. Scope and assumptions

**In scope:** the Docker Compose stack in this repository – n8n workflow, Ollama, SmartFlow API, SQLite –
and the CI pipeline.

**Intended deployment:** a single developer machine. All ports are bound to `127.0.0.1`.
SmartFlow is a portfolio project, not a hosted service.

**Assumptions**

- A1: The host machine and its Docker installation are trusted. Someone with access to the host or to Docker
  can read every volume and is out of scope.
- A2: Secrets in `.env` are only readable by the developer.
- A3: The n8n owner account has a strong password; the n8n UI is reachable from this machine only.
- A4: Request texts can contain personal data (names, email addresses, account details).

## 2. Assets

| Asset | Why it matters |
|---|---|
| Stored support requests (text, `senderEmail`) | Personal data (GDPR) |
| `SMARTFLOW_API_KEY` (write key) | Allows writing records to the API |
| `SMARTFLOW_READ_API_KEY` (read key) | Allows reading all stored personal data |
| `SMARTFLOW_WEBHOOK_KEY` (webhook key) | Allows submitting requests, which starts LLM calls and creates records |
| `N8N_ENCRYPTION_KEY` and the n8n owner account | Control over workflows and stored credentials |
| Classification integrity (category, priority) | Wrong priorities delay urgent customer issues |
| CPU and memory of the host | One LLM call keeps the CPU busy for 10–35 seconds |

## 3. Actors

| Actor | Capabilities in the intended deployment |
|---|---|
| **Customer** (untrusted) | Controls the full request text and `senderEmail` |
| **Local process or user on the same machine** | Can reach every port bound to `127.0.0.1` |
| **Website opened in the developer's browser** | Can send some cross-origin requests to `localhost`; since SF-05 the webhook needs a custom header, which such a website cannot send without a CORS preflight |
| **Network attacker** | No access while ports stay on `127.0.0.1`; relevant as soon as the stack is exposed |
| **Supply chain** | Base images, NuGet packages, GitHub Actions, the LLM model file |

## 4. Data flow and trust boundaries

```mermaid
flowchart LR
    customer(["Customer<br/>(untrusted)"])
    reader(["Reader of stored requests"])

    subgraph host["Developer machine, ports on 127.0.0.1"]
        subgraph compose["Docker network"]
            n8n["n8n workflow"]
            ollama["Ollama<br/>llama3.2:3b"]
            api["SmartFlow.Api"]
            db[("SQLite")]
            n8ndb[("n8n data:<br/>executions, credentials")]
        end
    end

    customer -- "TB1: POST /webhook/support-request" --> n8n
    n8n -- "TB2: untrusted text in, untrusted JSON out" --> ollama
    n8n -- "TB3: POST /api/requests + X-Api-Key" --> api
    api --> db
    n8n --> n8ndb
    reader -- "TB4: GET /api/requests" --> api
```

| Trust boundary | What crosses it | Main control |
|---|---|---|
| **TB1** customer → n8n | Request text and email from an untrusted source | Webhook key (`403`, SF-05), 1 MB body limit, input validation in the Build LLM request node (`400`) |
| **TB2** n8n ↔ LLM | Untrusted text goes in; the answer is untrusted as well | JSON schema output, re-validation in the API |
| **TB3** n8n → API | Classified record | `X-Api-Key`, DataAnnotations validation |
| **TB4** reader → API | Stored personal data goes out | Separate read key in `X-Api-Key` (SF-01) |

## 5. STRIDE analysis

STRIDE groups threats into six types: **S**poofing (pretending to be someone else), **T**ampering (changing data),
**R**epudiation (denying an action), **I**nformation disclosure, **D**enial of service and
**E**levation of privilege.

| Element | S | T | R | I | D | E |
|---|---|---|---|---|---|---|
| Webhook (TB1) | Mitigated (webhook key, SF-05) | SF-08 | SF-11 | – | SF-05 (residual) | – |
| LLM (TB2) | – | SF-08 | – | – | SF-04 | SF-08 (limited) |
| API write (TB3) | Mitigated (API key) | Mitigated (validation) | SF-11 | SF-02 | SF-03, SF-04 | – |
| API read (TB4) | Mitigated (read key, SF-01) | – | SF-11 | Mitigated (read key, SF-01) | SF-04 | – |
| Data stores | – | A1 | – | SF-06, SF-12 | – | – |
| Ollama port | Mitigated (not published, SF-09) | – | – | – | Mitigated (SF-09) | – |
| Transport | – | SF-10 | – | SF-10 | – | – |
| Build and CI | – | SF-07 | – | – | – | SF-07 |

## 6. Findings

**Rating:** likelihood and impact in the intended local deployment, each Low / Medium / High.
"If exposed" shows how the rating changes when the ports are opened to a network.

| ID | Finding | STRIDE | Rating (local) | If exposed | Decision |
|---|---|---|---|---|---|
| SF-01 | `GET /api/requests` and `GET /api/requests/{id}` need no authentication and return `originalText` and `senderEmail`. | S, I | Medium | High | **Fixed:** reads need a separate read key; the write key cannot read and the read key cannot write |
| SF-02 | The API key check uses `CryptographicOperations.FixedTimeEquals` on the raw bytes. It returns early when the lengths differ, so timing can reveal the key length. | I | Low | Low | **Fixed:** both keys are hashed with SHA-256 before the comparison, so the compared inputs are always 32 bytes |
| SF-03 | No explicit request body size limit. Kestrel accepts up to about 30 MB; the 5000-character limit is checked only after the body was read and deserialized. | D | Low | Medium | **Fixed (API):** `POST /api/requests` accepts at most 64 KB and answers `413` before deserializing. **Fixed (webhook, with SF-05):** n8n rejects bodies over 1 MB before the workflow runs (reported by n8n as `500`) |
| SF-04 | No rate limiting. Each webhook call keeps the CPU busy for 10–35 seconds; many parallel calls make the stack unusable. | D | Low | High | **Fixed (API):** fixed window of 60 requests per minute per key role (write key, read key, no valid key), so anonymous traffic cannot block n8n or readers; `429` when exceeded. The LLM load behind the webhook is handled with SF-05 |
| SF-05 | The n8n webhook has no authentication. Anyone who can reach port 5678 can trigger LLM calls and create records. Whether a website open in the developer's browser can do the same (for example with a form-encoded "simple" cross-origin request) is to be verified during the fix. | S, D | Medium | High | **Fixed:** the webhook requires `X-Webhook-Key` (n8n Header Auth credential) and answers `403` before the workflow runs; a custom header also forces a CORS preflight, so a website cannot send it as a "simple" request. n8n accepts at most 1 MB (`N8N_PAYLOAD_SIZE_MAX`) and Ollama queues at most 4 requests (`OLLAMA_MAX_QUEUE`). **Residual:** a client with the webhook key can still keep the CPU busy; there is no rate limit in front of n8n |
| SF-06 | n8n stores the data of every execution (request text, email, LLM answer) in its own database; by default for 14 days. | I | Low | Medium | **Fixed:** successful executions are not kept (`EXECUTIONS_DATA_SAVE_ON_SUCCESS=none`; n8n soft-deletes them at once and removes the data within about 1 hour 15 minutes), failed executions are kept 7 days for debugging. The smoke test checks that no successful execution is kept |
| SF-07 | Supply chain: `aspnet:10.0` and `sdk:10.0` are floating tags, GitHub Actions are pinned by tag rather than commit SHA, and there are no automated dependency updates. | T, E | Low | Low | **Partly fixed:** Dependabot checks NuGet, both Dockerfiles, the compose images and GitHub Actions weekly and opens pull requests that run CI; CI scans the API and n8n images with Trivy and starts them before a merge; the Trivy action is pinned by commit SHA. n8n runs from a hardened image (`n8n/Dockerfile`, 2026-12-01): the official n8n image (2.49.6 up to 3.5.0) had 16 fixable HIGH/CRITICAL findings (8 Alpine packages, 6 in the bundled npm, 2 in n8n's own dependencies); the hardened 3.4.1 image installs the fixed Alpine packages and removes npm, which leaves 2: `cross-spawn` (CRITICAL, Windows only) and `markdown-it` (HIGH, denial of service; the workflow renders no Markdown). **Accepted:** these 2 until 2027-03-01 (`n8n/.trivyignore`); the hardened image is not reproducible because packages are upgraded at build time; images and actions are not pinned by digest or commit SHA, which would protect against a silently replaced tag but make every update manual |
| SF-08 | Prompt injection: text inside a request can change the classification. All three evaluated models followed an injected instruction (eval sample #13); llama3.2:3b also invented a matching summary ("Payment failed due to expired subscription"). The LLM has no tools, so the impact is limited to the classification fields, which a support agent reads. | T | Medium | Medium | **Mitigated (detection):** output is schema-bound and re-validated; the API flags requests with `needsReview` when the text looks like an instruction to the model (English, German, Turkish) or the answer contains a link or markup (SR-28). **Residual:** the check is a heuristic and a rephrased attack can pass it; the classification is never blocked or corrected automatically |
| SF-09 | Ollama is published on host port 11435 without authentication (needed only by the evaluation script). | S, D | Low | High | **Fixed:** no host port by default; `docker-compose.eval.yml` publishes it only while evaluating. The smoke test checks that the port is closed |
| SF-10 | No TLS. The API key and personal data travel in plain HTTP. | T, I | Low | High | Accept for local use; documented in README |
| SF-11 | No audit trail of who read or wrote which record; request logging is at `Warning` level. | R | Low | Medium | Accept for local use; document |
| SF-12 | Stored requests are kept indefinitely; there is no retention period and no way to delete one record (GDPR storage limitation and right to erasure). Found while writing the security architecture. | I | Low | Medium | Accept for local test data; a production version needs a retention period and a delete endpoint |

### Already in place (positive findings)

- The API rejects every write when no API key is configured (fails closed).
- The API key comparison runs in constant time (since SF-02 also independent of the key length).
- LLM output is never trusted: schema-bound generation, and the API validates every field again.
- The webhook validates input before the LLM is called, and `502` responses hide internal details.
- The API container runs as the non-root `app` user; `.env` is excluded from the Docker build context.
- All ports are bound to `127.0.0.1`; n8n telemetry is disabled.
- CI runs with `contents: read` permissions only.
- `dotnet list package --vulnerable --include-transitive` reported no known vulnerable packages (2026-12-01).

## 7. Out of scope

- Attacks that need control of the host or Docker (assumption A1).
- Security of the n8n, Ollama and .NET products themselves beyond keeping versions pinned and updated.
- Operational topics without a direct security impact, such as running migrations at startup (see README).
