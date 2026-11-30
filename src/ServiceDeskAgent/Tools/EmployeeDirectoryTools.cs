using System.ComponentModel;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent.Tools;

public sealed record EmployeeSearchResult(int MatchCount, IReadOnlyList<Employee> Matches, string? Message);

public sealed record DeviceLookupResult(bool Found, Device? Device, string? Message);

public static class EmployeeDirectoryTools
{
    [Description("Finds employees whose name contains the given text. Returns every match (there may be several) with office, department and device id, or a not-found message.")]
    public static async Task<EmployeeSearchResult> FindEmployee(
        [Description("Full or partial employee name, e.g. 'Priya' or 'Rahul Mehta'")] string name)
    {
        var tokens = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return new EmployeeSearchResult(0, [], "Provide at least part of the employee's name.");
        }

        var filter = string.Join(" AND ", tokens.Select((_, i) => $"name LIKE $t{i}"));
        var parameters = tokens.Select((t, i) => ($"$t{i}", (object?)$"%{t}%")).ToArray();

        var matches = await ServiceDeskDatabase.QueryAsync(
            $"SELECT id, name, office, department, device_id FROM employees WHERE {filter} ORDER BY name",
            r => new Employee(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)),
            parameters);

        return matches.Count switch
        {
            0 => new EmployeeSearchResult(0, [], $"No employee found matching '{name}'."),
            1 => new EmployeeSearchResult(1, matches, null),
            _ => new EmployeeSearchResult(matches.Count, matches, "Several employees match; pick one using context such as office."),
        };
    }

    [Description("Gets device details (model, OS, Office build, patch status, health) for a device id such as LT-2291.")]
    public static async Task<DeviceLookupResult> GetDevice(
        [Description("Device id from find_employee, e.g. LT-2291")] string deviceId)
    {
        var devices = await ServiceDeskDatabase.QueryAsync(
            """
            SELECT id, model, operating_system, office_build, office_build_days_behind, days_since_last_patch, health
            FROM devices
            WHERE id = $id COLLATE NOCASE
            """,
            r => new Device(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4), r.GetInt64(5), r.GetString(6)),
            ("$id", deviceId.Trim()));

        return devices.Count == 0
            ? new DeviceLookupResult(false, null, $"No device found with id '{deviceId}'.")
            : new DeviceLookupResult(true, devices[0], null);
    }
}
