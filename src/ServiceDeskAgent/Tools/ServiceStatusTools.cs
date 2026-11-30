using System.ComponentModel;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent.Tools;

public sealed record ServiceStatusResult(
    string Service,
    string Office,
    string Status,
    string? IncidentId,
    string? IncidentSummary,
    string? EstimatedResolution);

public static class ServiceStatusTools
{
    [Description("Checks whether a company IT service (Outlook, VPN, Teams) is operational for an office, and returns any active incident with its id and estimated resolution.")]
    public static async Task<ServiceStatusResult> CheckServiceStatus(
        [Description("Service name: Outlook, VPN or Teams")] string service,
        [Description("Office city of the employee, e.g. Chennai or Pune")] string office)
    {
        var services = await ServiceDeskDatabase.QueryAsync("SELECT name FROM services ORDER BY name", r => r.GetString(0));
        var known = services.FirstOrDefault(s => s.Equals(service.Trim(), StringComparison.OrdinalIgnoreCase));
        if (known is null)
        {
            return new ServiceStatusResult(service, office, $"unknown service; known services: {string.Join(", ", services)}", null, null, null);
        }

        var incidents = await ServiceDeskDatabase.QueryAsync(
            """
            SELECT id, summary, estimated_resolution
            FROM incidents
            WHERE service = $service AND office = $office COLLATE NOCASE AND status = 'active'
            """,
            r => new ServiceStatusResult(known, office, "outage", r.GetString(0), r.GetString(1), r.GetString(2)),
            ("$service", known),
            ("$office", office.Trim()));

        return incidents.FirstOrDefault() ?? new ServiceStatusResult(known, office, "operational", null, null, null);
    }
}
