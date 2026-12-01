# SmartFlow – Security architecture

Version 1.0 · How the controls from the [security requirements](SECURITY-REQUIREMENTS.md) fit together.
Findings (`SF-nn`) are described in the [threat model](THREAT-MODEL.md).

## 1. Defense in depth

No single control is trusted alone. A request from the outside passes these layers, and each one limits
what an attacker gains when the layer before it fails:

```mermaid
flowchart TB
    req(["Request to POST /webhook/support-request"])
    l1["1 · Network<br/>ports bound to 127.0.0.1, Ollama not published"]
    l2["2 · n8n webhook<br/>X-Webhook-Key (403), body ≤ 1 MB"]
    l3["3 · Input validation in n8n<br/>text 1–5000 chars, valid email (400)"]
    l4["4 · LLM<br/>system prompt, JSON schema, temperature 0, queue ≤ 4"]
    l5["5 · SmartFlow API<br/>write key, body ≤ 64 KB, rate limit, field validation"]
    l6["6 · Storage<br/>SQLite in a Docker volume, non-root container"]

    req --> l1 --> l2 --> l3 --> l4 --> l5 --> l6
```

| If this layer fails … | … the next layer still ensures |
|---|---|
| Port exposed to a network (1) | Every request still needs the webhook key (2) |
| Webhook key leaks (2) | Input is validated and size-limited (3); Ollama's queue is bounded (4); the attacker cannot read stored data, because reading needs a different key (5) |
| Prompt injection changes the LLM output (4) | The output must match the schema and pass the API's validation; the LLM has no tools and cannot trigger actions (5) |
| Write key leaks from n8n (5) | The key cannot read the stored personal data (least privilege) |

## 2. Credentials and secrets

| Secret | Where it is stored | Used by | Grants | Cannot |
|---|---|---|---|---|
| `SMARTFLOW_WEBHOOK_KEY` | `.env`, n8n credential *SmartFlow webhook key* | Clients of the webhook | Submit requests (starts an LLM call, creates a record) | Read stored data |
| `SMARTFLOW_API_KEY` (write key) | `.env`, n8n credential *SmartFlow API key* | n8n | `POST /api/requests` | Read stored data |
| `SMARTFLOW_READ_API_KEY` (read key) | `.env` only | Readers of stored requests | `GET /api/requests`, `GET /api/requests/{id}` | Create records |
| `N8N_ENCRYPTION_KEY` | `.env` | n8n | Decrypts the credentials stored by n8n | – |
| n8n owner password | n8n database (hashed) | Developer | n8n UI: workflows, credentials, executions | – |

**Rules**

- `.env` is listed in `.gitignore` and `.dockerignore`; only `.env.example` with placeholders is committed.
- Docker Compose fails to start when a required secret is missing (`${VAR:?}`), and the API rejects requests
  when its key is not configured (fail closed).
- n8n stores credentials encrypted with `N8N_ENCRYPTION_KEY`. Exported workflows reference credentials by
  name and id only; `scripts/export-n8n-workflows.ps1` also removes the owner's name and email.

**Rotating a key** (for example after a leak)

1. Generate a new value (README, quick start step 1) and replace it in `.env`.
2. For `SMARTFLOW_WEBHOOK_KEY` or `SMARTFLOW_API_KEY`: update the matching n8n credential (Overview → Credentials).
3. `docker compose up -d` – the API picks up changed keys when its container is recreated.
4. Run `.\scripts\smoke-test.ps1` – it reads the keys from `.env` and checks that old or missing keys are rejected.

`N8N_ENCRYPTION_KEY` cannot simply be replaced: n8n could no longer decrypt its stored credentials.
Rotating it means exporting the credentials decrypted, changing the key and importing them again.

## 3. Network exposure

| Service | Inside the Docker network | On the host | Authentication |
|---|---|---|---|
| SmartFlow API | `api:8080` | `127.0.0.1:8080` | Write key / read key; `/health` open |
| n8n | `n8n:5678` | `127.0.0.1:5678` | Webhook key; UI with the owner account |
| Ollama | `ollama:11434` | Not published (`127.0.0.1:11435` only with `docker-compose.eval.yml`) | None |

Binding to `127.0.0.1` keeps the services off the local network. All traffic is plain HTTP; this is acceptable
only because it never leaves the machine (SF-10).

## 4. Personal data

| Where | What | Retention |
|---|---|---|
| API database (`api_data` volume, SQLite) | Request text, `senderEmail`, classification | Until the volume is deleted; there is no deletion endpoint (SF-12) |
| n8n database (`n8n_data` volume) | Failed executions: request text, email, error details | 7 days (`EXECUTIONS_DATA_MAX_AGE=168`); successful executions are not kept (SF-06) |
| Ollama | Nothing is persisted per request | – |
| Container logs | The API logs no request bodies (`Microsoft.AspNetCore` at `Warning`) | Docker log retention |

## 5. Build and supply chain

- The API image is built in two stages; the runtime stage contains only the ASP.NET Core runtime and runs as the
  non-root `app` user.
- The Ollama image is pinned to an exact version in `docker-compose.yml`. n8n is built from `n8n/Dockerfile`:
  the pinned official image plus the fixed Alpine packages, without npm (community nodes are disabled).
- CI (`.github/workflows/ci.yml`) runs with `contents: read`, builds with warnings as errors, runs the tests,
  builds the API and n8n images, scans both with Trivy (fails on fixable HIGH or CRITICAL vulnerabilities; the
  accepted n8n findings are listed with an expiry date in `n8n/.trivyignore`), starts each container until its
  health endpoint answers, and validates both compose configurations. The Trivy action is pinned by commit SHA.
- `main` is protected by a ruleset: changes only through pull requests, the CI checks *Build and test* and
  *Docker image builds* are required (accepted only from GitHub Actions), no deletion, no force push.
- GitHub Advanced Security features for public repositories are enabled: CodeQL code scanning (C# and GitHub
  Actions), Dependabot alerts, malware alerts and security updates, secret scanning with push protection,
  and private vulnerability reporting.
- Dependabot (`.github/dependabot.yml`) checks NuGet packages, the base images of both Dockerfiles, the compose
  images and GitHub Actions weekly. `n8n/Dockerfile` uses the Docker Hub name `n8nio/n8n` (same image as
  `docker.n8n.io/n8nio/n8n`), which Dependabot can look up.
  .NET major versions of the base images are ignored: an upgrade to a new major version is planned separately.
  CI does not run n8n or the LLM, so updates of those images must pass the smoke test before merging.
- The base images and the first-party actions are not pinned by digest (accepted, SF-07). The n8n image is not
  reproducible: `apk upgrade` installs the newest fixed packages at build time, so CI scans every build. The Ollama
  image is third-party and not part of the CI scan, because its vulnerabilities can only be fixed upstream;
  update it through Dependabot.
