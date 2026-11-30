using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;
using ServiceDeskAgent.Tools;

namespace ServiceDeskAgent;

/// <summary>
/// Builds the IT service desk agent.
/// <list type="bullet">
/// <item>LLM calls go only to agentgateway's OpenAI-compatible endpoint. The API key is a
/// placeholder because the gateway holds the Azure OpenAI credentials.</item>
/// <item>The model may request several tools in one turn, and the agent runs them concurrently.</item>
/// <item><c>create_ticket</c> is wrapped in <see cref="ApprovalRequiredAIFunction"/>, so a human must approve it.</item>
/// <item>Runs are traced with OpenTelemetry, including prompts and completions, so Langfuse shows input and output.</item>
/// </list>
/// </summary>
public static class ServiceDeskAgentFactory
{
    public const string Name = "service-desk-agent";
    public const string TelemetrySource = "ServiceDeskAgent";

    /// <summary>The triage policy. Tools supply the facts; this prompt supplies the rules.</summary>
    public const string Instructions = """
        You are the IT service desk agent for an enterprise. Triage employee IT issues using your tools.
        Policy:
        1. Look up the employee first with find_employee. If several employees match, choose using context
           in the request (such as the office); if that is not enough, ask the user which one they mean.
           If nobody matches, say so and stop: never create a ticket for an unknown employee.
        2. Check the service status for the employee's office before diagnosing the device.
        3. If there is an active outage, report the incident id and estimated resolution and do NOT create a ticket.
        4. Otherwise check the device and open tickets, and search the knowledge base for the symptoms.
        5. Request independent lookups together in the same turn (for example the device, service status
           and open tickets) rather than one at a time.
        6. Before creating a ticket, call get_current_time for the employee's office. Use priority P2 if the
           request mentions a deadline within two hours, otherwise P3.
        7. If the employee already has an open ticket for the same issue, reference it instead of creating a duplicate.
           Otherwise, when there is no outage, call create_ticket in the same request. Do not ask the user whether to
           raise it: the system shows the proposed ticket to the operator for approval automatically.
        8. Always cite the relevant knowledge base article id and its first steps.
        9. If ticket creation is not approved, say clearly that no ticket was raised.
        Answer concisely: findings, recommended steps, and the ticket or incident id.
        """;

    public static AIAgent Create(AgentSettings settings) =>
        new ChatClient(settings.Model, new ApiKeyCredential("gateway-managed"), ClientOptions(settings))
            .AsAIAgent(new ChatClientAgentOptions
            {
                Name = Name,
                ChatOptions = new ChatOptions
                {
                    Instructions = Instructions,
                    Tools = Tools(),
                    AllowMultipleToolCalls = true,
                },
                AllowConcurrentInvocation = true,
            })
            .AsBuilder()
            .UseOpenTelemetry(TelemetrySource, otel => otel.EnableSensitiveData = true)
            .Build();

    /// <summary>The tools the model can call, named in snake_case so traces read naturally.</summary>
    private static List<AITool> Tools() =>
    [
        AIFunctionFactory.Create(EmployeeDirectoryTools.FindEmployee, "find_employee"),
        AIFunctionFactory.Create(EmployeeDirectoryTools.GetDevice, "get_device"),
        AIFunctionFactory.Create(ServiceStatusTools.CheckServiceStatus, "check_service_status"),
        AIFunctionFactory.Create(TicketingTools.GetOpenTickets, "get_open_tickets"),
        AIFunctionFactory.Create(KnowledgeBaseTools.SearchKnowledgeBase, "search_knowledge_base"),
        AIFunctionFactory.Create(TimeTools.GetCurrentTime, "get_current_time"),
        new ApprovalRequiredAIFunction(AIFunctionFactory.Create(TicketingTools.CreateTicket, "create_ticket")),
    ];

    /// <summary>Points the OpenAI client at the gateway and fails fast instead of using the SDK's multi-retry backoff.</summary>
    private static OpenAIClientOptions ClientOptions(AgentSettings settings) => new()
    {
        Endpoint = settings.GatewayUrl,
        RetryPolicy = new ClientRetryPolicy(maxRetries: 1),
    };
}
