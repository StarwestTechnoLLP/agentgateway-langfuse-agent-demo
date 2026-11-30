using System.ComponentModel;

namespace ServiceDeskAgent.Tools;

public static class TimeTools
{
    private static readonly Dictionary<string, string> CityTimeZones = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chennai"] = "Asia/Kolkata",
        ["pune"] = "Asia/Kolkata",
        ["bengaluru"] = "Asia/Kolkata",
        ["bangalore"] = "Asia/Kolkata",
        ["mumbai"] = "Asia/Kolkata",
        ["delhi"] = "Asia/Kolkata",
        ["london"] = "Europe/London",
        ["dubai"] = "Asia/Dubai",
        ["singapore"] = "Asia/Singapore",
        ["new york"] = "America/New_York",
        ["seattle"] = "America/Los_Angeles",
        ["utc"] = "Etc/UTC",
    };

    [Description("Gets the current local date and time in a city. Use it to judge how urgent a stated deadline is.")]
    public static string GetCurrentTime(
        [Description("City name, e.g. Chennai or Pune")] string city)
    {
        if (!CityTimeZones.TryGetValue(city.Trim(), out var timeZoneId))
        {
            return $"Unknown city '{city}'. Current UTC time is {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC.";
        }

        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));
        return $"{local:yyyy-MM-dd HH:mm} ({timeZoneId}, UTC{local:zzz}) in {city}";
    }
}
