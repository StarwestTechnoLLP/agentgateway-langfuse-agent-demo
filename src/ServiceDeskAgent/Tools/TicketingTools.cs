using System.ComponentModel;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent.Tools;

public sealed record CreateTicketResult(bool Created, Ticket? Ticket, string? Message);

public static class TicketingTools
{
    private static readonly string[] Priorities = ["P1", "P2", "P3", "P4"];

    private const string SelectTicket = """
        SELECT 'SD-' || number, employee_id, summary, priority, status, kb_article_id, created_at
        FROM tickets
        """;

    [Description("Lists the open service desk tickets for an employee.")]
    public static async Task<IReadOnlyList<Ticket>> GetOpenTickets(
        [Description("Employee id from find_employee, e.g. E-1001")] string employeeId) =>
        await ServiceDeskDatabase.QueryAsync(
            $"{SelectTicket} WHERE employee_id = $employeeId COLLATE NOCASE AND status = 'Open' ORDER BY number",
            ReadTicket,
            ("$employeeId", employeeId.Trim()));

    [Description("Creates a service desk ticket for an employee. Call it directly when a ticket is needed: the system asks the operator to approve the call before it runs, so do not ask for permission yourself.")]
    public static async Task<CreateTicketResult> CreateTicket(
        [Description("Employee id from find_employee, e.g. E-1001")] string employeeId,
        [Description("One-line summary of the issue")] string summary,
        [Description("Priority: P2 if a deadline is within two hours, otherwise P3")] string priority,
        [Description("Id of the relevant knowledge base article, e.g. KB-112")] string? knowledgeBaseArticleId = null)
    {
        var employee = await ServiceDeskDatabase.ScalarAsync(
            "SELECT id FROM employees WHERE id = $employeeId COLLATE NOCASE",
            ("$employeeId", employeeId.Trim()));
        if (employee is not string canonicalEmployeeId)
        {
            return new CreateTicketResult(false, null, $"No employee with id '{employeeId}'. Look the employee up with find_employee first.");
        }

        var normalisedPriority = priority.Trim().ToUpperInvariant();
        if (!Priorities.Contains(normalisedPriority))
        {
            return new CreateTicketResult(false, null, $"Invalid priority '{priority}'. Use one of {string.Join(", ", Priorities)}.");
        }

        var created = await ServiceDeskDatabase.QueryAsync(
            """
            INSERT INTO tickets (employee_id, summary, priority, status, kb_article_id)
            VALUES ($employeeId, $summary, $priority, 'Open', $kb)
            RETURNING 'SD-' || number, employee_id, summary, priority, status, kb_article_id, created_at
            """,
            ReadTicket,
            ("$employeeId", canonicalEmployeeId),
            ("$summary", summary.Trim()),
            ("$priority", normalisedPriority),
            ("$kb", string.IsNullOrWhiteSpace(knowledgeBaseArticleId) ? null : knowledgeBaseArticleId.Trim()));

        return new CreateTicketResult(true, created[0], null);
    }

    private static Ticket ReadTicket(Microsoft.Data.Sqlite.SqliteDataReader r) =>
        new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetString(6));
}
