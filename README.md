# agentgateway + Langfuse + OpenTelemetry POC

A local proof of concept: a **Microsoft Agent Framework** agent (.NET 10) calls Azure OpenAI
**only through agentgateway**, and every run is traced end to end into a self-hosted
**Langfuse** through an **OpenTelemetry Collector**. Everything runs in Docker Compose and is
controlled with `make`.

```
 HOST (Windows)                         DOCKER COMPOSE project "agw-poc"
 +--------------------+                +---------------------------------------------------------+
 | PocAgent (.NET 10) |  :8080  ------>| agentgateway  (:8080 LLM, :15000 admin UI)              |
 | `make agent`       |                |    | azure provider ------------------------------------+-----> Azure OpenAI
 |                    |                |    | OTLP gRPC                                          |
 |                    |  :4317  ------>| otel-collector (:4317 gRPC, :4318 HTTP, :13133 health) |
 +--------------------+                |    | otlphttp + basicauth                               |
 Browser --- :3000 ------------------->|    v                                                    |
                                       | langfuse-web (:3000)  <-->  langfuse-worker             |
                                       |    +--> postgres  clickhouse  redis  minio (:9090)      |
                                       +---------------------------------------------------------+
```

## Prerequisites

- Docker Desktop (WSL2 backend), about 4-6 GB of RAM free for the stack
- GNU Make (`choco install make`)
- PowerShell 7 (`pwsh`)
- .NET 10 SDK (only to run the agent on the host; `make agent-docker` needs only Docker)
- An Azure OpenAI resource with a chat model deployment and its API key

## Quick start

```powershell
make setup        # creates .env with generated secrets (never overwrites an existing .env)
notepad .env      # fill in AZURE_OPENAI_RESOURCE_NAME, AZURE_OPENAI_DEPLOYMENT, AZURE_OPENAI_API_KEY
make up           # starts everything and waits until healthy (first start takes about 1 minute)
make agent p="What time is it in Chennai?"
```

Then open http://localhost:3000, log in as `admin@example.com` with the
`LANGFUSE_INIT_USER_PASSWORD` value from `.env`, open the **agentgateway-poc** project, and
look under **Tracing**.

`AZURE_OPENAI_RESOURCE_NAME` is **only** the `<name>` part of `https://<name>.openai.azure.com`
(for example `my-aoai`), **not** the full endpoint URL. The gateway builds the URL itself. Keep
`AZURE_OPENAI_API_VERSION=v1` unless your resource needs a dated API version. After editing
`.env` while the stack is running, apply it with `make up`.

## Make commands

| Command | What it does |
|---|---|
| `make` / `make help` | List all targets |
| `make setup` | Create `.env` from `.env.example` with random secrets. Never overwrites. |
| `make up` | Start all services, wait until healthy, print URLs |
| `make stop` | Stop containers, keep containers and data (fast pause) |
| `make start` | Resume after `make stop` |
| `make restart` | Restart all services |
| `make down` | Remove containers and network, **keep** data volumes |
| `make clean` | Remove containers **and all data** (asks you to type `yes`) |
| `make ps` | Service status |
| `make logs` / `make logs s=agentgateway` | Follow logs of everything, or of one service |
| `make health` | Check gateway, admin UI, collector and Langfuse. Non-zero exit on failure. |
| `make pull` | Pull the pinned images |
| `make urls` | Print the URLs and the Langfuse login |
| `make agent [p="..."]` | Run the agent on the host (interactive without `p`) |
| `make agent-docker [p="..."]` | Build and run the agent as a container inside the stack |

## URLs and ports

| URL | Service |
|---|---|
| http://localhost:3000 | Langfuse UI (also OTLP ingest at `/api/public/otel`) |
| http://localhost:8080/v1 | agentgateway OpenAI-compatible endpoint |
| http://localhost:15000/ui | agentgateway admin UI |
| localhost:4317 / 4318 | Collector OTLP gRPC / HTTP |
| http://localhost:13133 | Collector health |
| localhost:9090 | MinIO S3 API (Langfuse media uploads) |

Every host port can be changed in `.env`. All published ports are bound to `127.0.0.1`, so only
this machine can reach them. Postgres, ClickHouse and Redis are not published at all.

**LLM Playground**: the admin UI (http://localhost:15000/ui → LLM → Chat Playground) can send
test requests through the gateway. Choose model `poc-model` and leave the API key empty. The
gateway config already allows CORS from the admin UI's origin. Don't use the UI's "Apply CORS"
button: the config is mounted read-only, so UI edits fail by design and the file in git stays the
source of truth.

## How it fits together

- **agentgateway** ([config/agentgateway/config.yaml](config/agentgateway/config.yaml)) serves
  model `poc-model` and maps it to your Azure deployment. To rename it, change the model `name:`
  in that file **and** `AGW_MODEL` in `.env` (the agent sends `AGW_MODEL`). Only the gateway
  has the Azure key. The agent sends a placeholder key.
- **Agent** ([src/PocAgent/Program.cs](src/PocAgent/Program.cs)) is a `ChatClientAgent` with one
  tool (`get_current_time`), wrapped with MAF's `UseOpenTelemetry` (sensitive data on, so prompts
  and completions are recorded). HttpClient instrumentation propagates `traceparent` to the gateway.
