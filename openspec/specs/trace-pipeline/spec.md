# trace-pipeline Specification

## Purpose

Delivers OpenTelemetry traces from the agent and the gateway into a self-hosted Langfuse project through a single collector, so LLM interactions can be inspected end to end.

## Requirements

### Requirement: Collector accepts OTLP
The OpenTelemetry Collector SHALL accept OTLP traces over gRPC on host port 4317 and over HTTP on host port 4318, and SHALL be reachable at the same ports by service name from other containers in the stack.

#### Scenario: Host process sends OTLP
- **WHEN** a process on the host exports spans to `http://localhost:4317`
- **THEN** the collector accepts them without error

#### Scenario: Container sends OTLP
- **WHEN** a container in the stack exports spans to the collector by service name
- **THEN** the collector accepts them without error

### Requirement: Traces are delivered to Langfuse
The collector SHALL export every received trace to the Langfuse OTLP ingestion endpoint, authenticated with the project's public and secret keys from `.env`.

#### Scenario: Agent run appears in Langfuse
- **WHEN** the agent completes a run while the stack is healthy
- **THEN** a trace for that run is visible in the provisioned Langfuse project within 60 seconds

#### Scenario: Invalid Langfuse keys
- **WHEN** the collector is configured with Langfuse keys that do not match the project
- **THEN** the export failure is visible in the collector logs

### Requirement: LLM calls render as generations
Traces in Langfuse SHALL show the agent's LLM calls as generations, with model name, input, output and token usage.

#### Scenario: Generation details visible
- **WHEN** a trace from an agent run is opened in Langfuse
- **THEN** the LLM call shows the model name, the prompt messages, the completion and the token counts

### Requirement: Langfuse is provisioned without manual setup
On first start, Langfuse SHALL create an organization, a project with the API keys from `.env`, and an admin user, with no manual steps in the UI.

#### Scenario: First start on empty volumes
- **WHEN** the stack starts for the first time with no existing data
- **THEN** a user can log in at `http://localhost:3000` with the credentials from `.env` and see the provisioned project

### Requirement: Collector health is observable
The collector SHALL expose a health endpoint on host port 13133.

#### Scenario: Health check
- **WHEN** `http://localhost:13133` is requested while the collector is running
- **THEN** it returns a successful status
