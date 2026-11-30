using System.ComponentModel;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent.Tools;

public sealed record EmployeeSearchResult(int MatchCount, IReadOnlyList<Employee> Matches, string? Message);

public sealed record DeviceLookupResult(bool Found, Device? Device, string? Message);

public static class EmployeeDirectoryTools
{
    [Description("Finds employees whose name contains the given text. Returns every match (there may be several) with office, department and device id, or a not-found message.")]
    public static EmployeeSearchResult FindEmployee(
        [Description("Full or partial employee name, e.g. 'Priya' or 'Rahul Mehta'")] string name)
    {
        var tokens = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var matches = DemoData.Employees
            .Where(e => tokens.Length > 0 && tokens.All(t => e.Name.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        return matches.Count == 0
            ? new EmployeeSearchResult(0, [], $"No employee found matching '{name}'.")
            : new EmployeeSearchResult(matches.Count, matches, matches.Count > 1 ? "Several employees match; pick one using context such as office." : null);
    }

    [Description("Gets device details (model, OS, Office build, patch status, health) for a device id such as LT-2291.")]
    public static DeviceLookupResult GetDevice(
        [Description("Device id from find_employee, e.g. LT-2291")] string deviceId)
    {
        var device = DemoData.Devices.FirstOrDefault(d => d.Id.Equals(deviceId.Trim(), StringComparison.OrdinalIgnoreCase));
        return device is null
            ? new DeviceLookupResult(false, null, $"No device found with id '{deviceId}'.")
            : new DeviceLookupResult(true, device, null);
    }
}
