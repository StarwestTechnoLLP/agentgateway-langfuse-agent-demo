# Design

## Context

- Greenfield repo; only `openspec/` exists. See proposal.md for motivation.
- Host: Windows 11, Docker Desktop 29.x (WSL2 backend, 8 CPU / ~16 GB), Compose v5, GNU Make (Chocolatey), PowerShell 7, .NET SDKs 8-11, Git Bash.
- Docker Desktop's Kubernetes is enabled and runs ArgoCD. The current kubectl context is a **remote AKS cluster**. This design never calls kubectl.
- Requirements live in `specs/` (llm-gateway, trace-pipeline, poc-agent, local-stack-lifecycle).

## Goals / Non-Goals

**Goals:**
- One `make up` brings the whole infrastructure to healthy. One `make agent` produces a trace in Langfuse.
- Configuration is fully declarative (`.env` + config files). There are no manual UI steps.
- The configs (gateway YAML, collector YAML, agent env vars) carry over to Kubernetes later with minimal change.

**Non-Goals:**
- Production hardening: TLS, HA, backups, Langfuse SSO, resource limits tuning.
- agentgateway Kubernetes / Gateway API mode, MCP or A2A routing, rate limiting, guardrails.
- Metrics and logs pipelines. This design covers traces only. The collector is structured so they can be added later.
- CI for the stack.

## Architecture

```
 HOST (Windows)                         DOCKER COMPOSE project "agw-poc"  (network: agw-poc)
 +--------------------+                +---------------------------------------------------------+
 | PocAgent (.NET 10) |  :8080  ------>| agentgateway  (:8080 llm, :15000 admin)                 |
 | `make agent`       |                |    | AI backend: azureOpenAI ---------------------------+-----> Azure OpenAI
 |                    |                |    | OTLP gRPC                                          |
 |                    |  :4317  ------>| otel-collector (:4317 grpc, :4318 http, :13133 health) |
 +--------------------+                |    | otlphttp + basicauth                               |
 Browser --- :3000 ------------------->|    v                                                    |
                                       | langfuse-web (:3000)  <-->  langfuse-worker             |
                                       |    |                         |                          |
                                       |    +--> postgres  clickhouse  redis  minio (:9090->9000)|
                                       +---------------------------------------------------------+
 Optional profile "agent": the same PocAgent image running inside the network, using service names.
```

## Repository layout

```
.
+-- Makefile
+-- docker-compose.yml
+-- .env.example            (committed; documented placeholders + pinned versions)
+-- .env                    (git-ignored; real secrets)
+-- .gitignore
+-- config/
|   +-- agentgateway/config.yaml
|   +-- otel-collector/config.yaml
+-- scripts/
|   +-- setup.ps1           (create .env if missing)
|   +-- wait-healthy.ps1    (poll compose health, print URLs)
|   +-- health.ps1          (HTTP checks for make health)
|   +-- clean.ps1           (confirm, then down -v)
+-- src/PocAgent/
|   +-- PocAgent.csproj
|   +-- Program.cs
|   +-- Dockerfile
+-- README.md
```

## Decisions

### D1. Docker Compose, not local Kubernetes
Decided in exploration. It's the fastest path to proving the integration, uses fewer resources than K8s plus ArgoCD plus Langfuse, and makes it easiest to debug the agent from the IDE. *Alternative:* docker-desktop K8s with Helm charts. Deferred until AKS-shaped validation is needed.

### D2. Langfuse v3 self-hosted, based on the upstream compose file
We copy the service definitions from Langfuse's official `docker-compose.yml` (web, worker, postgres, clickhouse, redis, minio) into our single compose file, parameterised from `.env`. *Alternative:* Langfuse Cloud. It's lighter, but the request is to install all components locally. *Alternative:* `include:` the upstream file. Rejected because we need to change ports, env and health checks, and overriding an included file is harder to read than owning it.

