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
    public static ServiceStatusResult CheckServiceStatus(
        [Description("Service name: Outlook, VPN or Teams")] string service,
        [Description("Office city of the employee, e.g. Chennai or Pune")] string office)
    {
        var known = DemoData.Services.FirstOrDefault(s => s.Equals(service.Trim(), StringComparison.OrdinalIgnoreCase));
        if (known is null)
        {
            return new ServiceStatusResult(service, office, $"unknown service; known services: {string.Join(", ", DemoData.Services)}", null, null, null);
        }

        var incident = DemoData.ActiveIncidents.FirstOrDefault(i =>
            i.Service.Equals(known, StringComparison.OrdinalIgnoreCase) &&
            i.Office.Equals(office.Trim(), StringComparison.OrdinalIgnoreCase));

        return incident is null
            ? new ServiceStatusResult(known, office, "operational", null, null, null)
            : new ServiceStatusResult(known, office, "outage", incident.Id, incident.Summary, incident.EstimatedResolution);
    }
}
