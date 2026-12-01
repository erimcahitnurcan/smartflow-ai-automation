# SmartFlow – Security requirements

Version 1.0 · Applies to the Docker Compose stack in this repository

Each requirement is testable and names how it is verified:

- **Unit/integration:** a test in `tests/SmartFlow.Api.Tests` (`dotnet test`, runs in CI).
- **Smoke:** a check in `scripts/smoke-test.ps1` against the running stack (run locally; needs the LLM).
- **Review:** a configuration or code review. There is no automated test for it.

`SF-nn` refers to a finding in the [threat model](THREAT-MODEL.md).

## Authentication and authorization

| ID | Requirement | Verified by |
|---|---|---|
| SR-01 | `POST /api/requests` accepts a request only with the write key in `X-Api-Key`; otherwise `401` and nothing is stored. | Integration: `Post_without_api_key_returns_401_and_stores_nothing`, `Post_with_wrong_api_key_returns_401` · Smoke: *API rejects writes without API key (401)* |
| SR-02 | `GET /api/requests` and `GET /api/requests/{id}` answer only with the read key in `X-Api-Key`; otherwise `401` (SF-01). | Integration: `Get_without_api_key_returns_401`, `Get_with_wrong_api_key_returns_401` · Smoke: *API rejects reads without API key (401)* |
| SR-03 | Least privilege: the write key cannot read and the read key cannot write (SF-01). | Integration: `Write_key_cannot_read_stored_requests`, `Read_key_cannot_create_requests` |
| SR-04 | Fail closed: when a key is not configured, every request that needs it is rejected. Docker Compose refuses to start without the keys. | Integration: `Post_is_rejected_when_server_has_no_api_key_configured`, `Get_is_rejected_when_server_has_no_read_key_configured` · Review: `${VAR:?}` in `docker-compose.yml` |
| SR-05 | API keys are compared in constant time, independent of how many characters match and of the key length (SF-02). | Unit: `Comparable_bytes_have_the_same_length_for_every_key`, `Comparable_bytes_of_a_very_long_key_have_the_same_length`, `Identical_keys_match`, `Different_keys_do_not_match` |
| SR-06 | The webhook accepts a request only with the webhook key in `X-Webhook-Key`; otherwise n8n answers `403` before the workflow runs (SF-05). | Smoke: *Webhook rejects requests without the webhook key (403)*, *Webhook rejects a wrong webhook key (403)* |
| SR-07 | Every secret is a random value of at least 256 bits, and each secret is different. | Review: README quick start (32 random bytes from `RandomNumberGenerator`) |

## Input and output validation

| ID | Requirement | Verified by |
|---|---|---|
| SR-08 | The webhook rejects invalid input (`text` missing, empty or over 5000 characters, malformed `senderEmail`) with `400` and a clean message before the LLM is called. | Smoke: *Webhook rejects … with 400 and the expected message* (4 cases) |
| SR-09 | LLM output is untrusted: generation is bound to a JSON schema, and the API validates every field again with the same rules (enum values, required fields, length limits). | Unit: the 14 tests in `CreateSupportRequestDtoValidationTests` · Integration: `Post_with_unknown_category_returns_400`, `Post_with_missing_summary_returns_400_with_field_error`, `Workflow_output_schema_matches_schema_file` |
| SR-10 | The system prompt tells the model to treat the request only as data, and the prompt in the workflow is identical to the evaluated prompt file. | Integration: `Workflow_system_prompt_matches_prompt_file` · Known limitation: SF-08 |
| SR-11 | Server-generated fields (`id`, `createdAtUtc`, `needsReview`) cannot be set by the client. | Review: `SupportRequestEndpoints.Create` sets both; the DTO has no such properties |
| SR-28 | Requests whose text looks like an instruction to the model, or whose model output contains a link or markup, are stored with `needsReview = true` and can be listed with `?needsReview=true`; the flag is computed in code, never by the model, and does not change the classification (SF-08). | Unit: `Instructions_to_the_model_are_flagged`, `Normal_support_requests_are_not_flagged`, `Links_and_markup_in_the_model_output_are_flagged`, `Plain_model_output_is_not_flagged` · Integration: `Request_with_an_instruction_to_the_model_is_flagged_for_review`, `Request_with_a_link_in_the_model_output_is_flagged_for_review`, `Normal_request_is_not_flagged_for_review`, `Review_flag_does_not_change_the_classification`, `List_filters_by_review_flag` · Smoke: *Request with an instruction to the model is flagged for review*, *Normal request is not flagged for review* |

