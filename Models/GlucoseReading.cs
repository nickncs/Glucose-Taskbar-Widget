namespace GlucoseTaskbarWidget.Models;

public sealed record GlucoseReading(
    double ValueMgDl,
    DateTimeOffset TimestampUtc,
    string Trend,
    string? SourceId = null,
    string? SensorStatus = null)
{
    public string TrendArrow => TrendParser.ToArrow(Trend);

    public double ValueFor(GlucoseUnit unit) => unit == GlucoseUnit.MmolL ? ValueMgDl / 18.0 : ValueMgDl;
}

public sealed record ReadingSnapshot(
    IReadOnlyList<GlucoseReading> Readings,
    string? Error,
    DateTimeOffset RetrievedUtc)
{
    public GlucoseReading? Latest => Readings.FirstOrDefault();
    public bool HasError => !string.IsNullOrWhiteSpace(Error);
}

public static class TrendParser
{
    public static string ToArrow(string? trend)
    {
        var value = (trend ?? string.Empty).Trim().ToLowerInvariant();
        if (value.Contains("double") && (value.Contains("up") || value is "\u21d1" or "\u2191\u2191")) return "⇈";
        if (value.Contains("double") && (value.Contains("down") || value is "\u21d3" or "\u2193\u2193")) return "⇊";
        if (value.Contains("fortyfive") || value.Contains("45") || value.Contains("diagonal"))
            return value.Contains("down") || value.Contains("fall") ? "↘" : "↗";
        if (value.Contains("up") || value.Contains("rise") || value.Contains("increas") || value is "u" or "↑") return "↑";
        if (value.Contains("down") || value.Contains("fall") || value.Contains("decreas") || value is "d" or "↓") return "↓";
        return value is "flat" or "steady" or "→" or "=" ? "→" : "→";
    }
}