### D3. Headless Langfuse provisioning
Use Langfuse's `LANGFUSE_INIT_*` env vars (org id/name, project id/name, project public/secret key, user email/name/password) on `langfuse-web`. Keys are fixed values in `.env` (with `pk-lf-…`/`sk-lf-…` placeholders), so the collector's credentials are known before first boot. *Alternative:* create keys in the UI and paste them into `.env`. Rejected because it's manual and breaks `make clean && make up`.

### D4. Collector authenticates with the `basicauth` extension
Langfuse ingests OTLP over **HTTP only** at `http://langfuse-web:3000/api/public/otel`. The `otlphttp` exporter appends `/v1/traces`. Auth is HTTP Basic with `public_key:secret_key`. We use the contrib collector's `basicauth/client` extension with `${env:LANGFUSE_PUBLIC_KEY}` / `${env:LANGFUSE_SECRET_KEY}`. That avoids computing base64 in Make or PowerShell. *Alternative:* a precomputed `Authorization` header in `.env`. Rejected because it duplicates the keys and drifts when they change. Requires the **contrib** image (`otel/opentelemetry-collector-contrib`).

Pipeline: `receivers: [otlp]` -> `processors: [memory_limiter, batch]` -> `exporters: [otlphttp/langfuse, debug]`. The `debug` exporter uses basic verbosity so spans are visible in `make logs s=otel-collector`. The `health_check` extension listens on `:13133`.

### D5. agentgateway standalone with a static YAML config
The config mounts at `/config/config.yaml`. It defines one bind on `:8080` with a route to an AI backend whose provider is Azure OpenAI (resource host, deployment, API version from env). Backend auth uses the key from `${AZURE_OPENAI_API_KEY}`. Gateway tracing exports OTLP gRPC to `otel-collector:4317`. The admin UI binds `0.0.0.0:15000` so the host can reach it. The exact config schema changes between agentgateway releases, so the implementation must follow the docs for the **pinned** version. *Alternative:* point the agent directly at Azure OpenAI. Rejected because it defeats the purpose of the POC.

### D6. Agent: .NET 10 console app on Microsoft Agent Framework
- Packages: `Microsoft.Agents.AI` and `Microsoft.Agents.AI.OpenAI` (and their `OpenAI` client dependency), plus `OpenTelemetry`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, and `OpenTelemetry.Instrumentation.Http`.
- The LLM client is an **OpenAI-compatible** chat client with its endpoint set to the gateway (`AGW_BASE_URL`, default `http://localhost:8080/v1`) and a placeholder API key. Azure specifics stay in the gateway. *Alternative:* Azure OpenAI client against the gateway. Rejected because the gateway exposes the OpenAI shape, and using it keeps the agent provider-agnostic.
- One `ChatClientAgent` with instructions and one function tool (`get_current_time(city)`), so traces show tool spans (spec: poc-agent).
- Telemetry: wrap the agent with MAF's OpenTelemetry decorator (sensitive data **enabled**, so Langfuse shows input and output). Register a TracerProvider that subscribes to the MAF / Microsoft.Extensions.AI activity sources and HttpClient instrumentation, with resource `service.name=poc-agent` and an OTLP exporter to `OTEL_EXPORTER_OTLP_ENDPOINT` (default `http://localhost:4317`). Dispose the provider on exit to flush spans.
- Config comes from env vars only (`AGW_BASE_URL`, `AGW_MODEL`, `OTEL_EXPORTER_OTLP_ENDPOINT`). `make agent` sets host defaults, and the compose `agent` profile sets service-name values.
- *Alternative:* Python. Not chosen. The user selected .NET.

### D7. Ports
| Host | Service | Note |
|---|---|---|
| 3000 | langfuse-web | UI and OTLP ingest |
| 8080 | agentgateway | LLM listener |
| 15000 | agentgateway | admin UI |
| 4317 / 4318 | otel-collector | OTLP gRPC / HTTP |
| 13133 | otel-collector | health |
| 9090 | minio | S3 API (Langfuse presigned URLs need host access) |
Postgres, ClickHouse and Redis are **not** published, which avoids clashes with local installs. All ports are overridable via `.env`.

