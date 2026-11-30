# Design

## Context

- Greenfield repo; only `openspec/` exists. See proposal.md for motivation.
- Host: Windows 11, Docker Desktop 29.x (WSL2 backend, 8 CPU / ~16 GB), Compose v5, GNU Make (Chocolatey), PowerShell 7, .NET SDKs 8-11, Git Bash.
- Docker Desktop's Kubernetes is enabled and runs ArgoCD. The current kubectl context is a **remote AKS cluster**. This design never calls kubectl.
- Requirements live in `specs/` (llm-gateway, trace-pipeline, demo-agent, local-stack-lifecycle).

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
 HOST (Windows)                         DOCKER COMPOSE project "agentgateway-langfuse"  (network: agentgateway-langfuse)
 +--------------------+                +---------------------------------------------------------+
 | DemoAgent (.NET 10)|  :8080  ------>| agentgateway  (:8080 llm, :15000 admin)                 |
 | `make agent`       |                |    | llm model -> provider: azure ----------------------+-----> Azure OpenAI
 |                    |                |    | OTLP gRPC                                          |
 |                    |  :4317  ------>| otel-collector (:4317 grpc, :4318 http, :13133 health) |
 +--------------------+                |    | otlphttp + basicauth                               |
 Browser --- :3000 ------------------->|    v                                                    |
                                       | langfuse-web (:3000)  <-->  langfuse-worker             |
                                       |    |                         |                          |
                                       |    +--> postgres  clickhouse  redis  minio (:9090->9000)|
                                       +---------------------------------------------------------+
 Optional profile "agent": the same DemoAgent image running inside the network, using service names.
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
|   +-- _common.ps1         (shared helpers: .env check/parse, ports, URLs)
|   +-- setup.ps1           (create .env if missing, generate secrets)
|   +-- up.ps1              (require .env, compose up --wait, print URLs)
|   +-- urls.ps1            (print URLs + Langfuse login)
|   +-- health.ps1          (HTTP checks for make health)
|   +-- clean.ps1           (confirm, then down -v)
|   +-- help.ps1            (list targets from `## ` comments)
+-- src/DemoAgent/
|   +-- DemoAgent.csproj
|   +-- Program.cs
|   +-- Dockerfile
|   +-- .dockerignore
+-- README.md
```

## Decisions

### D1. Docker Compose, not local Kubernetes
Decided in exploration. It's the fastest path to proving the integration, uses fewer resources than K8s plus ArgoCD plus Langfuse, and makes it easiest to debug the agent from the IDE. *Alternative:* docker-desktop K8s with Helm charts. Deferred until AKS-shaped validation is needed.

### D2. Langfuse v4 self-hosted, based on the upstream compose file
At implementation time the current release was **v4** (4.88.0), not v3. The topology is unchanged (web, worker, postgres, clickhouse, redis, minio). We copy those service definitions from Langfuse's official v4 `docker-compose.yml` into our single compose file, trimmed to the env vars we need and parameterised from `.env`. Upstream v4 also ships an optional `langfuse-ai-gateway` service. We leave it out because agentgateway fills that role. v4 runs in `events_only` mode: OTLP ingestion is unchanged, but the legacy `GET /api/public/traces` and `/observations` read APIs are disabled. Verification uses `GET /api/public/v2/observations`. *Alternative:* Langfuse Cloud. It's lighter, but the request is to install all components locally. *Alternative:* `include:` the upstream file. Rejected because we need to change ports, env and health checks, and overriding an included file is harder to read than owning it.

### D3. Headless Langfuse provisioning
Use Langfuse's `LANGFUSE_INIT_*` env vars (org id/name, project id/name, project public/secret key, user email/name/password) on `langfuse-web`. Keys are fixed values in `.env`, so the collector's credentials are known before first boot. `.env.example` holds `__GENERATE__` / `__GENERATE_HEX64__` markers. `make setup` replaces them with random alphanumeric values (URL-safe, because the Postgres password goes into `DATABASE_URL`) or 64 hex characters (`ENCRYPTION_KEY`). That covers the `pk-lf-`/`sk-lf-` keys, the admin password and all Langfuse internal secrets. Provisioning runs only on empty volumes, so changing the keys later requires `make clean`. *Alternative:* create keys in the UI and paste them into `.env`. Rejected because it's manual and breaks `make clean && make up`.

### D4. Collector authenticates with the `basicauth` extension
Langfuse ingests OTLP over **HTTP only** at `http://langfuse-web:3000/api/public/otel`. The `otlphttp` exporter appends `/v1/traces`. Auth is HTTP Basic with `public_key:secret_key`. We use the contrib collector's `basicauth/client` extension with `${env:LANGFUSE_PUBLIC_KEY}` / `${env:LANGFUSE_SECRET_KEY}`. That avoids computing base64 in Make or PowerShell. *Alternative:* a precomputed `Authorization` header in `.env`. Rejected because it duplicates the keys and drifts when they change. Requires the **contrib** image (`otel/opentelemetry-collector-contrib`).

