// PocAgent - a minimal Microsoft Agent Framework agent for the agentgateway + Langfuse POC.
//
// - Talks to the LLM ONLY through agentgateway's OpenAI-compatible endpoint. It never sees
//   Azure OpenAI credentials; the gateway holds them.
// - Exports OpenTelemetry traces (GenAI semantic conventions, incl. prompts/completions)
//   over OTLP to the collector, which forwards them to Langfuse.
//
// Configuration (environment variables):
//   AGW_BASE_URL                 default http://localhost:8080/v1
//   AGW_MODEL                    default poc-model   (model name the gateway maps to Azure)
//   OTEL_EXPORTER_OTLP_ENDPOINT  default http://localhost:4317 (OTLP gRPC)
//
// Usage:  dotnet run -- "your prompt"     one-shot
//         dotnet run                      interactive (empty line or 'exit' to quit)

using System.ClientModel;
using System.ClientModel.Primitives;
using System.ComponentModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

const string TelemetrySource = "PocAgent";

var gatewayUrl = Env("AGW_BASE_URL", "http://localhost:8080/v1");
var model = Env("AGW_MODEL", "poc-model");
var otlpEndpoint = Env("OTEL_EXPORTER_OTLP_ENDPOINT", "http://localhost:4317");

// Disposing the provider at the end of Main flushes all pending spans before exit.
using var tracerProvider = Sdk.CreateTracerProviderBuilder()
    .SetResourceBuilder(ResourceBuilder.CreateDefault().AddService("poc-agent"))
    .AddSource(TelemetrySource)
    // HTTP client spans + W3C traceparent propagation to agentgateway.
    .AddHttpClientInstrumentation()
    .AddOtlpExporter(o =>
    {
        o.Endpoint = new Uri(otlpEndpoint);
        o.Protocol = OtlpExportProtocol.Grpc;
    })
    .Build();

// OpenAI-compatible client pointed at the gateway. The API key is a placeholder: the
// gateway authenticates to Azure OpenAI with its own key.
var chatClient = new ChatClient(
    model,
    new ApiKeyCredential("not-used-gateway-holds-the-key"),
    new OpenAIClientOptions
    {
        Endpoint = new Uri(gatewayUrl),
        // Fail fast in a POC instead of the SDK's default multi-retry backoff.
        RetryPolicy = new ClientRetryPolicy(maxRetries: 1),
    });

AIAgent agent = chatClient
    .AsAIAgent(
        instructions: "You are a concise assistant for a proof of concept. " +
                      "When asked about the current time or date anywhere, call the get_current_time tool.",
        name: "poc-agent",
        tools: [AIFunctionFactory.Create(TimeTools.GetCurrentTime)])
    .AsBuilder()
    // Emits invoke_agent / chat / execute_tool spans. Sensitive data = prompts and
    // completions are recorded, so Langfuse can show input and output.
    .UseOpenTelemetry(TelemetrySource, a => a.EnableSensitiveData = true)
    .Build();

try
{
    if (args.Length > 0)
    {
        var prompt = string.Join(' ', args);
        var response = await agent.RunAsync(prompt);
        Console.WriteLine(response.Text);
        return 0;
    }

    Console.WriteLine($"PocAgent - model '{model}' via {gatewayUrl}. Empty line or 'exit' to quit.");
    var session = await agent.CreateSessionAsync();
    while (true)
    {
        Console.Write("> ");
        var line = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(line) || line.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        var response = await agent.RunAsync(line, session);
        Console.WriteLine(response.Text);
    }
}
catch (Exception ex) when (IsConnectionFailure(ex))
{
    Console.Error.WriteLine($"ERROR: cannot reach agentgateway at {gatewayUrl}. Is the stack running? ('make up')");
    Console.Error.WriteLine($"       {Innermost(ex).Message}");
    return 1;
}
catch (ClientResultException ex)
{
    Console.Error.WriteLine($"ERROR: agentgateway at {gatewayUrl} returned HTTP {ex.Status}: {ex.Message}");
    return 1;
}

static string Env(string name, string fallback) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

static bool IsConnectionFailure(Exception ex)
{
    for (var e = ex; e is not null; e = e.InnerException)
    {
        if (e is HttpRequestException or System.Net.Sockets.SocketException) return true;
    }
    return false;
}

static Exception Innermost(Exception ex)
{
    while (ex.InnerException is not null) ex = ex.InnerException;
    return ex;
}

internal static class TimeTools
{
    private static readonly Dictionary<string, string> CityTimeZones = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chennai"] = "Asia/Kolkata",
        ["bengaluru"] = "Asia/Kolkata",
        ["bangalore"] = "Asia/Kolkata",
        ["mumbai"] = "Asia/Kolkata",
        ["delhi"] = "Asia/Kolkata",
        ["new delhi"] = "Asia/Kolkata",
        ["london"] = "Europe/London",
        ["paris"] = "Europe/Paris",
        ["berlin"] = "Europe/Berlin",
        ["dubai"] = "Asia/Dubai",
        ["singapore"] = "Asia/Singapore",
        ["tokyo"] = "Asia/Tokyo",
        ["sydney"] = "Australia/Sydney",
        ["new york"] = "America/New_York",
        ["chicago"] = "America/Chicago",
        ["seattle"] = "America/Los_Angeles",
        ["san francisco"] = "America/Los_Angeles",
        ["los angeles"] = "America/Los_Angeles",
        ["utc"] = "Etc/UTC",
    };

    [Description("Gets the current local date and time in a city.")]
    public static string GetCurrentTime([Description("City name, e.g. Chennai or London")] string city)
    {
        if (!CityTimeZones.TryGetValue(city.Trim(), out var tzId))
        {
            return $"Unknown city '{city}'. Current UTC time is {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC.";
        }
        var tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz);
        return $"{local:yyyy-MM-dd HH:mm} ({tzId}, UTC{local:zzz}) in {city}";
    }
}
