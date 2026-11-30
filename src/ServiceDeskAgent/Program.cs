using ServiceDeskAgent;
using ServiceDeskAgent.Data;

var settings = AgentSettings.FromEnvironment();

ServiceDeskDatabase.Initialize(settings.DatabasePath);

using var tracerProvider = Telemetry.CreateTracerProvider(settings);

var agent = ServiceDeskAgentFactory.Create(settings);

return await new ConsoleSession(agent, settings).RunAsync(args);
