using System.Collections.Concurrent;

namespace ServiceDeskAgent.Data;

public sealed record Employee(string Id, string Name, string Office, string Department, string DeviceId);

public sealed record Device(
    string Id,
    string Model,
    string OperatingSystem,
    string OfficeBuild,
    int OfficeBuildDaysBehind,
    int DaysSinceLastPatch,
    string Health);

public sealed record ServiceIncident(string Id, string Service, string Office, string Summary, string EstimatedResolution);

public sealed record KnowledgeBaseArticle(string Id, string Title, string[] Keywords, string[] Steps);

public sealed record Ticket(
    string Id,
    string EmployeeId,
    string Summary,
    string Priority,
    string Status,
    string? KnowledgeBaseArticleId);

/// <summary>
/// Deterministic in-process data for the demo. The records are chosen so the two documented
/// prompts branch: Outlook has no outage (investigate and raise a ticket), while VPN has an
/// active outage in Pune (report the incident, no ticket). Created tickets live only as long
/// as the process.
/// </summary>
public static class DemoData
{
    public static readonly IReadOnlyList<Employee> Employees =
    [
        new("E-1001", "Priya Sharma", "Chennai", "Sales", "LT-2291"),
        new("E-1002", "Rahul Mehta", "Pune", "Finance", "LT-3307"),
        new("E-1003", "Rahul Verma", "Bengaluru", "Engineering", "LT-1180"),
        new("E-1004", "Anita Rao", "Chennai", "Marketing", "LT-2040"),
    ];

    public static readonly IReadOnlyList<Device> Devices =
    [
        new("LT-2291", "Dell Latitude 7440", "Windows 11 23H2", "Microsoft 365 Apps 2402", 60, 60, "Office build is 60 days behind; last patched 60 days ago"),
        new("LT-3307", "Lenovo ThinkPad T14", "Windows 11 24H2", "Microsoft 365 Apps 2410", 0, 5, "Up to date"),
        new("LT-1180", "Lenovo ThinkPad X1 Carbon", "Windows 11 24H2", "Microsoft 365 Apps 2410", 0, 3, "Up to date"),
        new("LT-2040", "Dell Latitude 5540", "Windows 11 24H2", "Microsoft 365 Apps 2410", 0, 7, "Up to date"),
    ];

    public static readonly IReadOnlyList<string> Services = ["Outlook", "VPN", "Teams"];

    public static readonly IReadOnlyList<ServiceIncident> ActiveIncidents =
    [
        new("INC-4471", "VPN", "Pune", "VPN gateway outage affecting all Pune office users", "within 30 minutes"),
    ];

    public static readonly IReadOnlyList<KnowledgeBaseArticle> KnowledgeBase =
    [
        new("KB-112", "Outlook crashes on start",
            ["outlook", "crash", "crashes", "crashing", "freeze", "start", "email"],
            ["Run Office Quick Repair from Settings > Apps", "Start Outlook in safe mode (outlook.exe /safe)", "Disable COM add-ins, then restart Outlook", "Install pending Office updates"]),
        new("KB-205", "VPN connection fails",
            ["vpn", "connect", "connection", "remote", "tunnel"],
            ["Disconnect and reconnect the VPN client", "Sign out and re-authenticate with MFA", "Restart the VPN client service"]),
        new("KB-310", "Teams audio not working",
            ["teams", "audio", "microphone", "speaker", "call"],
            ["Select the correct device in Teams settings", "Clear the Teams cache", "Update audio drivers"]),
    ];

    public static TicketStore Tickets { get; } = new(
        lastIssuedNumber: 1042,
        seed: [new Ticket("SD-1031", "E-1004", "Printer on 3rd floor not printing", "P3", "Open", null)]);
}

/// <summary>Thread-safe ticket store; tools may run concurrently.</summary>
public sealed class TicketStore(int lastIssuedNumber, IEnumerable<Ticket> seed)
{
    private readonly ConcurrentDictionary<string, Ticket> _tickets = new(seed.ToDictionary(t => t.Id));
    private int _lastNumber = lastIssuedNumber;

    public IReadOnlyList<Ticket> OpenFor(string employeeId) =>
        _tickets.Values
            .Where(t => t.EmployeeId.Equals(employeeId, StringComparison.OrdinalIgnoreCase) && t.Status == "Open")
            .OrderBy(t => t.Id)
            .ToList();

    public Ticket Create(string employeeId, string summary, string priority, string? knowledgeBaseArticleId)
    {
        var ticket = new Ticket($"SD-{Interlocked.Increment(ref _lastNumber)}", employeeId, summary, priority, "Open", knowledgeBaseArticleId);
        _tickets[ticket.Id] = ticket;
        return ticket;
    }
}
