# agentgateway + OpenTelemetry Collector + Langfuse
#
# Runs on Windows (GNU Make + PowerShell 7 + Docker Desktop) and on Linux/macOS with pwsh.
# Recipes only call docker / dotnet / pwsh so they behave the same under sh or cmd.

.DEFAULT_GOAL := help

COMPOSE := docker compose --env-file .env
# GNU Make on Windows cannot start pwsh through a bare PATH lookup when PowerShell 7 comes
# from the Microsoft Store (pwsh.exe is a 0-byte app execution alias), so resolve a full path.
ifeq ($(OS),Windows_NT)
PWSH_BIN := $(or $(wildcard $(subst \,/,$(ProgramFiles))/PowerShell/7/pwsh.exe),$(wildcard $(subst \,/,$(LOCALAPPDATA))/Microsoft/WindowsApps/pwsh.exe),pwsh)
else
PWSH_BIN := pwsh
endif
PWSH    := "$(PWSH_BIN)" -NoProfile -ExecutionPolicy Bypass -File
AGENT   := src/ServiceDeskAgent

# Pull in .env as make variables (NOT exported). Only the `agent` target exports what the
# host-side agent needs, so the Azure key stays out of its environment and docker/dotnet
# CLIs elsewhere don't pick up OTEL_* variables and start emitting their own traces.
-include .env
agent: export AGW_MODEL := $(or $(AGW_MODEL),chat-model)
agent: export AGW_BASE_URL := http://localhost:$(or $(AGW_PORT),8080)/v1
agent: export OTEL_EXPORTER_OTLP_ENDPOINT := http://localhost:$(or $(OTLP_GRPC_PORT),4317)
# The .NET CLI also honours OTEL_EXPORTER_OTLP_ENDPOINT; keep its own spans out of Langfuse.
agent agent-build: export DOTNET_CLI_TELEMETRY_OPTOUT := 1

# Optional prompt for the agent targets: make agent p="your question"
PROMPT_ARG := $(if $(p),"$(p)",)

.PHONY: help setup up start stop restart down clean ps logs health pull urls agent agent-build agent-docker db-reset

help: ## Show this list of targets (default)
	@$(PWSH) scripts/help.ps1

setup: ## Create .env from .env.example with generated secrets (never overwrites)
	@$(PWSH) scripts/setup.ps1

up: ## Start every service, wait until healthy, print URLs
	@$(PWSH) scripts/up.ps1

start: ## Resume stopped containers (keeps all data)
	$(COMPOSE) start

stop: ## Stop containers without removing them (keeps all data)
	$(COMPOSE) stop

restart: ## Restart all running services
	$(COMPOSE) restart

down: ## Remove containers and network, keep data volumes
	$(COMPOSE) --profile agent down --remove-orphans

clean: ## Remove containers AND all data volumes (asks for confirmation)
	@$(PWSH) scripts/clean.ps1

ps: ## Show service status
	$(COMPOSE) ps

logs: ## Follow logs of all services, or one with s=<service>
	$(COMPOSE) logs -f --tail=100 $(s)

health: ## Check that gateway, admin UI, collector and Langfuse respond
	@$(PWSH) scripts/health.ps1

pull: ## Pull the pinned images
	$(COMPOSE) pull

urls: ## Print the local URLs
	@$(PWSH) scripts/urls.ps1

agent: ## Run the agent on the host; optional p="prompt" (interactive without it)
	dotnet run --project $(AGENT) -- $(PROMPT_ARG)

agent-build: ## Build the agent on the host
	dotnet build $(AGENT)

agent-docker: ## Run the agent as a container in the stack; optional p="prompt"
	$(COMPOSE) --profile agent run --rm --build agent $(PROMPT_ARG)

db-reset: ## Delete the service desk SQLite database; the next agent run re-creates it from the seed
	"$(PWSH_BIN)" -NoProfile -Command "Remove-Item -Force -ErrorAction SilentlyContinue data/servicedesk.db, data/servicedesk.db-journal; 'data/servicedesk.db removed'"
