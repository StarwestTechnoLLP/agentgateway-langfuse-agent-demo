namespace ServiceDeskAgent;

/// <summary>
/// Runtime configuration, read from environment variables with host-friendly defaults.
/// <list type="bullet">
/// <item><c>AGW_BASE_URL</c>: agentgateway's OpenAI-compatible endpoint (default <c>http://localhost:8080/v1</c>).</item>
/// <item><c>AGW_MODEL</c>: model name the gateway maps to Azure OpenAI (default <c>chat-model</c>).</item>
/// <item><c>OTEL_EXPORTER_OTLP_ENDPOINT</c>: OTLP gRPC collector endpoint (default <c>http://localhost:4317</c>).</item>
/// <item><c>SERVICEDESK_DB</c>: SQLite database file, created and seeded on first run (default <c>data/servicedesk.db</c>).</item>
/// </list>
/// </summary>
public sealed record AgentSettings(Uri GatewayUrl, string Model, Uri OtlpEndpoint, string DatabasePath)
{
    public static AgentSettings FromEnvironment() => new(
        GatewayUrl: new Uri(Read("AGW_BASE_URL", "http://localhost:8080/v1")),
        Model: Read("AGW_MODEL", "chat-model"),
        OtlpEndpoint: new Uri(Read("OTEL_EXPORTER_OTLP_ENDPOINT", "http://localhost:4317")),
        DatabasePath: Read("SERVICEDESK_DB", Path.Combine("data", "servicedesk.db")));

    private static string Read(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : fallback;
}
