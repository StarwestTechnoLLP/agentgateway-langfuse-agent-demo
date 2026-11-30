# Design

## Context

- See proposal.md for motivation. Requirements are in `specs/service-desk-agent/spec.md`.
- Today `src/DemoAgent/Program.cs` is one 160-line top-level file: env config, TracerProvider, `ChatClient` → `AsAIAgent` → `UseOpenTelemetry`, run loop, error handling, and a `TimeTools` class. Its fluent chains contain inline comments.
- Stack is unchanged: MAF `Microsoft.Agents.AI(.OpenAI)` 1.28.0, OpenTelemetry .NET 1.21.0, .NET 10. LLM via agentgateway (`chat-model` → Azure deployment `gpt-5.4`, which supports parallel tool calls). During implementation the deployment was switched from `gpt-5.4-mini`, whose guardrail blocks every person's name (see Risks).
- APIs verified in the 1.28.0 / MEAI 10.11.0 packages: `ChatClientAgentOptions.AllowConcurrentInvocation`, `ChatOptions.AllowMultipleToolCalls`, `FunctionInvokingChatClient.MaximumIterationsPerRequest`, `ApprovalRequiredAIFunction(AIFunction)`, and `ToolApprovalRequestContent.CreateResponse(bool, string)`. Approval requests surface as `ToolApprovalRequestContent` items in `AgentResponse.Messages[*].Contents`.

## Goals / Non-Goals

**Goals:**
- Code that reads well on a projector: the agent definition fits on one screen, and each tool area is its own short file.
- Two scripted prompts that produce visibly different Langfuse trace shapes.
- No new infrastructure, keys or external APIs. The only new dependency is a local SQLite file.

**Non-Goals:**
- Real ITSM integration (ServiceNow, Jira). The tool signatures are shaped so a real backend could replace the SQLite database later.
- Renaming the other early names (the gateway model alias, the Langfuse org and project, the Compose project name).
- Streaming output.

## Decisions

### D1. Name: `ServiceDeskAgent` / `service-desk-agent`
- Folder, csproj and root namespace: `ServiceDeskAgent`.
- Agent name, OpenTelemetry `service.name` and Docker image: `service-desk-agent` (image `agentgateway-langfuse/service-desk-agent:local`).
- Telemetry `ActivitySource`: `ServiceDeskAgent`.
- Console banner: "Service Desk Agent".

The agent is named for the scenario, so the Langfuse trace (`invoke_agent service-desk-agent` → `execute_tool find_employee` …) tells the story. *Alternative:* the generic `AssistantAgent`. Rejected because it says nothing during the demo.

### D2. Project layout

```
src/ServiceDeskAgent/
  ServiceDeskAgent.csproj
  Program.cs                 settings -> database -> telemetry -> agent -> console session
  ServiceDeskAgentFactory.cs THE demo file: builds the AIAgent (fluent chain, no inline comments)
  AgentSettings.cs           record: GatewayUrl, Model, OtlpEndpoint, DatabasePath; FromEnvironment()
  Telemetry.cs               CreateTracerProvider(settings)
  ConsoleSession.cs          one-shot / interactive loop, approval prompt, error reporting
  Tools/
    EmployeeDirectoryTools.cs  find_employee, get_device
    ServiceStatusTools.cs      check_service_status
    TicketingTools.cs          get_open_tickets, create_ticket
    KnowledgeBaseTools.cs      search_knowledge_base
    TimeTools.cs               get_current_time
  Data/
    schema.sql                 tables + FTS5 knowledge base (embedded resource)
    seed.sql                   employees, devices, services, incidents, KB articles, seed ticket
    ServiceDeskDatabase.cs     create-and-seed on first run; QueryAsync / ScalarAsync helpers
    Records.cs                 Employee, Device, Ticket
  Dockerfile, .dockerignore
data/servicedesk.db          the database file (git-ignored; SERVICEDESK_DB overrides; make db-reset deletes it)
```

**Data store: SQLite** (decided during implementation, replacing in-process records). The user asked for a real working backend with no simulation. SQLite, via `Microsoft.Data.Sqlite`, needs no extra service and lives in the project folder:
- The schema and seed are versioned SQL, embedded in the assembly, and applied in one transaction when the `employees` table is missing.
- Tickets use `INTEGER PRIMARY KEY AUTOINCREMENT`. The seed sets the sequence to 1042, so the first new ticket is `SD-1043`. Inserts use `RETURNING`.
- Knowledge base search is FTS5 with the porter tokenizer, ranked by BM25.
- The host and the container share one file: `./data` is mounted at `/app/data`. The default rollback journal is used instead of WAL, because WAL is unreliable on Docker Desktop bind mounts.
- Queries run through `Task.Run`. Microsoft.Data.Sqlite's async methods do blocking I/O, so this is what lets concurrent tool calls run in parallel.

