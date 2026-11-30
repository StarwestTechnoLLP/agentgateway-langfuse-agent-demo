# Proposal

## Why

We want to evaluate agentgateway as the single egress point for LLM traffic, with full agent observability in Langfuse via OpenTelemetry, before committing to it on AKS. A self-contained local stack lets us prove the end-to-end path (agent -> gateway -> Azure OpenAI, traces -> collector -> Langfuse) quickly and repeatably, without touching shared clusters.

## What Changes

- Add a Docker Compose stack that runs every infrastructure component locally:
  - **agentgateway**, exposing an OpenAI-compatible endpoint that routes to an Azure OpenAI deployment and holds the Azure credentials.
  - **OpenTelemetry Collector** (contrib distribution), receiving OTLP from the agent and the gateway and exporting traces to Langfuse.
  - **Langfuse v4** self-hosted (web, worker, Postgres, ClickHouse, Redis, MinIO), with an org, project, user and API keys provisioned automatically on first start.
- Add a **.NET (C#) agent built on Microsoft Agent Framework** that calls the LLM only through agentgateway and emits OpenTelemetry traces (GenAI semantic conventions) to the collector. It runs on the host by default and optionally as a container in the stack.
- Add a **Makefile** for quick lifecycle control: first-time setup, start, stop (keeping state), tear down, full reset, status, logs, health check and running the agent.
- Add a `.env.example` documenting every required setting (Azure OpenAI endpoint/deployment/key, Langfuse bootstrap keys, pinned image versions). Real secrets live only in an untracked `.env`.

## Capabilities

### New Capabilities

- `llm-gateway`: agentgateway routing of OpenAI-compatible chat requests to Azure OpenAI, credential isolation from clients, and gateway trace emission.
- `trace-pipeline`: collection of OTLP traces from agent and gateway, and their delivery into a Langfuse project.
- `demo-agent`: the Microsoft Agent Framework agent's behavior: gateway-only LLM access and GenAI trace instrumentation.
- `local-stack-lifecycle`: the Docker Compose topology and the Makefile commands that set up, start, stop, inspect and reset the local stack.

### Modified Capabilities

None. This is a greenfield repository with no existing specs.

## Impact

- **New files**: `docker-compose.yml`, `.env.example`, `Makefile`, gateway and collector config under `config/`, the agent project under `src/`, helper scripts under `scripts/`, `.gitignore`.
- **External dependencies**: container images for agentgateway, otel-collector-contrib, Langfuse web/worker, Postgres, ClickHouse, Redis and MinIO; NuGet packages for Microsoft Agent Framework and the OpenTelemetry .NET SDK; an Azure OpenAI deployment and key.
- **Local resources**: about 4 to 6 GB RAM for the stack. It competes with the Kubernetes cluster (with ArgoCD) currently enabled in Docker Desktop.
- **Host ports**: 3000 (Langfuse UI), 8080 (agentgateway LLM listener), 15000 (agentgateway admin UI), 4317/4318 (collector OTLP), 13133 (collector health), 9090 (MinIO S3 API).
- **No impact** on the AKS clusters in the kubeconfig. Nothing in this change uses kubectl.
