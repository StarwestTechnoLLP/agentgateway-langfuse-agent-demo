# poc-agent Specification

## Purpose

A minimal conversational agent that exercises the gateway and the trace pipeline: it talks to the LLM only through agentgateway and reports its activity as OpenTelemetry traces.

## Requirements

### Requirement: Agent answers a prompt
The agent SHALL accept a user prompt (as a command-line argument, or interactively when none is given) and print the LLM's answer.

#### Scenario: One-shot prompt
- **WHEN** the agent is run with a prompt argument while the stack is healthy
- **THEN** it prints the model's answer and exits with code 0

#### Scenario: Interactive session
- **WHEN** the agent is run without a prompt argument
- **THEN** it reads prompts from the console in a loop until the user enters an empty line or `exit`

### Requirement: LLM access only via the gateway
The agent SHALL send all LLM requests to the gateway endpoint from its configuration and SHALL NOT require or read Azure OpenAI credentials.

#### Scenario: No Azure key in agent environment
- **WHEN** the agent runs with no Azure OpenAI key in its environment or configuration
- **THEN** it still completes prompts through the gateway

#### Scenario: Gateway unavailable
- **WHEN** the gateway is not reachable
- **THEN** the agent prints an error naming the gateway endpoint and exits with a non-zero code

### Requirement: Agent uses at least one tool
The agent SHALL expose at least one local function tool to the model, so traces include tool-call spans as well as LLM spans.

#### Scenario: Tool invocation is traced
- **WHEN** a prompt causes the model to call the agent's tool
- **THEN** the run's trace contains a span for the tool execution, nested under the agent run

### Requirement: Agent emits GenAI traces
The agent SHALL export OpenTelemetry traces over OTLP to a configurable collector endpoint, following the GenAI semantic conventions and including prompt and completion content.

#### Scenario: Run produces one trace
- **WHEN** the agent handles one prompt
- **THEN** a single trace is exported, with a root span for the agent run and child spans for each LLM call and tool call

#### Scenario: Traces flushed on exit
- **WHEN** the agent exits normally after a one-shot prompt
- **THEN** all spans for that run are exported before the process terminates

### Requirement: Runs on host and in container
The agent SHALL run both from the host with the .NET SDK and as a container in the Compose stack, with endpoints set by configuration in each case.

#### Scenario: Host run
- **WHEN** the agent runs on the host with default configuration
- **THEN** it uses `http://localhost:8080` for the gateway and `http://localhost:4317` for the collector

#### Scenario: Container run
- **WHEN** the agent runs as a container in the stack
- **THEN** it reaches the gateway and the collector by their service names
