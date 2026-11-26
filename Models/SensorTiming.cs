using System.Globalization;
using System.Text.RegularExpressions;

namespace GlucoseTaskbarWidget.Models;

public static class SensorTiming
{
    // Juggluco returns phone-local wall time, without a UTC offset. Interpret in
    // the PC time zone; use reported age to reject inconsistent zone assumptions.
    public static DateTimeOffset? ParseStart(string? status, DateTimeOffset readingUtc, TimeZoneInfo zone)
    {
        var match = Regex.Match(status ?? "", @"^(?<date>\d{2}-\d{2}-\d{2} \d{2}:\d{2})\s+\((?<days>\d+)d\s+(?<hours>\d+)h\)$");
        if (!match.Success || !DateTime.TryParseExact(match.Groups["date"].Value,
            "dd-MM-yy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !int.TryParse(match.Groups["days"].Value, out var days) || days > 365 ||
            !int.TryParse(match.Groups["hours"].Value, out var hours) || hours > 23 || zone.IsInvalidTime(start)) return null;

        var offsets = zone.IsAmbiguousTime(start) ? zone.GetAmbiguousTimeOffsets(start) : new[] { zone.GetUtcOffset(start) };
        var candidates = offsets.Select(offset => new DateTimeOffset(start, offset).ToUniversalTime())
            .Where(candidate =>
            {
                var age = (readingUtc - candidate).TotalHours;
                var reported = days * 24 + hours;
                // Start time is only minute-precision; age is truncated to hours.
                return age >= reported - 1.0 / 60 && age < reported + 1 + 1.0 / 60;
            }).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    public static string Format(DateTimeOffset startUtc, double durationDays, DateTimeOffset now)
    {
        var end = startUtc.AddDays(durationDays);
        var remaining = end - now;
        var minutes = (long)Math.Ceiling(Math.Abs(remaining.TotalMinutes));
        var time = $"{minutes / 60}h {minutes % 60:00}m";
        var state = remaining > TimeSpan.Zero ? $"{time} remaining" : $"End date passed {time} ago";
        return $"Estimated end: {end.ToLocalTime():dd MMM yyyy, HH:mm}\n{state}\nBased on sensor start + {durationDays.ToString("0.###", CultureInfo.InvariantCulture)} days";
    }
}
