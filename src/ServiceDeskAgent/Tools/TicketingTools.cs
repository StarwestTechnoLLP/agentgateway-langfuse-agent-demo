using System.ComponentModel;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent.Tools;

public sealed record CreateTicketResult(bool Created, Ticket? Ticket, string? Message);

public static class TicketingTools
{
    private static readonly string[] Priorities = ["P1", "P2", "P3", "P4"];

    [Description("Lists the open service desk tickets for an employee.")]
    public static IReadOnlyList<Ticket> GetOpenTickets(
        [Description("Employee id from find_employee, e.g. E-1001")] string employeeId) =>
        DemoData.Tickets.OpenFor(employeeId.Trim());

    [Description("Creates a service desk ticket for an employee. Requires human approval before it runs.")]
    public static CreateTicketResult CreateTicket(
        [Description("Employee id from find_employee, e.g. E-1001")] string employeeId,
        [Description("One-line summary of the issue")] string summary,
        [Description("Priority: P2 if a deadline is within two hours, otherwise P3")] string priority,
        [Description("Id of the relevant knowledge base article, e.g. KB-112")] string? knowledgeBaseArticleId = null)
    {
        if (!DemoData.Employees.Any(e => e.Id.Equals(employeeId.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return new CreateTicketResult(false, null, $"No employee with id '{employeeId}'. Look the employee up with find_employee first.");
        }

        var normalisedPriority = priority.Trim().ToUpperInvariant();
        if (!Priorities.Contains(normalisedPriority))
        {
            return new CreateTicketResult(false, null, $"Invalid priority '{priority}'. Use one of {string.Join(", ", Priorities)}.");
        }

        var ticket = DemoData.Tickets.Create(employeeId.Trim().ToUpperInvariant(), summary.Trim(), normalisedPriority, knowledgeBaseArticleId?.Trim());
        return new CreateTicketResult(true, ticket, null);
    }
}
