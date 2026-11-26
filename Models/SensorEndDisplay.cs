using System.Globalization;

namespace GlucoseTaskbarWidget.Models;

public static class SensorEndDisplay
{
    public static string Format(DateTimeOffset? endUtc, string? boundKey, string? currentKey, DateTimeOffset now)
    {
        if (endUtc is null)
            return "Sensor end: not set\nEnter the date shown in Juggluco in Settings.";
        var date = endUtc.Value.ToLocalTime().ToString("dd MMM yyyy, HH:mm", CultureInfo.GetCultureInfo("en-GB"));
        if (!string.IsNullOrEmpty(boundKey) && !string.IsNullOrEmpty(currentKey) && boundKey != currentKey)
            return $"Sensor changed — confirm a new end date in Settings.\nPrevious sensor end: {date} (manually entered)";
        var remaining = endUtc.Value - now;
        var span = remaining.Duration();
        var duration = span.TotalDays >= 1 ? $"{(int)span.TotalDays}d {span.Hours}h"
            : span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes}m" : $"{Math.Max(1, (int)Math.Ceiling(span.TotalMinutes))} min";
        var state = remaining > TimeSpan.Zero ? $"{duration} remaining" : $"End date passed {duration} ago";
        var identityNote = string.IsNullOrEmpty(boundKey) || string.IsNullOrEmpty(currentKey)
            ? " • sensor identity unverified" : string.Empty;
        return $"Sensor end: {date}\n{state} • manually entered{identityNote}";
    }
}