Pipeline: `receivers: [otlp]` -> `processors: [memory_limiter, batch]` -> `exporters: [otlphttp/langfuse, debug]`. The `debug` exporter uses basic verbosity so spans are visible in `make logs s=otel-collector`. The `health_check` extension listens on `:13133`.

### D5. agentgateway standalone with a static YAML config
The config mounts read-only at `/config/config.yaml` and uses the **v1.7** schema (checked against the release's `schema/config.json`):
- `gateways.default.port: 8080`. LLM routes attach to the gateway named `default`. This replaces the deprecated `llm.port`.
- `llm.models[]`: one model named `AGW_MODEL` with `provider: azure` and params `model` (the deployment), `azureResourceName`, `azureResourceType: openAI`, `azureApiVersion` and `apiKey`. With `azureApiVersion: v1` the gateway calls `https://<resource>.openai.azure.com/openai/v1/chat/completions` and sends the key as `Authorization: Bearer`. A dated version switches to the legacy `/openai/deployments/<deployment>/...` path.
- `frontendPolicies.tracing` (replaces the deprecated `config.tracing`): `host: otel-collector:4317`, `protocol: grpc`, `randomSampling: true`, resource `service.name=agentgateway`, plus the Langfuse attribute mapping from upstream `examples/llm-telemetry/tracing/langfuse.yaml` (`gen_ai.prompt`/`gen_ai.completion`/token aliases).
- `config.adminAddr: 0.0.0.0:15000` so the host can reach `/ui`.
- agentgateway runs `shellexpand` over the **whole file, including comments**, so the file must never contain a dollar-brace placeholder in a comment. That mistake crashed startup once during implementation.

*Alternative:* point the agent directly at Azure OpenAI. Rejected because it defeats the purpose of the gateway.

### D6. Agent: .NET 10 console app on Microsoft Agent Framework
- Packages: `Microsoft.Agents.AI` and `Microsoft.Agents.AI.OpenAI` (and their `OpenAI` client dependency), plus `OpenTelemetry`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, and `OpenTelemetry.Instrumentation.Http`.
- The LLM client is an **OpenAI-compatible** chat client with its endpoint set to the gateway (`AGW_BASE_URL`, default `http://localhost:8080/v1`) and a placeholder API key. Azure specifics stay in the gateway. *Alternative:* Azure OpenAI client against the gateway. Rejected because the gateway exposes the OpenAI shape, and using it keeps the agent provider-agnostic.
- One `ChatClientAgent` with instructions and one function tool (`get_current_time(city)`), so traces show tool spans (spec: demo-agent).
- Versions: MAF **1.28.0** (GA), OpenTelemetry .NET **1.21.0**. The agent is built with `ChatClient.AsAIAgent(instructions, name, tools)`, then `.AsBuilder().UseOpenTelemetry("DemoAgent", a => a.EnableSensitiveData = true).Build()`.
- Telemetry: `UseOpenTelemetry` auto-wires an `OpenTelemetryChatClient` *below* the function-invoking client. That emits `invoke_agent` → `chat` spans plus `execute_tool` spans, all on the one source name `DemoAgent`. The TracerProvider therefore subscribes to `AddSource("DemoAgent")` (not separate MAF / Microsoft.Extensions.AI sources), plus HttpClient instrumentation for `traceparent` propagation. Resource is `service.name=demo-agent`, with an OTLP gRPC exporter to `OTEL_EXPORTER_OTLP_ENDPOINT`. A `using` disposes the provider on exit, which flushes spans.
- Error handling: the client uses `ClientRetryPolicy(maxRetries: 1)` so failures surface quickly (the SDK's default backoff took about 20 s). A connection failure prints the gateway URL and exits 1. An HTTP error from the gateway prints its status and exits 1.
- Config comes from env vars only (`AGW_BASE_URL`, `AGW_MODEL`, `OTEL_EXPORTER_OTLP_ENDPOINT`), with localhost defaults in code. `make agent` sets host values, and the compose `agent` profile sets service-name values.
- Container: multi-stage Dockerfile pinned to `dotnet/sdk:10.0.404` → `dotnet/runtime:10.0.15`, running as the non-root `app` user.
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
Make recipes call only `docker compose …`, `dotnet …` or `pwsh -NoProfile -File scripts/<x>.ps1`. These run the same whether Make spawns `sh` or `cmd`. Branching logic (env existence, confirmation prompt, HTTP checks, help text) lives in the `.ps1` scripts. `COMPOSE := docker compose --env-file .env`. The project name `agentgateway-langfuse` comes from `name:` in the compose file. The Makefile `-include`s `.env` as make variables but does **not** export them globally. Only the `agent` target exports `AGW_MODEL`, `AGW_BASE_URL` and `OTEL_EXPORTER_OTLP_ENDPOINT` (target-specific variables), plus `DOTNET_CLI_TELEMETRY_OPTOUT=1`. Two reasons: (a) the Azure key never enters the agent's environment, and (b) the `dotnet` and `docker` CLIs also honour `OTEL_EXPORTER_OTLP_ENDPOINT`. When it was exported globally, they sent their own `dotnet run` / `telemetry-setup` spans into Langfuse. Targets: `help` (default, parsed from `## ` comments), `setup`, `up`, `start`, `stop`, `restart`, `down`, `clean`, `ps`, `logs [s=]`, `health`, `pull`, `agent [p=]`, `agent-docker [p=]`, `urls`. *Alternative:* a pure PowerShell `stack.ps1`. Rejected because the user asked for a Makefile. *Alternative:* bash recipes. Rejected because they're fragile when Make picks `cmd`.

### D9. Health checks and startup ordering
Compose `healthcheck`s are defined on postgres, clickhouse, redis, minio and langfuse-web. The langfuse-web check probes `http://$HOSTNAME:3000/api/public/health`, because Next.js binds to the container hostname rather than 127.0.0.1, and the image has no `hostname` binary. The collector image reports health by itself, and its `health_check` extension serves `:13133` for `make health`. agentgateway (distroless) has no compose healthcheck and counts as ready once running. `depends_on: condition: service_healthy` orders Langfuse after its stores, and agentgateway depends on the collector. `make up` runs `scripts/up.ps1`: it requires `.env`, then runs `docker compose up -d --wait --wait-timeout 300` and prints URLs. Measured: about 53 s from empty volumes to all services healthy.

### D10. Version pinning
Image tags live in `.env.example` and are required (`:?`) in compose:

| Variable | Pinned |
|---|---|
| `AGW_IMAGE_TAG` (`cr.agentgateway.dev/agentgateway`) | v1.7.0 |
| `OTELCOL_IMAGE_TAG` | 0.166.0 |
| `LANGFUSE_IMAGE_TAG` (web + worker) | 4.88.0 |
| `POSTGRES_IMAGE_TAG` / `CLICKHOUSE_IMAGE_TAG` / `REDIS_IMAGE_TAG` | 17.12 / 26.3.62.3 / 7.4.12 |
| `MINIO_IMAGE_DIGEST` (`cgr.dev/chainguard/minio@…`) | sha256 digest |

Chainguard publishes MinIO only under a floating tag, so it is pinned **by digest**. That's stricter than a tag and satisfies the "no floating tags" requirement. NuGet versions are pinned in the csproj (all GA), and .NET base images in the Dockerfile.

## Risks / Trade-offs

- [The span shape from MAF doesn't map to Langfuse generations, so the model, tokens or I/O are missing] → Enable MAF sensitive data. Verify early with the task "first trace" and inspect raw attributes via the collector `debug` exporter. If needed, add a collector `transform` processor to map attributes to the `gen_ai.*` / `langfuse.*` keys Langfuse reads.
- ~~[Agent and gateway spans land in separate traces]~~ **Resolved:** agentgateway v1.7 continues the incoming `traceparent` (`clientSampling` defaults to true). Agent, HTTP, gateway and upstream Azure spans share one trace. Recorded in the README.
- [The LLM call is recorded twice as a Langfuse GENERATION: the agent's `chat` span and the gateway's span both carry GenAI attributes] → Token and cost totals per trace double-count. Accepted for now and documented in the README. Removing the gateway's extra `attributes:` block, or filtering by observation name, avoids it.
- ~~[The agentgateway config schema differs from this design]~~ **Happened:** v1.7 uses `gateways`, `llm.models` and `frontendPolicies.tracing`. D5 now reflects the real schema.
- [Langfuse v4 removed the legacy trace read APIs] → Scripts and checks use `/api/public/v2/observations`.
- [RAM pressure: Langfuse (ClickHouse) plus Docker Desktop K8s and ArgoCD on 16 GB] → Document a suggestion to disable Docker Desktop Kubernetes while the stack runs, and set ClickHouse to a modest memory config. `make stop` frees CPU when idle.
- [Port collisions with existing local services] → All host ports are overridable in `.env`, and `make up` failure output shows the conflicting port.
- [The Azure OpenAI key leaks via a git commit] → `.env` is in `.gitignore` from the first commit, and `.env.example` holds placeholders only.
- [kubectl accidentally targets production AKS] → Out of scope for this stack, and nothing in it calls kubectl. The README notes the current context.

## Migration Plan

Greenfield, nothing to migrate. Rollback means `make clean` and deleting the files. Moving to Kubernetes later means reusing `config/agentgateway/config.yaml`, `config/otel-collector/config.yaml` and the agent image, and replacing compose with the Langfuse Helm chart and Kubernetes manifests.

## Open Questions

Both original questions are resolved: versions are pinned (D10), and trace context is propagated (see Risks).
