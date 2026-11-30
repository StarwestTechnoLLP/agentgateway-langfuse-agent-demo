# Tasks

## 1. Repository scaffolding and configuration

- [x] 1.1 Create `.gitignore` covering `.env`, `bin/`, `obj/`, `.vs/`, and verify `git check-ignore .env` reports it ignored
- [x] 1.2 Look up current stable releases of agentgateway, otel-collector-contrib, Langfuse (web/worker), Postgres, ClickHouse, Redis and MinIO, and record them as `*_IMAGE_TAG` values in `.env.example`; verify none is `latest`
- [x] 1.3 Complete `.env.example` with documented placeholders for Azure OpenAI (endpoint host, deployment, API version, key), Langfuse bootstrap (org/project ids, `pk-lf-`/`sk-lf-` keys, admin user email/password), Langfuse internals (NEXTAUTH secret, salt, encryption key, DB/ClickHouse/Redis/MinIO passwords) and overridable host ports; verify every variable referenced later in compose appears there

## 2. Langfuse stack

- [x] 2.1 Add postgres, clickhouse, redis and minio services to `docker-compose.yml` (project `agentgateway-langfuse`, named volumes, healthchecks, only MinIO published on `${MINIO_PORT:-9090}`), derived from Langfuse's official compose; verify `docker compose -p agentgateway-langfuse --env-file .env config` validates
- [x] 2.2 Add langfuse-worker and langfuse-web services with `depends_on: service_healthy` and the `LANGFUSE_INIT_*` headless-provisioning env vars from `.env`; verify `docker compose up -d --wait langfuse-web` succeeds
- [x] 2.3 Verify headless provisioning: log in at `http://localhost:3000` with the `.env` admin credentials and confirm the project exists with the configured public key

## 3. OpenTelemetry Collector

- [x] 3.1 Write `config/otel-collector/config.yaml` with otlp receiver (grpc 4317, http 4318), memory_limiter + batch processors, `basicauth/client` extension using Langfuse keys from env, `otlphttp/langfuse` exporter to `http://langfuse-web:3000/api/public/otel`, `debug` exporter, and `health_check` on 13133; verify it passes `otelcol-contrib validate --config` (run in the pinned image)
- [x] 3.2 Add the `otel-collector` service (contrib image, config mount, Langfuse key env, ports 4317/4318/13133, healthcheck); verify `curl http://localhost:13133` returns 200
- [x] 3.3 Send a synthetic span to `localhost:4318` (for example with `telemetrygen` or a curl OTLP/JSON payload) and verify it appears as a trace in the Langfuse project; also confirm a deliberately wrong key produces an export error in collector logs, then restore it

## 4. agentgateway

- [x] 4.1 Write `config/agentgateway/config.yaml` for the pinned version: bind `:8080`, route to an Azure OpenAI AI backend (host, deployment, API version from env), backend auth with `AZURE_OPENAI_API_KEY`, OTLP tracing to `otel-collector:4317`, admin on `0.0.0.0:15000`; verify the container starts without config errors in `docker compose logs agentgateway`
- [x] 4.2 Add the `agentgateway` service (pinned image, config mount, Azure env from `.env`, ports 8080/15000); verify `curl http://localhost:8080/v1/chat/completions` with an OpenAI-format body and no Azure key returns a completion
- [x] 4.3 Verify an invalid Azure key yields a non-2xx response from the gateway, that `http://localhost:15000/ui` loads, and that a gateway span for the request reaches the collector (visible in the `debug` exporter output)

## 5. Makefile and lifecycle scripts

