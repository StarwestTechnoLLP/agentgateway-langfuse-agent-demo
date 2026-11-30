# Spec Delta

## REMOVED Requirements

### Requirement: Agent answers a prompt
**Reason**: The demo agent is renamed and rebuilt as the service desk agent.
**Migration**: Carried forward unchanged as "Agent answers a prompt" in `service-desk-agent`.

### Requirement: LLM access only via the gateway
**Reason**: The demo agent is renamed and rebuilt as the service desk agent.
**Migration**: Carried forward unchanged as "LLM access only via the gateway" in `service-desk-agent`.

### Requirement: Agent uses at least one tool
**Reason**: A single tool is too simple to demonstrate dynamic tool calling.
**Migration**: Replaced by "Service desk tool set", "Chained tool calls", "Parallel tool calls" and "Outage-aware branching" in `service-desk-agent`.

### Requirement: Agent emits GenAI traces
**Reason**: The demo agent is renamed and rebuilt as the service desk agent.
**Migration**: Carried forward as "Agent emits GenAI traces" in `service-desk-agent`, extended to multi-tool traces.

### Requirement: Runs on host and in container
**Reason**: The demo agent is renamed and rebuilt as the service desk agent.
**Migration**: Carried forward unchanged as "Runs on host and in container" in `service-desk-agent`.