## Resource limits

| ID | Requirement | Verified by |
|---|---|---|
| SR-12 | The API rejects request bodies over 64 KB with `413` before deserializing them; the largest valid payload is accepted (SF-03). | Integration (on Kestrel): `Post_with_body_over_64_KB_returns_413_and_stores_nothing`, `Post_with_largest_valid_payload_is_accepted` |
| SR-13 | The webhook rejects bodies over 1 MB before the workflow runs (SF-03, SF-05). | Smoke: *Webhook rejects bodies over 1 MB before the workflow runs* |
| SR-14 | `/api/requests` allows at most 60 requests per minute per key role (write, read, no valid key) and answers `429` above that; requests without a valid key cannot use up the limit of key holders; `/health` is not limited (SF-04). | Integration: `Requests_over_the_rate_limit_return_429`, `Rate_limit_is_shared_by_all_endpoints_of_one_key`, `Requests_without_a_valid_key_do_not_use_up_the_limit_of_key_holders`, `Readers_do_not_use_up_the_limit_of_the_writer`, `Health_endpoint_is_not_rate_limited` |
| SR-15 | List queries are bounded: `pageSize` is at most 100. | Integration: `List_rejects_invalid_paging_with_400` |
| SR-16 | At most 4 LLM requests wait in Ollama's queue; more are rejected at once (SF-05). | Review: `OLLAMA_MAX_QUEUE` in `docker-compose.yml` (verified with `printenv` in the container) |

## Data protection

| ID | Requirement | Verified by |
|---|---|---|
| SR-17 | n8n keeps no copy of successfully processed requests; failed executions are kept at most 7 days (SF-06). | Smoke: *n8n does not store successful executions* · Review: `EXECUTIONS_DATA_*` in `docker-compose.yml` |
| SR-18 | Error responses do not reveal internals: `400` contains only the validation reason (no n8n line numbers), `502` is a generic message. | Smoke: the four `400` checks compare the message exactly · Review: Respond 502 node |
| SR-19 | Secrets exist only in `.env`, which is ignored by Git and excluded from the Docker build context. Exported workflows reference credentials by name and id only. | Review: `.gitignore`, `.dockerignore`, `scripts/export-n8n-workflows.ps1`; before each commit the diff is scanned for the values in `.env` |
| SR-20 | No personal email address appears in commits, tags or files; Git uses the GitHub noreply address. | Review: `git log --format=%ae`, before each commit |

## Network exposure and platform

| ID | Requirement | Verified by |
|---|---|---|
| SR-21 | Every published port is bound to `127.0.0.1`. | Review: `docker-compose.yml` |
| SR-22 | Ollama is not published on the host unless `docker-compose.eval.yml` is used (SF-09). | Smoke: *Ollama is not reachable from the host* |
| SR-23 | The API container runs as the non-root `app` user. | Review: `USER app` in `Dockerfile` |
| SR-24 | Every pull request builds with warnings as errors, runs the tests, builds the Docker image and checks that the container starts and reports healthy; dependencies are checked weekly, without .NET major version jumps (SF-07). | Review: `.github/workflows/ci.yml`, `.github/dependabot.yml` |
| SR-25 | The API and n8n images contain no HIGH or CRITICAL vulnerability for which a fix exists, except accepted n8n findings with an expiry date in `n8n/.trivyignore`; every pull request is blocked otherwise. | CI: both Trivy steps in `.github/workflows/ci.yml` |
| SR-26 | `main` can only change through a pull request whose CI checks passed; it cannot be deleted or force-pushed. | Review: repository ruleset *Protect main* |
| SR-27 | The repository is scanned continuously for vulnerable code (CodeQL), vulnerable or malicious dependencies (Dependabot alerts) and leaked secrets; pushes that contain a known secret format are blocked. | Review: Settings → Advanced Security (CodeQL default setup, Dependabot alerts and malware alerts, Secret Protection with push protection) |

## Not required (accepted risks)

These are deliberately not required for the intended local deployment. Each is explained in the threat model:
prompt injection cannot be fully prevented (SF-08), no TLS (SF-10), no per-user accounts or audit trail (SF-11),
no rate limit in front of n8n for clients that have the webhook key (SF-05 residual risk).