- **Collector** ([config/otel-collector/config.yaml](config/otel-collector/config.yaml)) receives
  OTLP and exports to Langfuse over OTLP/HTTP, authenticated with the `basicauth` extension and
  the project keys from `.env`. The `debug` exporter prints span summaries in `make logs s=otel-collector`.
- **Langfuse v4** creates its org, project, API keys and admin user from `LANGFUSE_INIT_*` on first
  start, so there are no manual UI steps, even after `make clean`.

## What a trace looks like

One `make agent` run produces **a single trace** containing both the agent's and the gateway's spans:

```
invoke_agent poc-agent            AGENT       (MAF agent run, root)
  chat poc-model                  GENERATION  (MAF chat call: model, messages, tokens)
    POST                          SPAN        (HttpClient -> agentgateway, carries traceparent)
      POST /v1/chat/completions   GENERATION  (agentgateway span: provider, prompt, completion, tokens)
        POST <resource>.openai.azure.com:443   SPAN  (gateway -> Azure)
  execute_tool get_current_time   TOOL        (when the model calls the tool)
```

Observations from the POC:

- **The gateway continues the agent's trace.** agentgateway v1.7 honours the incoming W3C
  `traceparent` (`clientSampling` defaults to true), so agent and gateway spans share one trace
  instead of producing two.
- **The LLM call appears as two generations**: the agent's `chat` span and the gateway's span. Both
  carry GenAI attributes, so Langfuse's token and cost totals for a trace count the call twice. If
  that matters, filter by observation name in Langfuse, or remove the extra `attributes:` block
  from the gateway's tracing config.
- **Cost shows blank** for Azure deployments whose model Langfuse has no price for (for example
  `gpt-5.4-mini`). Token usage is still recorded. Add a model definition under Langfuse **Settings
  -> Models** to get costs.
- Langfuse v4 runs in `events_only` mode: the legacy `GET /api/public/traces` API is disabled. Use
  the UI or `GET /api/public/v2/observations?traceId=...`.

## Pinned versions

Image tags live in `.env.example` (never `latest`):

| Component | Version |
|---|---|
| agentgateway | v1.7.0 |
| otel-collector-contrib | 0.166.0 |
| Langfuse web / worker | 4.88.0 |
| Postgres / ClickHouse / Redis | 17.12 / 26.3.62.3 / 7.4.12 |
| MinIO (Chainguard) | pinned by digest (only a floating tag is published) |
| .NET base images | sdk 10.0.404 / runtime 10.0.15 |
| Microsoft.Agents.AI(.OpenAI) | 1.28.0 |
| OpenTelemetry .NET | 1.21.0 |

## Troubleshooting

- **Port already in use**: change the matching `*_PORT` in `.env`, then run `make up` again.
- **No traces in Langfuse**: run `make logs s=otel-collector`. `Exporting failed ... 401` means the
  `LANGFUSE_INIT_PROJECT_*` keys don't match the project. That happens if you edit them after the
  first start, because provisioning runs only once. `make clean && make up` re-provisions.
- **Gateway returns 503 `dns resolution failed`**: `AZURE_OPENAI_RESOURCE_NAME` is wrong (it must
  be the resource name, not the full URL).
- **Empty answer with `finish_reason: content_filter`**: that is Azure's content filter on your
  deployment, not the gateway. The PII filter can flag harmless short replies. Rephrase the prompt,
  or adjust the deployment's content filter in Azure AI Foundry.
- **Gateway returns 401/404 from Azure**: check `AZURE_OPENAI_API_KEY` and `AZURE_OPENAI_DEPLOYMENT`.
  After editing `.env`, run `docker compose --env-file .env up -d agentgateway` to apply it.
- **First `make up` is slow**: Langfuse runs database migrations on first boot. `make up` waits up to 5 minutes.
- **Low memory**: Docker Desktop's built-in Kubernetes (and anything on it, such as ArgoCD) competes
  for RAM. Consider disabling it in Docker Desktop -> Settings -> Kubernetes while using this POC.
- **kubectl warning**: nothing here uses kubectl, but your current kubectl context may point at a
  remote AKS cluster. Check with `kubectl config current-context` before running cluster commands.
- **agentgateway config gotcha**: agentgateway expands dollar-brace environment variables everywhere
  in its config file, **including comments**. A placeholder written in a comment makes it fail at startup.

## Repository layout

```
Makefile                      make targets (logic lives in scripts/*.ps1)
docker-compose.yml            the whole stack (+ optional "agent" profile)
.env.example                  documented settings and pinned versions (.env is git-ignored)
config/agentgateway/          gateway config (Azure OpenAI provider + tracing)
config/otel-collector/        collector config (OTLP in, Langfuse out)
scripts/                      setup / up / urls / health / clean / help (PowerShell 7)
src/PocAgent/                 the Microsoft Agent Framework agent + Dockerfile
openspec/                     the OpenSpec change that specifies this POC
```
