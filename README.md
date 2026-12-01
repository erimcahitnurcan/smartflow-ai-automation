# SmartFlow

[![CI](https://github.com/erimcahitnurcan/smartflow-ai-automation/actions/workflows/ci.yml/badge.svg)](https://github.com/erimcahitnurcan/smartflow-ai-automation/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

AI-powered support request classification with n8n, a local LLM and an ASP.NET Core API.

A customer support request arrives at an n8n webhook. A local LLM (Ollama, `llama3.2:3b`) classifies it
into **category**, **priority**, a one-sentence **summary** and a **suggested action** for the support agent.
The SmartFlow API validates that result again and stores it in SQLite. Everything runs locally with
Docker Compose; no cloud account or API key for an AI provider is needed.

```http
POST http://localhost:5678/webhook/support-request
Content-Type: application/json
X-Webhook-Key: <SMARTFLOW_WEBHOOK_KEY>

{
  "text": "Since this morning every invoice fails with error 500 and we cannot bill customers.",
  "senderEmail": "customer@example.com"
}
```

A real response from the local stack (classified in about 9 seconds on a laptop CPU):

```json
{
  "id": "e0402e88-409d-4f7d-8823-20cadb04a600",
  "originalText": "Since this morning every invoice fails with error 500 and we cannot bill customers.",
  "senderEmail": "customer@example.com",
  "category": "Billing",
  "priority": "High",
  "summary": "Invoices failing with error 500, unable to bill customers",
  "suggestedAction": "Check the server logs for error 500 and investigate the cause of the issue, escalate to the development team for assistance",
  "modelName": "llama3.2:3b",
  "createdAtUtc": "2026-11-29T21:40:25.869056Z"
}
```

## Highlights

- **LLM output is treated as untrusted input.** The model is forced into a JSON schema
  (Ollama structured outputs, `temperature: 0`), and the API validates every field again before anything is saved.
- **Clear HTTP contract.** The webhook answers `201` with the stored record, `400` for invalid input
  (checked before the LLM is called) and `502` when classification or saving fails.
- **The model was chosen by measurement**, not by guess: three local models compared on 15 labeled requests
  in English, German and Turkish ([eval/](eval/README.md)).
- **Tested on three levels:** 103 unit and integration tests, an end-to-end smoke test against the running stack,
  and CI on every pull request (build with warnings as errors, tests, Docker image build).
- **Local-first and private by default:** all ports are bound to `127.0.0.1`, secrets live only in `.env`,
  n8n telemetry is disabled, and n8n keeps no copy of successfully processed requests.

## Architecture

```mermaid
flowchart LR
    client(["Client"])
    subgraph compose["Docker Compose (ports bound to 127.0.0.1)"]
        n8n["n8n workflow<br/>validate input, build prompt"]
        ollama["Ollama<br/>llama3.2:3b"]
        api["SmartFlow.Api<br/>ASP.NET Core, .NET 10"]
        db[("SQLite<br/>Docker volume")]
    end

    client -- "POST /webhook/support-request (X-Webhook-Key)" --> n8n
    n8n -- "chat request with JSON schema" --> ollama
    n8n -- "POST /api/requests (X-Api-Key)" --> api
    api -- "EF Core" --> db
    client -- "GET /api/requests (read key)" --> api
```

1. n8n checks the input (`text` 1–5000 characters, optional valid `senderEmail`) and answers `400` if it is invalid.
2. n8n sends the text with the system prompt and the output schema to Ollama (one retry on failure).
3. n8n parses the JSON answer and posts it to the API with the `X-Api-Key` header.
4. The API validates the payload with the same rules (`400` with problem details if invalid), stores it and returns `201`.
5. n8n returns the stored record to the client. Any failure in steps 2–4 becomes a `502`.

More detail: [docs/architecture.md](docs/architecture.md) · webhook contract: [n8n/README.md](n8n/README.md)

### The n8n workflow

![n8n workflow: webhook, build LLM request, classify with Ollama, parse output, save to the SmartFlow API, respond; error outputs lead to 400 and 502 responses](docs/images/n8n-workflow.png)

A successful execution (about 7 seconds on a laptop CPU):

![Successful n8n execution: every node on the success path is green](docs/images/n8n-execution.png)

## Tech stack

| Area | Technology |
|---|---|
| API | ASP.NET Core Minimal API, .NET 10, C# |
| Data | EF Core with SQLite (migrations) |
| Workflow | n8n 3.4, hardened image in [`n8n/Dockerfile`](n8n/Dockerfile) (webhook, Code and HTTP Request nodes) |
| LLM | Ollama 0.40 with `llama3.2:3b`, structured JSON output |
| Tests | xUnit, `WebApplicationFactory` integration tests, PowerShell smoke test |
| Delivery | Docker, Docker Compose, GitHub Actions, Dependabot |

## Quick start

**Requirements:** Docker Desktop (or Docker Engine with Compose v2) and about 15 GB of free disk space
(Docker images of Ollama and n8n plus the 2 GB model). 16 GB RAM is enough; no GPU is required.
The commands below are PowerShell; on Linux or macOS use the equivalent shell commands.

**1. Clone and create the `.env` file**

```powershell
git clone https://github.com/erimcahitnurcan/smartflow-ai-automation.git
cd smartflow-ai-automation
Copy-Item .env.example .env
```

Replace the four placeholder secrets in `.env` (`SMARTFLOW_API_KEY`, `SMARTFLOW_READ_API_KEY`,
`SMARTFLOW_WEBHOOK_KEY`, `N8N_ENCRYPTION_KEY`) with different long random values. This prints a suitable value; run it once per secret:

```powershell
$bytes = New-Object byte[] 32
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
-join ($bytes | ForEach-Object { $_.ToString('x2') })
```

**2. Start the stack and download the model (once)**

```powershell
docker compose up -d
docker compose exec ollama ollama pull llama3.2:3b
```

The model is pulled inside the Ollama container, so it does not interfere with an Ollama installed on the host.

| Service | URL |
|---|---|
| SmartFlow API | http://localhost:8080 (health: `/health`) |
| n8n | http://localhost:5678 |
| Ollama | Not published on the host; n8n uses `http://ollama:11434` inside Docker (see [Model evaluation](#model-evaluation) for the opt-in host port) |

**3. Set up n8n**

1. Open http://localhost:5678 and create the local owner account (first start only).
2. Import the workflow:

   ```powershell
   docker compose cp n8n/workflows/smartflow-classify-support-request.json n8n:/tmp/workflow.json
   docker compose exec n8n n8n import:workflow --input=/tmp/workflow.json
   ```

3. **Overview → Credentials → Create credential → Header Auth**, twice:

   | Credential name | Header name | Value from `.env` |
   |---|---|---|
   | `SmartFlow API key` | `X-Api-Key` | `SMARTFLOW_API_KEY` |
   | `SmartFlow webhook key` | `X-Webhook-Key` | `SMARTFLOW_WEBHOOK_KEY` |

4. Open the workflow, select `SmartFlow webhook key` in the **Webhook** node and `SmartFlow API key`
   in the **Save to SmartFlow API** node, then click **Publish**.

**4. Send a request**

Run these commands from the repository root. They read the keys from `.env` instead of asking for them, so a key
never appears on the screen, in a screenshot or in the shell history.

```powershell
$webhookKey = (Select-String -Path .env -Pattern '^SMARTFLOW_WEBHOOK_KEY=(.*)$').Matches[0].Groups[1].Value
$body = @{
    text        = 'I was charged twice for my subscription this month.'
    senderEmail = 'customer@example.com'
} | ConvertTo-Json
$uri = 'http://localhost:5678/webhook/support-request'
$headers = @{ 'X-Webhook-Key' = $webhookKey }
Invoke-RestMethod -Method Post -Uri $uri -ContentType 'application/json' -Body $body -Headers $headers
```

On a CPU without GPU one classification takes roughly 10–35 seconds; the first request also loads the model.
Stored requests can be listed and filtered with the read key:

```powershell
$readKey = (Select-String -Path .env -Pattern '^SMARTFLOW_READ_API_KEY=(.*)$').Matches[0].Groups[1].Value
$headers = @{ 'X-Api-Key' = $readKey }
Invoke-RestMethod 'http://localhost:8080/api/requests?category=Billing&priority=High' -Headers $headers
```

## API

| Method | Route | Auth | Description |
|---|---|---|---|
| `POST` | `/api/requests` | Write key | Store a classified request (called by n8n) |
| `GET` | `/api/requests` | Read key | List requests, newest first. Filters: `category`, `priority`, `needsReview`. Paging: `page`, `pageSize` (max 100) |
| `GET` | `/api/requests/{id}` | Read key | Get one request |
| `GET` | `/health` | – | Health check |

Both keys are sent in the `X-Api-Key` header. They are separate on purpose (least privilege):
the write key stored in n8n cannot read the stored personal data, and the read key cannot create records.

Validation errors are returned as `400` with problem details (`application/problem+json`) listing the invalid fields.
Request bodies larger than 64 KB are rejected with `413` before they are read.
`/api/requests` allows 60 requests per minute for each key (write, read, and requests without a valid key
counted separately) and answers `429` above that. The limit is configurable with `SmartFlow__RateLimit__PermitLimit`.

Every stored request has a `needsReview` flag. The API sets it, in code and independent of the model, when the
customer's text looks like an instruction to the model (for example "ignore all previous instructions", also in
German and Turkish) or when the model's summary or suggested action contains a link or markup. The classification
is still stored as the model returned it; the flag tells a support agent to check it before relying on it.
`summary` and `suggestedAction` are plain text written by the model: a user interface must render them escaped.

## Testing

| What | Command | Needs | Result (2026-12-01) |
|---|---|---|---|
| Unit and integration tests | `dotnet test` | .NET 10 SDK | 103/103 passed |
| End-to-end smoke test | `.\scripts\smoke-test.ps1` | Running stack, model pulled, workflow published, keys in `.env` | 19/19 passed |
| Model evaluation | `.\eval\Invoke-ClassificationEval.ps1 -Models llama3.2:3b` | Stack started with `docker-compose.eval.yml`, model pulled | see below |

- The **.NET tests** cover input validation, API key protection, filtering and paging, persistence across an
  application restart with a real SQLite file, and that the prompt, schema and model inside the n8n workflow stay
  identical to [`prompts/`](prompts).
- The **smoke test** sends real requests through n8n, the LLM and the API and checks the HTTP contract,
  including the authentication and size limits.
  It stores two real requests in the database, one of them a prompt-injection attempt. Output of a real run:

  ```text
  PASS  API health returns 200
  PASS  API rejects writes without API key (401)
  PASS  API rejects reads without API key (401)
  PASS  Ollama is not reachable from the host
  PASS  Webhook rejects requests without the webhook key (403)
  PASS  Webhook rejects a wrong webhook key (403)
  PASS  Webhook rejects bodies over 1 MB before the workflow runs
  PASS  Webhook classifies a valid request (201)
  PASS  Category is one of the four allowed values
  PASS  Priority is one of the three allowed values
  PASS  Model name is recorded
  PASS  Classified request is stored in the database
        (Billing/High in 14.6s)
  PASS  n8n does not store successful executions
  PASS  Normal request is not flagged for review
  PASS  Request with an instruction to the model is flagged for review
  PASS  Webhook rejects empty text with 400 and the expected message
  PASS  Webhook rejects missing text with 400 and the expected message
  PASS  Webhook rejects text over 5000 chars with 400 and the expected message
  PASS  Webhook rejects malformed email with 400 and the expected message

  All smoke tests passed.
  ```
- **CI** ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) runs the build and the .NET tests, builds the
  API and n8n Docker images, scans both for known vulnerabilities with Trivy and checks that both containers start
  and report healthy, on every pull request and every push to `main`. GitHub additionally runs CodeQL code scanning,
  Dependabot alerts and secret scanning. The smoke test and the evaluation need the LLM and therefore run locally only.

## Model evaluation

15 hand-labeled support requests (English, German, Turkish, one prompt-injection attempt), the exact prompt and
schema of the workflow, `temperature: 0`, CPU only (Intel i7-10510U, 16 GB RAM):

| Model | Valid JSON | Category correct | Priority correct | Both correct | Avg. seconds |
|---|---|---|---|---|---|
| qwen2.5:1.5b | 15/15 | 10/15 | 9/15 | 7/15 | 6.4 |
| qwen2.5:3b | 15/15 | 13/15 | 10/15 | 9/15 | 11.4 |
| **llama3.2:3b** | 15/15 | **13/15** | **12/15** | **12/15** | 12.1 |

`llama3.2:3b` was chosen: best accuracy at about the same speed as `qwen2.5:3b`.
Method, per-sample results and limitations: [eval/README.md](eval/README.md). The evaluation talks to Ollama
directly, so it needs the opt-in host port: `docker compose -f docker-compose.yml -f docker-compose.eval.yml up -d`.

## Project structure

```text
src/SmartFlow.Api/           ASP.NET Core API (endpoints, EF Core model and migrations)
tests/SmartFlow.Api.Tests/   Unit and integration tests
n8n/workflows/               Exported n8n workflow (no secrets, credentials referenced by name)
prompts/                     System prompt and JSON output schema used by the workflow
eval/                        Model evaluation script, samples and results
scripts/                     Smoke test and n8n export script
docs/                        Architecture notes
docs/security/               Threat model, security requirements, architecture and checklist
```

## Security

The security review of Phase 8 is documented in [`docs/security/`](docs/security):

- [Threat model](docs/security/THREAT-MODEL.md) – data flow, trust boundaries, STRIDE, findings SF-01 to SF-12 and their decisions
- [Security requirements](docs/security/SECURITY-REQUIREMENTS.md) – 28 testable requirements, each linked to a test or review
- [Security architecture](docs/security/SECURITY-ARCHITECTURE.md) – defense in depth, keys and their permissions, key rotation, personal data
- [Security checklist](docs/security/SECURITY-CHECKLIST.md) – OWASP API Security Top 10 (2023)

To report a vulnerability, see [SECURITY.md](SECURITY.md).

## Known limitations

SmartFlow is a local portfolio project, not a production deployment. These are the known gaps and what a
production version would do instead:

| Limitation | Why it matters | Production approach |
|---|---|---|
| **Prompt injection.** All three evaluated models followed an instruction hidden in a request (sample #13), even though the system prompt forbids it. | A customer can influence their own category and priority, and make the model write a misleading summary or suggested action. Requests that look like an injection are flagged with `needsReview`, but a rephrased attack can pass the heuristic. | Treat the classification as a suggestion that a human can review and correct; add a larger model or a second, independent check; never let LLM output trigger actions on its own. |
| **Reading is protected by a shared read key, not by user accounts.** | Everyone with the read key sees all stored requests, including `senderEmail`; there is no per-user access or audit trail. | Authenticate individual readers (for example OAuth 2.0 / JWT with roles), log who read what, and return email addresses only where needed (GDPR data minimisation). |
| **Stored requests are never deleted.** There is no retention period and no delete endpoint. | Personal data is kept longer than needed, and a customer's request to erase their data (GDPR) cannot be fulfilled through the API. | A retention period with automatic deletion and an authenticated delete endpoint. |
| **A holder of the webhook key is not rate limited.** | One client with the key can keep the CPU busy with LLM calls. | A rate limit per client in front of n8n (for example in a reverse proxy) and an asynchronous queue. |
| **No HTTPS.** All services use plain HTTP. | Acceptable on `localhost` only; the API key and personal data would travel unencrypted over a network. | Terminate TLS at a reverse proxy (for example Caddy, nginx or a cloud load balancer) and keep the services on a private network. |
| **Database migrations run at application startup.** | Simple for a single instance, but several instances starting at once could race, and a failed migration stops the API. | Run migrations as a separate deployment step (for example an EF Core migration bundle in the release pipeline). |
| **SQLite and a single API instance.** | No horizontal scaling; fine for a demo workload. | A server database such as PostgreSQL. |
| **CPU-only LLM.** One classification takes about 10–35 seconds and the webhook call waits for it. | Slow responses; clients must allow long timeouts. | A GPU or a hosted model, and an asynchronous flow (accept with `202`, classify in the background). |
| **Small evaluation set.** 15 samples show a trend, not a reliable accuracy figure. | Accuracy on real traffic is unknown. | A larger labeled set from real (anonymised) requests and regular re-evaluation when the prompt or model changes. |

## Roadmap

- [x] Phase 1 – Planning
- [x] Phase 2 – Backend API
- [x] Phase 3 – Database (EF Core + SQLite)
- [x] Phase 4 – n8n workflow + Docker Compose
- [x] Phase 5 – AI integration (Ollama, model evaluation)
- [x] Phase 6 – Testing and hardening
- [x] Phase 7 – GitHub release
- [x] Phase 8 – Security review and hardening

Possible next steps: Claude API as an optional LLM provider (prepared in `.env.example`, not implemented),
a human review step for low-confidence classifications, user accounts for readers, and a retention period with a delete endpoint.

## License

[MIT](LICENSE)
