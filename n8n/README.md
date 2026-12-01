# n8n workflows

`workflows/` contains the SmartFlow n8n workflows as portable JSON.
They contain no secrets: credentials are referenced by name only.

| File | Purpose |
|---|---|
| `workflows/smartflow-classify-support-request.json` | `POST /webhook/support-request` → build LLM request → classify with Ollama (`llama3.2:3b`, JSON schema output) → parse → save via SmartFlow API → respond with the stored record |

The system prompt and JSON schema inside the **Build LLM request** node are copies of
[`prompts/`](../prompts). Keep them identical; the evaluation in [`eval/`](../eval) measured exactly that prompt.
The model must be downloaded once: `docker compose exec ollama ollama pull llama3.2:3b`.

## Webhook contract

```http
POST http://localhost:5678/webhook/support-request
Content-Type: application/json
X-Webhook-Key: <SMARTFLOW_WEBHOOK_KEY from .env>

{ "text": "I forgot my password and cannot log in.", "senderEmail": "customer@example.com" }
```

`senderEmail` is optional.

| Status | When | Body |
|---|---|---|
| `201 Created` | Classified and stored | The stored request |
| `400 Bad Request` | `text` missing/empty or over 5000 characters, or `senderEmail` malformed (checked before the LLM is called) | `{ "error": "<reason>" }` |
| `403 Forbidden` | `X-Webhook-Key` missing or wrong (checked by n8n before the workflow runs) | empty |
| `500 Internal Server Error` | Body larger than 1 MB (`N8N_PAYLOAD_SIZE_MAX`); rejected by n8n before the workflow runs. n8n reports this as 500, not 413 | `{ "message": "There was a problem executing the workflow" }` |
| `502 Bad Gateway` | The LLM call, parsing or saving failed, or Ollama's queue is full (`OLLAMA_MAX_QUEUE`) | `{ "error": "The request could not be classified or stored. ..." }` – details are only in the n8n execution log |

## Execution data

Execution data contains the customer's text and email. `docker-compose.yml` therefore sets
`EXECUTIONS_DATA_SAVE_ON_SUCCESS=none` (the API already stores the result) and keeps failed executions
for 7 days (`EXECUTIONS_DATA_MAX_AGE=168`) for debugging. As a consequence, successful runs do not appear
under **Executions** in the n8n UI.

## Smoke test

`.\scripts\smoke-test.ps1` checks this contract end to end against the running stack
(it stores one real request).

## Import a workflow into a fresh n8n

With the stack running (`docker compose up -d`), from the repository root:

```powershell
docker compose cp n8n/workflows/smartflow-classify-support-request.json n8n:/tmp/workflow.json
docker compose exec n8n n8n import:workflow --input=/tmp/workflow.json
```

Then in the n8n UI (http://localhost:5678):

1. **Overview → Credentials → Create credential → Header Auth**, name it `SmartFlow API key`.
   - Name: `X-Api-Key`
   - Value: the `SMARTFLOW_API_KEY` value from your `.env`
2. Create a second **Header Auth** credential named `SmartFlow webhook key`.
   - Name: `X-Webhook-Key`
   - Value: the `SMARTFLOW_WEBHOOK_KEY` value from your `.env`
3. Open the workflow and select the credentials: `SmartFlow webhook key` in the **Webhook** node,
   `SmartFlow API key` in the **Save to SmartFlow API** node.
4. Click **Publish**.

## Export after changing a workflow

```powershell
.\scripts\export-n8n-workflows.ps1
```

The script removes instance data from the raw n8n export (owner name and email, project IDs)
so the files are safe to commit. Review the diff before committing.
