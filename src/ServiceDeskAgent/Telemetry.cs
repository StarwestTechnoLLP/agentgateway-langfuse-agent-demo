using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ServiceDeskAgent;

public static class Telemetry
{
    /// <summary>
    /// Exports the agent's spans (invoke_agent, chat, execute_tool) and HTTP client spans over
    /// OTLP gRPC. HTTP instrumentation also propagates W3C <c>traceparent</c> to agentgateway, so
    /// gateway spans join the same trace. Dispose the provider on exit to flush pending spans.
    /// </summary>
    public static TracerProvider CreateTracerProvider(AgentSettings settings) =>
        Sdk.CreateTracerProviderBuilder()
            .SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(ServiceDeskAgentFactory.Name))
            .AddSource(ServiceDeskAgentFactory.TelemetrySource)
            .AddHttpClientInstrumentation()
            .AddOtlpExporter(otlp =>
            {
                otlp.Endpoint = settings.OtlpEndpoint;
                otlp.Protocol = OtlpExportProtocol.Grpc;
            })
            .Build();
}
