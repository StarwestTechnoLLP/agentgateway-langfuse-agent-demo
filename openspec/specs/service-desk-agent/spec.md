# service-desk-agent Specification

## Purpose

An IT service desk triage agent for the demo. It resolves employee issues by planning, chaining and parallelising calls to service desk tools, talks to the LLM only through agentgateway, asks a human before taking any write action, and reports everything as OpenTelemetry traces.

## Requirements

### Requirement: Agent answers a prompt
The agent SHALL accept a user request as a command-line argument, or interactively when none is given, and print its answer.

#### Scenario: One-shot request
- **WHEN** the agent is run with a request argument while the stack is healthy
- **THEN** it prints its answer and exits with code 0

#### Scenario: Interactive session
- **WHEN** the agent is run without an argument
- **THEN** it reads requests from the console in a loop, keeping conversation context, until the user enters an empty line or `exit`

### Requirement: Agent identity
The agent SHALL identify itself as `service-desk-agent` in traces (service name and agent name) and as "Service Desk Agent" in its console banner. The name `demo-agent` SHALL NOT appear in agent output or telemetry.

#### Scenario: Trace identity
- **WHEN** a run's trace is opened in Langfuse
- **THEN** the root span is the request span named for `service-desk-agent`, it contains the agent invocation span(s) named for `service-desk-agent`, and the service name is `service-desk-agent`

### Requirement: LLM access only via the gateway
The agent SHALL send all LLM requests to the configured gateway endpoint and SHALL NOT require or read Azure OpenAI credentials.

#### Scenario: No Azure key in agent environment
- **WHEN** the agent runs with no Azure OpenAI key in its environment
- **THEN** it still completes requests through the gateway

#### Scenario: Gateway unavailable
- **WHEN** the gateway is not reachable
- **THEN** the agent prints an error naming the gateway endpoint and exits with a non-zero code

### Requirement: Service desk tool set
The agent SHALL expose these tools to the model: `find_employee`, `get_device`, `check_service_status`, `get_open_tickets`, `search_knowledge_base`, `create_ticket` and `get_current_time`. Each tool SHALL return structured results that the model can use as input to other tools.

#### Scenario: Tools available
- **WHEN** a request needs employee, device, service, ticket, knowledge base or time information
- **THEN** the agent can call the matching tool and use its result

### Requirement: Seeded service desk database
The tools SHALL read and write a local SQLite database file. On first run the agent SHALL create it from a versioned schema and seed script, so the documented demo prompts start from the same data without external services. The tools SHALL NOT use simulated data or artificial delays. Created tickets SHALL persist across runs until the database is reset.

#### Scenario: First run creates and seeds the database
- **WHEN** the agent starts and no database file exists
- **THEN** it creates the file with the documented employees, devices, services, incidents, knowledge base articles and seed ticket

#### Scenario: Tickets persist across runs
- **WHEN** a ticket is created and the agent is started again, on the host or in the container
- **THEN** `get_open_tickets` returns that ticket, and the agent references it instead of creating a duplicate

#### Scenario: Reset to seed
- **WHEN** `make db-reset` is run
- **THEN** the next agent run starts from the seed data again, and the next ticket id is `SD-1043`

### Requirement: Ambiguous and unknown lookups
`find_employee` SHALL return every employee matching a partial name. A lookup with no match SHALL return an explicit not-found result rather than an error. The agent SHALL resolve ambiguity from context in the request, or ask the user.

#### Scenario: Ambiguous name resolved from context
- **WHEN** the request mentions "Rahul" and the Pune office, and two employees named Rahul exist in different offices
- **THEN** the agent selects the Rahul based in Pune and continues

#### Scenario: Unknown employee
- **WHEN** the request names an employee who does not exist
- **THEN** the agent tells the user that no such employee was found and creates no ticket

### Requirement: Chained tool calls
The agent SHALL use the outputs of earlier tool calls as inputs to later ones within the same request, for example an employee's device identifier and office location.

#### Scenario: Employee to device chain
- **WHEN** the agent handles an issue reported for a named employee
- **THEN** the trace shows `find_employee` before `get_device`, called with that employee's device identifier

### Requirement: Parallel tool calls
The agent SHALL allow the model to request several independent tool calls in one turn and SHALL execute them concurrently.

#### Scenario: Fan-out after lookup
- **WHEN** the model requests the device, service status and open tickets in the same turn
- **THEN** those tool calls run concurrently, and their spans overlap in time within the trace

### Requirement: Outage-aware branching
When `check_service_status` reports an active outage affecting the employee's office, the agent SHALL report the existing incident (identifier and expected resolution) and SHALL NOT create a new ticket.

#### Scenario: Known outage
- **WHEN** an employee in Pune reports a VPN problem while a Pune VPN outage incident is active
- **THEN** the agent answers with that incident's identifier and expected resolution, and no `create_ticket` call occurs

#### Scenario: No outage
- **WHEN** an employee reports an Outlook crash and Outlook has no active outage
- **THEN** the agent investigates the device and knowledge base and proposes a new ticket

### Requirement: Urgency-based priority
When proposing a ticket, the agent SHALL set priority P2 if the request states a deadline within two hours of the current time, and P3 otherwise.

#### Scenario: Imminent client call
- **WHEN** the request says the employee has a client call in one hour
- **THEN** the proposed ticket has priority P2

### Requirement: Human approval for write actions
`create_ticket` SHALL require explicit human approval before it runs. The console SHALL show the proposed ticket (employee, summary, priority) and accept yes or no. A denied, or non-interactive, approval SHALL result in no ticket being created, and the agent SHALL say so.

#### Scenario: Approved ticket
- **WHEN** the user approves a proposed ticket
- **THEN** the ticket is created with a new identifier, and the agent reports that identifier

#### Scenario: Denied ticket
- **WHEN** the user denies a proposed ticket
- **THEN** no ticket is created, and the agent's answer says that no ticket was raised

#### Scenario: Non-interactive one-shot run
- **WHEN** an approval is requested during a one-shot run whose console input is redirected (not a terminal)
- **THEN** the approval is treated as denied without reading input or blocking

#### Scenario: Scripted interactive session
- **WHEN** an approval is requested during an interactive session whose input is redirected
- **THEN** the answer is read from the same input as the requests, and end of input counts as denied

### Requirement: Agent emits GenAI traces
The agent SHALL export OpenTelemetry traces over OTLP to a configurable collector endpoint, following the GenAI semantic conventions and including prompt and completion content. Each request SHALL produce one trace, including any approval round-trip, with child spans for every agent run, LLM call and tool execution.

#### Scenario: Multi-tool trace
- **WHEN** the agent handles the documented Outlook demo prompt
- **THEN** a single trace contains the request root span, the agent invocation span, multiple LLM generation spans, and one tool span per tool call, including `find_employee`, `get_device` and `search_knowledge_base`

#### Scenario: Approval stays in the same trace
- **WHEN** a ticket approval is answered and the agent continues
- **THEN** the follow-up agent run and the `create_ticket` span appear in the same trace as the original request

#### Scenario: Traces flushed on exit
- **WHEN** the agent exits normally after a one-shot request
- **THEN** all spans for that run are exported before the process terminates

### Requirement: Runs on host and in container
The agent SHALL run both from the host with the .NET SDK and as a container in the Compose stack, with endpoints set by configuration in each case.

#### Scenario: Host run
- **WHEN** the agent runs on the host with default configuration
- **THEN** it uses `http://localhost:8080/v1` for the gateway and `http://localhost:4317` for the collector

#### Scenario: Container run
- **WHEN** the agent runs as a container in the stack
- **THEN** it reaches the gateway and the collector by their service names
