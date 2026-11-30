using System.ClientModel;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent;

/// <summary>
/// Console front end: one-shot (request as arguments) or interactive (empty line or <c>exit</c> quits).
/// Every request runs in a session, so the approval round-trip keeps its context.
/// <para>
/// Approvals: the proposed ticket is shown and the user answers y/N. In a one-shot run with
/// redirected input there is nobody to ask, so the approval is denied without reading. In an
/// interactive session the answer is read from the same input as the requests, so scripted
/// sessions work; end of input counts as no.
/// </para>
/// </summary>
public sealed class ConsoleSession(AIAgent agent, AgentSettings settings)
{
    private static readonly ActivitySource RequestSource = new(ServiceDeskAgentFactory.TelemetrySource);

    public async Task<int> RunAsync(string[] args)
    {
        try
        {
            var session = await agent.CreateSessionAsync();
            if (args.Length > 0)
            {
                await HandleAsync(string.Join(' ', args), session, interactive: false);
                return 0;
            }

            Console.WriteLine($"Service Desk Agent - model '{settings.Model}' via {settings.GatewayUrl}. Empty line or 'exit' to quit.");
            while (true)
            {
                Console.Write("> ");
                var line = Console.ReadLine();
                if (string.IsNullOrWhiteSpace(line) || line.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
                {
                    return 0;
                }

                await HandleAsync(line, session, interactive: true);
            }
        }
        catch (Exception ex) when (IsConnectionFailure(ex))
        {
            Console.Error.WriteLine($"ERROR: cannot reach agentgateway at {settings.GatewayUrl}. Is the stack running? ('make up')");
            Console.Error.WriteLine($"       {Innermost(ex).Message}");
            return 1;
        }
        catch (ClientResultException ex)
        {
            Console.Error.WriteLine($"ERROR: agentgateway at {settings.GatewayUrl} returned HTTP {ex.Status}: {ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// One parent span per request keeps the agent run and its approval follow-up in a single trace.
    /// </summary>
    private async Task HandleAsync(string request, AgentSession session, bool interactive)
    {
        using var activity = RequestSource.StartActivity($"handle_request {ServiceDeskAgentFactory.Name}");
        activity?.SetTag("langfuse.observation.input", request);

        var response = await agent.RunAsync(request, session);

        while (PendingApprovals(response) is { Count: > 0 } approvals)
        {
            var decisions = new List<AIContent>();
            foreach (var approval in approvals)
            {
                decisions.Add(await DecideAsync(approval, interactive));
            }

            response = await agent.RunAsync(new ChatMessage(ChatRole.User, decisions), session);
        }

        activity?.SetTag("langfuse.observation.output", response.Text);
        Console.WriteLine(response.Text);
    }

    private static List<ToolApprovalRequestContent> PendingApprovals(AgentResponse response) =>
        response.Messages
            .SelectMany(message => message.Contents)
            .OfType<ToolApprovalRequestContent>()
            .ToList();

    private static async Task<ToolApprovalResponseContent> DecideAsync(ToolApprovalRequestContent approval, bool interactive)
    {
        Console.Write($"Approve {await DescribeAsync(approval.ToolCall)}? [y/N] ");

        if (!interactive && Console.IsInputRedirected)
        {
            Console.WriteLine("n (input is not a terminal, denied automatically)");
            return approval.CreateResponse(false, "No interactive user was available to approve this action.");
        }

        var answer = Console.ReadLine()?.Trim();
        if (Console.IsInputRedirected)
        {
            Console.WriteLine(answer ?? "(end of input)");
        }

        var approved = answer is not null && (answer.Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Equals("yes", StringComparison.OrdinalIgnoreCase));
        return approval.CreateResponse(approved, approved ? "Approved by the operator." : "Denied by the operator.");
    }

    private static async Task<string> DescribeAsync(ToolCallContent toolCall)
    {
        if (toolCall is not FunctionCallContent call)
        {
            return "tool call";
        }

        var arguments = call.Arguments ?? new Dictionary<string, object?>();
        string Arg(string name) => arguments.TryGetValue(name, out var value) ? value?.ToString() ?? "" : "";

        var employeeId = Arg("employeeId");
        var employeeName = await ServiceDeskDatabase.ScalarAsync(
            "SELECT name FROM employees WHERE id = $id COLLATE NOCASE",
            ("$id", employeeId));
        var who = employeeName is string name ? $"{name} ({employeeId})" : employeeId;
        var article = Arg("knowledgeBaseArticleId") is { Length: > 0 } kb ? $", {kb}" : "";

        return $"{call.Name} for {who}: \"{Arg("summary")}\" {Arg("priority")}{article}";
    }

    private static bool IsConnectionFailure(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is HttpRequestException or SocketException)
            {
                return true;
            }
        }

        return false;
    }

    private static Exception Innermost(Exception ex)
    {
        while (ex.InnerException is not null)
        {
            ex = ex.InnerException;
        }

        return ex;
    }
}