- [x] 5.1 Write `scripts/setup.ps1` (copy `.env.example` to `.env` only if absent, then list the values to fill in) and `make setup`; verify a second run leaves `.env` unchanged
- [x] 5.2 Write `scripts/wait-healthy.ps1` (fail with a "run make setup" hint when `.env` is missing; print Langfuse, gateway and admin URLs) and targets `up` (`compose up -d --wait`, 300 s timeout), `start`, `stop`, `restart`, `down`, `pull`, `ps`, `logs` (with optional `s=`), `urls`; verify `make up` from nothing reaches all-healthy and `make ps` lists all 8 services
- [x] 5.3 Write `scripts/clean.ps1` (prompt for `yes`, then `compose down -v`) and `make clean`; verify answering anything else leaves volumes intact (`docker volume ls`) and answering `yes` removes them
- [x] 5.4 Write `scripts/health.ps1` checking gateway (8080), admin UI (15000), collector (13133) and Langfuse (`/api/public/health` on 3000), reporting OK/FAIL each and exiting non-zero on any failure, plus `make health`; verify it exits 0 on a healthy stack and non-zero after `docker compose stop otel-collector`
- [x] 5.5 Add `make help` as the default target, generated from `## ` comments; verify bare `make` lists every target with its description
- [x] 5.6 Verify state persistence: create a trace, then `make stop` + `make start`, and `make down` + `make up`, and confirm the trace is still in Langfuse after each

## 6. Microsoft Agent Framework agent (.NET)

- [x] 6.1 Create `src/DemoAgent` (.NET 10 console) with pinned NuGet packages `Microsoft.Agents.AI`, `Microsoft.Agents.AI.OpenAI`, `OpenTelemetry`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Instrumentation.Http`; verify `dotnet build` succeeds
- [x] 6.2 Implement the agent: OpenAI-compatible chat client pointing to `AGW_BASE_URL` (default `http://localhost:8080/v1`) with a placeholder key and model `AGW_MODEL`, agent instructions, and a `get_current_time(city)` function tool; one-shot mode from args, interactive loop otherwise; verify `dotnet run -- "hello"` prints an answer with no Azure variables set
- [x] 6.3 Handle gateway-unreachable errors: print the endpoint and exit non-zero; verify by running with the gateway stopped
- [x] 6.4 Add OpenTelemetry: TracerProvider with `service.name=demo-agent`, MAF / Microsoft.Extensions.AI activity sources, HttpClient instrumentation, OTLP exporter to `OTEL_EXPORTER_OTLP_ENDPOINT` (default `http://localhost:4317`), MAF OpenTelemetry wrapper with sensitive data enabled, and provider disposal on exit; verify spans show in collector `debug` output
- [x] 6.5 Add `make agent` (with optional `p="..."`); verify `make agent p="What time is it in Chennai?"` prints an answer
- [x] 6.6 Add `src/DemoAgent/Dockerfile` (multi-stage, SDK build -> runtime) and an `agent` compose service under profile `agent`, using service-name endpoints, plus `make agent-docker`; verify `make agent-docker p="hello"` prints an answer and that `make up` does not start the agent

## 7. End-to-end verification

- [x] 7.1 From a clean state (`make clean`, `make setup`, fill `.env`, `make up`), run `make agent p="What time is it in Chennai?"` and verify within 60 s that Langfuse shows one trace with an agent root span, a generation carrying model, input, output and token usage, and a nested tool span
- [x] 7.2 Inspect whether the agentgateway span joins the agent's trace or forms a separate trace; record the finding (and pinned versions) in the README
- [x] 7.3 Verify `openspec validate agentgateway-langfuse-stack --strict` passes and `git status` shows no `.env` or secrets staged

## 8. Documentation

- [x] 8.1 Write `README.md`: architecture diagram, prerequisites (Docker Desktop, Make, PowerShell 7, .NET 10, Azure OpenAI deployment), quick start, Makefile command table, URLs and ports, troubleshooting (port conflicts, collector auth errors, slow first Langfuse boot, the tip to disable Docker Desktop Kubernetes to save RAM, the note that the kubectl context points to AKS); verify a reader can follow the quick start word for word from a clean clone

## Workflow follow-up

- Archive the change after the stack is reviewed: `openspec archive agentgateway-langfuse-stack`.