Rationale: the audience opens `ServiceDeskAgentFactory.cs` and one tool file, and sees everything that matters. Plumbing (settings, telemetry, console) stays out of view.

### D3. Agent definition, the on-screen file

The shape (illustrative; final code follows the same structure):

```csharp
public static class ServiceDeskAgentFactory
{
    public const string Name = "service-desk-agent";
    public const string TelemetrySource = "ServiceDeskAgent";

    /// <summary>
    /// IT service desk agent. LLM calls go through agentgateway; runs are traced with
    /// OpenTelemetry (prompts and completions included); create_ticket needs human approval.
    /// </summary>
    public static AIAgent Create(AgentSettings settings) =>
        new ChatClient(settings.Model, new ApiKeyCredential("gateway-managed"), ClientOptions(settings))
            .AsAIAgent(new ChatClientAgentOptions
            {
                Name = Name,
                ChatOptions = new ChatOptions
                {
                    Instructions = Instructions,
                    Tools = Tools(),
                    AllowMultipleToolCalls = true,
                },
                AllowConcurrentInvocation = true,
            })
            .AsBuilder()
            .UseOpenTelemetry(TelemetrySource, otel => otel.EnableSensitiveData = true)
            .Build();
}
```

- **No comments inside fluent chains.** Rationale goes in `///` XML docs above members, or in the README. This applies to every file (`Telemetry.cs` too).
- `Tools()` returns the `AIFunction` list. `create_ticket` is wrapped in `new ApprovalRequiredAIFunction(...)`.
- The exact `ChatClientAgentOptions` property placement (for example `Instructions`, and whether `AllowConcurrentInvocation` lives on the agent options or the function-invoking client) is confirmed against the 1.28.0 XML docs during implementation. Behaviour, not shape, is what the spec requires.
- Retry policy stays `ClientRetryPolicy(maxRetries: 1)`, inside `ClientOptions(settings)`.

### D4. Tools: static methods with descriptions, structured records out
- Each tool is a static method with `[Description]` on the method and its parameters, registered with `AIFunctionFactory.Create(method, name: "snake_case_name")`. Snake-case names read naturally in traces and match the spec.
- Each tool returns small `record` types (for example `EmployeeMatch(Id, Name, Office, DeviceId, Email)`), which MEAI serialises to JSON for the model. Not-found cases return an empty list or an explicit `Found=false` result, never an exception, so the model can recover (spec: ambiguous and unknown lookups).
- `create_ticket(employeeId, summary, priority, knowledgeBaseArticleId?)` returns a `Ticket(Id, Status, ...)`. IDs come from an incrementing counter starting at `SD-1043`. The counter is thread-safe, because tools can run concurrently.

### D5. Seed data, chosen so the two prompts branch

| Kind | Records (deterministic) |
|---|---|
| Employees | Priya Sharma (Chennai, LT-2291), Rahul Mehta (**Pune**, LT-3307), Rahul Verma (Bengaluru, LT-1180), Anita Rao (Chennai, LT-2040) |
| Devices | LT-2291: Windows 11, Office build 60 days behind, last patched 60 days ago; others current |
| Services | Outlook: operational (all offices). VPN: **outage in Pune**, INC-4471, ETA 30 min; operational elsewhere. Teams: operational |
| KB | KB-112 "Outlook crashes on start: run Office Quick Repair, start in safe mode, disable add-ins". KB-205 "VPN connection fails: reconnect, re-authenticate" |
| Open tickets | Priya: none. Rahul Mehta: none. Anita: SD-1031 (printer) |

Demo prompts (documented in the README):
1. *"Priya Sharma says Outlook keeps crashing on her laptop and she has a client call in an hour. Please help."*
   Expected path: `find_employee` → [`get_device`, `check_service_status`, `get_open_tickets`] in parallel → `search_knowledge_base` → `get_current_time` → `create_ticket` (approval, P2).
2. *"Rahul from the Pune office can't connect to VPN."*
   Expected path: `find_employee("Rahul")` returns 2 matches and the agent picks the Pune one → [`check_service_status(VPN)`, `get_open_tickets`] → known outage INC-4471 → answer with no `create_ticket`.

The model decides the actual order. The data and instructions make these paths the natural ones, and the spec requires the observable outcome (outage → no ticket, deadline → P2), not an exact sequence.

### D6. Instructions encode the policy, tools encode the facts
The system instructions state the triage policy briefly:
- Look up the employee first, and resolve ambiguity from context or ask.
- Check service status before diagnosing the device.
- Never open a ticket during a known outage; give the incident and ETA instead.
- Priority is P2 if a deadline is within 2 hours (use `get_current_time`), otherwise P3.
- Always include the relevant KB article.
- Prefer requesting independent lookups together.