### D8. Makefile on Windows: thin targets, logic in PowerShell scripts
Make recipes call only `docker compose …`, `dotnet …` or `pwsh -NoProfile -File scripts/<x>.ps1`. These run the same whether Make spawns `sh` or `cmd`. Branching logic (env existence, confirmation prompt, health polling, HTTP checks) lives in the `.ps1` scripts. `COMPOSE := docker compose -p agw-poc --env-file .env`. Targets: `help` (default, parsed from `## ` comments), `setup`, `up`, `start`, `stop`, `restart`, `down`, `clean`, `ps`, `logs [s=]`, `health`, `pull`, `agent [p=]`, `agent-docker [p=]`, `urls`. *Alternative:* a pure PowerShell `stack.ps1`. Rejected because the user asked for a Makefile. *Alternative:* bash recipes. Rejected because they're fragile when Make picks `cmd`.

### D9. Health checks and startup ordering
Compose `healthcheck`s go on postgres, clickhouse, redis, minio, langfuse-web and otel-collector. `depends_on: condition: service_healthy` orders Langfuse after its stores, and the collector and agentgateway after nothing critical (the collector retries exports). `make up` runs `docker compose up -d --wait`, then `wait-healthy.ps1` prints URLs. Langfuse web can take 1-2 min on first boot because of migrations, so the wait timeout is 300 s.

### D10. Version pinning
Image tags live in `.env.example` (`AGW_IMAGE_TAG`, `OTELCOL_IMAGE_TAG`, `LANGFUSE_IMAGE_TAG`, `POSTGRES_IMAGE_TAG`, …). The implementer picks the current stable release of each at implementation time and records it there. NuGet versions are pinned in the csproj (MAF prerelease is allowed if it's the only option).

## Risks / Trade-offs

- [The span shape from MAF doesn't map to Langfuse generations, so the model, tokens or I/O are missing] → Enable MAF sensitive data. Verify early with the task "first trace" and inspect raw attributes via the collector `debug` exporter. If needed, add a collector `transform` processor to map attributes to the `gen_ai.*` / `langfuse.*` keys Langfuse reads.
- [Agent and gateway spans land in separate traces] → HttpClient instrumentation injects `traceparent`. Whether agentgateway continues the incoming trace depends on its version. That's acceptable for the POC: the agent trace alone satisfies the specs. Record the observation in the README.
- [The agentgateway config schema differs from this design] → Pin the version, follow that version's docs, and keep the config in one small file.
- [RAM pressure: Langfuse (ClickHouse) plus Docker Desktop K8s and ArgoCD on 16 GB] → Document a suggestion to disable Docker Desktop Kubernetes during the POC, and set ClickHouse to a modest memory config. `make stop` frees CPU when idle.
- [Port collisions with existing local services] → All host ports are overridable in `.env`, and `make up` failure output shows the conflicting port.
- [The Azure OpenAI key leaks via a git commit] → `.env` is in `.gitignore` from the first commit, and `.env.example` holds placeholders only.
- [kubectl accidentally targets production AKS] → Out of scope for this stack, and nothing in it calls kubectl. The README notes the current context.

## Migration Plan

Greenfield, nothing to migrate. Rollback means `make clean` and deleting the files. Moving to Kubernetes later means reusing `config/agentgateway/config.yaml`, `config/otel-collector/config.yaml` and the agent image, and replacing compose with the Langfuse Helm chart and Kubernetes manifests.

## Open Questions

- Which exact versions to pin (agentgateway, collector-contrib, Langfuse, MAF NuGet). Resolve at implementation time from current stable releases.
- Whether the pinned agentgateway release propagates W3C trace context to its own spans. Observe and document. It doesn't change the specs.
