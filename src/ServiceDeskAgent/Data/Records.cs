namespace ServiceDeskAgent.Data;

public sealed record Employee(string Id, string Name, string Office, string Department, string DeviceId);

public sealed record Device(
    string Id,
    string Model,
    string OperatingSystem,
    string OfficeBuild,
    long OfficeBuildDaysBehind,
    long DaysSinceLastPatch,
    string Health);

public sealed record Ticket(
    string Id,
    string EmployeeId,
    string Summary,
    string Priority,
    string Status,
    string? KnowledgeBaseArticleId,
    string CreatedAt);
