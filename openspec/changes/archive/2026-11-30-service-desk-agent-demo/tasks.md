# Tasks

## 1. Rename DemoAgent to ServiceDeskAgent

- [x] 1.1 `git mv src/DemoAgent src/ServiceDeskAgent` and rename `DemoAgent.csproj` to `ServiceDeskAgent.csproj`; verify `dotnet build src/ServiceDeskAgent` succeeds and `git status` shows renames, not delete+add
- [x] 1.2 Update the Dockerfile entrypoint to `ServiceDeskAgent.dll`, the Makefile (`AGENT := src/ServiceDeskAgent`), and the compose `agent` service (build context `./src/ServiceDeskAgent`, image `agentgateway-langfuse/service-desk-agent:local`); verify `docker compose --env-file .env config --quiet` passes and `make agent-build` succeeds
- [x] 1.3 Change the agent name and `service.name` to `service-desk-agent`, the telemetry source to `ServiceDeskAgent`, and the banner to "Service Desk Agent"; verify that a grep for `(?i)demo-?agent` outside `openspec/` returns no hits

## 2. Restructure the C# project

- [x] 2.1 Extract `AgentSettings.cs` (record + `FromEnvironment()`) and `Telemetry.cs` (`CreateTracerProvider`) with no comments inside fluent chains; verify the build passes
- [x] 2.2 Create `ServiceDeskAgentFactory.cs` holding the agent definition (`ChatClient` → `AsAIAgent(ChatClientAgentOptions)` → `UseOpenTelemetry` → `Build`), with instructions as a constant and rationale only in `///` docs; verify the build passes and a review of every `.cs` file finds no `//` comment lines inside a fluent chain
- [x] 2.3 Create `ConsoleSession.cs` (one-shot and interactive modes over a session, gateway error reporting) and reduce `Program.cs` to composition only; verify `make agent p="hello"` answers and the gateway-down case still prints the endpoint and exits 1

## 3. Demo data and tools

- [x] 3.1 Add the SQLite data layer (`Data/schema.sql`, `Data/seed.sql`, `ServiceDeskDatabase.cs`, `Records.cs`) seeded with the employees, devices, services/incidents, KB articles and open tickets from design D5, ticket IDs starting at SD-1043, `make db-reset`, and `data/` git-ignored; verify the build passes, a fresh run creates and seeds `data/servicedesk.db`, and a ticket created in one run is returned in the next (host and container)
- [x] 3.2 Add `Tools/EmployeeDirectoryTools.cs` (`find_employee` returning all partial matches or an empty result, `get_device`) and `Tools/ServiceStatusTools.cs` (`check_service_status` by service and office); verify with a direct `dotnet run` prompt that "find all employees named Rahul" lists both, with their offices
- [x] 3.3 Add `Tools/TicketingTools.cs` (`get_open_tickets`, `create_ticket` wrapped in `ApprovalRequiredAIFunction`), `Tools/KnowledgeBaseTools.cs` (`search_knowledge_base`), and move `get_current_time` to `Tools/TimeTools.cs`; register all seven tools with snake_case names, `AllowMultipleToolCalls` and concurrent invocation; verify the build passes
- [x] 3.4 Write the triage policy instructions (design D6); verify that the prompt "Who is Zara Khan?" yields a not-found answer with no `create_ticket` call

## 4. Human approval flow

- [x] 4.1 Implement the approval loop in `ConsoleSession` (detect `ToolApprovalRequestContent`, print the proposed ticket, read y/N, send `CreateResponse`, auto-deny when input is redirected); verify that piping `y` into the interactive Outlook prompt creates `SD-1043` and that piping `n` yields "no ticket raised"
- [x] 4.2 Verify that a one-shot run with redirected input (`echo | make agent p="<Outlook prompt>"`) completes without hanging and reports that no ticket was raised

## 5. Demo verification

- [x] 5.1 Run demo prompt 1 (Priya, Outlook, client call in an hour) and approve; verify in Langfuse within 60 s: one trace, root `handle_request service-desk-agent` containing `invoke_agent service-desk-agent`, tool spans including `find_employee`, `get_device`, `check_service_status`, `search_knowledge_base`, `get_current_time` and `create_ticket`, a P2 ticket, and KB-112 cited
- [x] 5.2 Run demo prompt 2 (Rahul, Pune, VPN); verify the answer cites INC-4471 with its ETA, the trace has `find_employee` returning two matches, and there is no `create_ticket` span
- [x] 5.3 Check whether the trace for prompt 1 shows overlapping (concurrent) tool spans; if the model serialised them, rerun once and record the observed behaviour in the README
- [x] 5.4 Run `make agent-docker p="<prompt 2>"`; verify the containerised agent answers with INC-4471 and its trace appears with `service.name=service-desk-agent`
- [x] 5.5 Confirm Azure's content filter does not blank either demo answer; if it does, adjust the demo data (design risk) and rerun 5.1 and 5.2

## 6. Documentation

- [x] 6.1 Update the README: agent name, new `src/ServiceDeskAgent/` layout, the tool list, both demo prompts with their expected tool paths and an ASCII trace sketch, the approval prompt behaviour, and the no-comments-in-fluent-code convention; verify the documented commands run as written
- [x] 6.2 Verify `openspec validate service-desk-agent-demo --strict` passes and `git status` shows no `.env` or secrets staged

## Workflow follow-up

- Archive the change after the demo is reviewed: `openspec archive service-desk-agent-demo` (this retires the `demo-agent` main spec and adds `service-desk-agent`).
