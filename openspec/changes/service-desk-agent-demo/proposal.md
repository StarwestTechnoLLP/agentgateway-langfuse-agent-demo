# Proposal

## Why

The current demo agent (`PocAgent`) has a single tool and makes one call. It shows that tracing works, but not that an agent can plan, chain, parallelise and branch across tools, which is what the audience needs to see. Its name and its 160-line single-file `Program.cs` also look unprofessional on screen. An IT service desk triage scenario gives the demo a realistic enterprise story with visibly different tool paths per prompt, all traced in Langfuse.

## What Changes

- **BREAKING (demo-facing):** Rename the agent from `PocAgent` / `poc-agent` to **`ServiceDeskAgent` / `service-desk-agent`** everywhere it is visible: project folder, csproj, namespace, Docker image, telemetry `service.name`, agent name, telemetry source, console banner, Makefile and README.
- Replace the single time tool with a **service desk tool set** backed by a local **SQLite database** (created from a schema and seed script on first run; tickets persist; FTS5 full-text knowledge base search):
  `find_employee`, `get_device`, `check_service_status`, `get_open_tickets`, `search_knowledge_base`, `create_ticket` (requires human approval), and `get_current_time` (kept, used for urgency).
- Enable **dynamic multi-tool behaviour**: chained calls (one tool's output feeds the next), parallel calls within one model turn, branching on tool results (for example, an active outage means no new ticket), recovery from ambiguous or not-found lookups, and a **human approval gate** before any write action.
- Restructure the C# project for on-screen readability: a dedicated agent definition file, one file per tool area, separate settings and telemetry files, and a small `Program.cs`. Fluent chains have **no comments inside them**. Explanations live in XML doc comments or the README.
- Document two demo prompts in the README that take different tool paths, and what each trace looks like in Langfuse.

## Capabilities

### New Capabilities

- `service-desk-agent`: the demo agent's behaviour: gateway-only LLM access, the service desk tool set and its mock data, dynamic multi-tool calling, the approval gate for write actions, GenAI tracing, and host/container execution.

### Modified Capabilities

- `poc-agent`: retired. All of its requirements are removed and carried forward, generalised, into `service-desk-agent`.

## Impact

- **Code:** `src/PocAgent/` is replaced by `src/ServiceDeskAgent/` (new files: agent definition, settings, telemetry, tools, SQLite schema/seed and data access). New package: `Microsoft.Data.Sqlite`.
- **Build/run:** `Makefile` (`AGENT` path, new `db-reset` target), `docker-compose.yml` (`agent` service build context, image name, `./data` mount), `.gitignore` (`data/`), README.
- **Observability:** Langfuse traces show `service.name=service-desk-agent` and `invoke_agent service-desk-agent`, with several `execute_tool` spans per run. Existing traces keep the old name.
- **Specs:** new `openspec/specs/service-desk-agent/`. `openspec/specs/poc-agent/` is removed at archive time.
- **Out of scope:** the other "POC" names (`poc-model`, the Langfuse org `POC Org` and project `agentgateway-poc`, the Compose project name `agw-poc`). Renaming them requires re-provisioning Langfuse or recreating volumes, so it is left for a separate change.
