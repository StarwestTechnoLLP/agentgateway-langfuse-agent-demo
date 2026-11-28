# llm-gateway Specification

## Purpose

Provides a single local, OpenAI-compatible LLM endpoint that forwards requests to Azure OpenAI, keeping provider credentials out of clients and making gateway activity observable.

## Requirements

### Requirement: OpenAI-compatible chat endpoint
The gateway SHALL expose an OpenAI-compatible chat completions endpoint on host port 8080 and forward each request to the configured Azure OpenAI deployment, returning the provider's response to the caller.

#### Scenario: Chat request is proxied to Azure OpenAI
- **WHEN** a client sends a valid OpenAI-format chat completion request to `http://localhost:8080`
- **THEN** the gateway returns a chat completion produced by the configured Azure OpenAI deployment

#### Scenario: Upstream failure is surfaced
- **WHEN** Azure OpenAI rejects a request (for example invalid key or unknown deployment)
- **THEN** the gateway returns a non-2xx response to the client instead of a successful completion

### Requirement: Provider credentials are held by the gateway
The Azure OpenAI API key SHALL be supplied only to the gateway, from the local `.env` file. Clients SHALL be able to call the gateway without possessing the Azure OpenAI key.

#### Scenario: Client without Azure key succeeds
- **WHEN** a client that has no Azure OpenAI key sends a chat request to the gateway
- **THEN** the request succeeds, using the credentials configured in the gateway

#### Scenario: Key is not committed
- **WHEN** the repository contents are inspected
- **THEN** no Azure OpenAI key appears in tracked files, and `.env` is git-ignored

### Requirement: Gateway emits traces
The gateway SHALL export a trace span for each proxied LLM request to the OpenTelemetry Collector over OTLP.

#### Scenario: Gateway span reaches the collector
- **WHEN** a chat request passes through the gateway
- **THEN** a span for that request is received by the collector

### Requirement: Gateway admin UI is reachable locally
The gateway's admin UI SHALL be reachable on host port 15000 for inspecting configuration.

#### Scenario: Admin UI loads
- **WHEN** the stack is running and a browser opens `http://localhost:15000/ui`
- **THEN** the gateway admin UI is displayed