The instructions live as a `const string` in the factory. Policy lives in the prompt so it is visible and editable in the demo. *Alternative:* hard-code the policy in tools. Rejected because it would hide the agent's reasoning.

### D7. Approval flow (console)
`ConsoleSession` runs `RunAsync(request, session)`. It then loops while the response contains `ToolApprovalRequestContent`:
1. Print the proposed call, for example `Approve create_ticket for Priya Sharma: "Outlook crashes on start" P2? [y/N]`.
2. Read y/n. In a one-shot run with `Console.IsInputRedirected`, treat it as **no** without reading (nobody can answer). In an interactive session, read the answer from the same input as the requests, so scripted sessions (prompt line, then `y`, piped into `dotnet run`) work; end of input counts as **no**.
3. Send a user `ChatMessage` with `request.CreateResponse(approved, reason)` via `RunAsync(message, session)`.

A session is always used, in one-shot mode too, so the approval round-trip keeps context. A denied approval makes the model answer that no ticket was raised (spec). The approval is visible in the Langfuse trace as a second LLM turn.

### D8. Telemetry unchanged in substance
Same TracerProvider wiring, moved to `Telemetry.cs`, with `service.name=service-desk-agent` and source `ServiceDeskAgent`. MAF already emits a tool span per tool call (Langfuse shows it as a TOOL observation named after the tool). Concurrent tools appear as overlapping sibling spans.

Found during implementation:
- **One trace per request.** The approval follow-up is a second `RunAsync`, which would otherwise start a second trace. `ConsoleSession` wraps each request in a `handle_request service-desk-agent` span from the `ServiceDeskAgent` source, with the request and final answer as `langfuse.observation.input`/`output`. Both agent runs and the `create_ticket` span nest under it.
- **Parallel execution, observed.** The model requests 4–5 lookups in one turn. With the SQLite-backed tools they start within about 2 ms of each other and overlap, each taking 1–7 ms. A simulated delay was tried earlier and removed at the user's request: the demo contains no simulation.

### D9. Rename blast radius

| File | Change |
|---|---|
| `src/DemoAgent/**` | `git mv` to `src/ServiceDeskAgent/`, then restructure (D2) |
| `Makefile` | `AGENT := src/ServiceDeskAgent` |
| `docker-compose.yml` | `agent` build context `./src/ServiceDeskAgent`, image `agentgateway-langfuse/service-desk-agent:local` |
| `README.md` | name, layout, demo prompts, what the traces look like |
| `.dockerignore` / `Dockerfile` | `ServiceDeskAgent.dll` entrypoint, csproj name |

`git mv` keeps file history. The archived change is history and is not edited.

## Risks / Trade-offs

- [The model calls tools sequentially even when it could parallelise, so the "fan-out" moment is weak] → `AllowMultipleToolCalls` plus an instruction to batch independent lookups. If a run still serialises, the trace still shows chaining and branching. The spec requires that concurrency is *possible and executed when requested*, not that the model always chooses it.
- [Non-deterministic LLM paths make the live demo vary] → Deterministic data and explicit policy narrow the paths. Rehearse both prompts. The outcome-level spec scenarios (outage → no ticket, P2) are what we verify.
- [Azure's PII content filter blanks answers that contain names or addresses (seen earlier with "gateway ok")] → Use fictional names and office cities, not street addresses, and keep emails out of model-visible text if the filter triggers. Check during implementation, and adjust the demo data or the deployment's filter if needed. **Outcome:** the `gpt-5.4-mini` deployment's guardrail blocks the Name Protection category on prompt, tool calls and completion, so every name, even a username, was rejected with HTTP 400. The deployment was switched to `gpt-5.4`, whose guardrail only annotates names. Both demo prompts pass there.
- [The approval prompt blocks automated runs] → Redirected input auto-denies (D7). Verification scripts use piped "y"/"n" through the interactive path.
- [Concurrent tools writing shared state] → Only `create_ticket` writes, as a single `INSERT ... RETURNING` in SQLite (serialised by SQLite's file lock, 10 s busy timeout). Reads run in parallel on separate connections.
- [Old `demo-agent` traces stay in Langfuse under the old name] → Acceptable. `make clean` gives a fresh demo instance.

## Migration Plan

1. `git mv src/DemoAgent src/ServiceDeskAgent`, rename the csproj, and update the Makefile, compose and README.
2. Restructure into the D2 files with behaviour unchanged. Verify `make agent` still answers.
3. Add the tools and data, then the approval flow. Verify both demo prompts.

Rollback: revert the commit and delete `data/`. There's no data migration. Optionally run `make clean` before the demo for an uncluttered Langfuse.
