using ServiceDeskAgent;

var settings = AgentSettings.FromEnvironment();

using var tracerProvider = Telemetry.CreateTracerProvider(settings);

var agent = ServiceDeskAgentFactory.Create(settings);

return await new ConsoleSession(agent, settings).RunAsync(args);
