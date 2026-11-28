# local-stack-lifecycle Specification

## Purpose

Lets a developer bring the whole POC stack up, pause it, inspect it and reset it with short, memorable `make` commands on a Windows machine running Docker Desktop.

## Requirements

### Requirement: Single Compose stack
All infrastructure components (gateway, collector and every Langfuse dependency) SHALL be defined in one Docker Compose project with a fixed project name, so that one command manages them together.

#### Scenario: All services listed
- **WHEN** `make ps` is run after `make up`
- **THEN** the gateway, collector, Langfuse web, Langfuse worker, Postgres, ClickHouse, Redis and MinIO are all listed as running

### Requirement: Pinned image versions
Every container image SHALL use an explicit version tag, set in configuration, and never `latest`.

#### Scenario: No floating tags
- **WHEN** the resolved Compose configuration is inspected
- **THEN** every image reference carries an explicit, non-`latest` tag

### Requirement: First-time setup
`make setup` SHALL create `.env` from `.env.example` when `.env` does not exist, and SHALL NOT overwrite an existing `.env`.

#### Scenario: Fresh clone
- **WHEN** `make setup` runs and no `.env` exists
- **THEN** `.env` is created from `.env.example` and the user is told which values to fill in

#### Scenario: Existing env preserved
- **WHEN** `make setup` runs and `.env` already exists
- **THEN** `.env` is left unchanged

### Requirement: Start the stack
`make up` SHALL start every service in the background and wait until they report healthy, then print the local URLs. It SHALL fail with a clear message when `.env` is missing.

#### Scenario: Start from nothing
- **WHEN** `make up` is run with a valid `.env`
- **THEN** all services start, become healthy, and the Langfuse, gateway and admin UI URLs are printed

#### Scenario: Missing env
- **WHEN** `make up` is run without a `.env` file
- **THEN** it exits non-zero and tells the user to run `make setup`

### Requirement: Stop and resume without losing state
`make stop` SHALL stop the containers without removing them or their data, and `make start` SHALL resume them.

#### Scenario: Pause and resume
- **WHEN** `make stop` is followed later by `make start`
- **THEN** the stack resumes with all previously recorded Langfuse traces still present

### Requirement: Tear down and reset
`make down` SHALL remove the containers and network but keep data volumes. `make clean` SHALL also remove the data volumes, and only after explicit confirmation.

#### Scenario: Down keeps data
- **WHEN** `make down` is followed by `make up`
- **THEN** previously recorded Langfuse traces are still present

#### Scenario: Clean requires confirmation
- **WHEN** `make clean` is run and the user does not confirm
- **THEN** no volumes are removed

#### Scenario: Clean wipes data
- **WHEN** `make clean` is run and the user confirms
- **THEN** all stack volumes are removed, and the next `make up` starts with empty data

### Requirement: Inspect the stack
The Makefile SHALL provide `make ps` for service status, `make logs` for following all logs, `make logs s=<service>` for following one service, and `make health` for checking that the gateway, collector and Langfuse respond.

#### Scenario: Health check of a healthy stack
- **WHEN** `make health` is run while every service is up
- **THEN** it reports each endpoint as OK and exits with code 0

#### Scenario: Health check with a failed service
- **WHEN** `make health` is run while one of the checked services is down
- **THEN** it reports that service as failing and exits non-zero

### Requirement: Run the agent from make
`make agent` SHALL run the agent on the host against the running stack, passing an optional prompt via `p="..."`. `make agent-docker` SHALL run it as a container in the stack.

#### Scenario: One-shot run via make
- **WHEN** `make agent p="What time is it in Chennai?"` is run with the stack up
- **THEN** the agent's answer is printed and a matching trace appears in Langfuse

### Requirement: Self-documenting commands
`make help` SHALL list every target with a one-line description, and it SHALL be the default target.

#### Scenario: Bare make
- **WHEN** `make` is run with no target
- **THEN** the list of targets and their descriptions is printed

### Requirement: Works on Windows
Every Makefile target SHALL run on Windows 11 with Docker Desktop, GNU Make and PowerShell 7, without needing WSL.

#### Scenario: Windows host
- **WHEN** any documented target is run from a PowerShell terminal on Windows 11
- **THEN** it behaves as specified
