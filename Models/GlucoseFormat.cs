using System.Globalization;

namespace GlucoseTaskbarWidget.Models;

public static class GlucoseFormat
{
    public static string Value(double mgDl, GlucoseUnit unit)
    {
        return unit == GlucoseUnit.MmolL
            ? $"{mgDl / 18.0:0.0}"
            : $"{mgDl:0}";
    }

    public static string UnitLabel(GlucoseUnit unit) => unit == GlucoseUnit.MmolL ? "mmol/L" : "mg/dL";

    public static string TargetRange(double lowMmolL, double highMmolL, GlucoseUnit unit)
    {
        return $"{Value(lowMmolL * 18.0, unit)}–{Value(highMmolL * 18.0, unit)} {UnitLabel(unit)}";
    }

    public static bool IsOutsideTarget(double mgDl, double lowMmolL, double highMmolL)
    {
        if (double.IsNaN(mgDl) || double.IsInfinity(mgDl)) return true;
        return mgDl < lowMmolL * 18.0 || mgDl > highMmolL * 18.0;
    }

    public static string Age(DateTimeOffset? timestampUtc, DateTimeOffset? now = null)
    {
        if (timestampUtc is null) return "no reading";
        var seconds = Math.Max(0, (int)Math.Floor(((now ?? DateTimeOffset.UtcNow) - timestampUtc.Value).TotalSeconds));
        if (seconds < 60) return $"{seconds} sec ago";
        var minutes = seconds / 60;
        if (minutes < 60) return minutes == 1 ? "1 min ago" : $"{minutes} mins ago";
        var hours = minutes / 60;
        return hours == 1 ? "1 hr ago" : $"{hours} hrs ago";
    }

    public static bool IsStale(DateTimeOffset? timestampUtc, DateTimeOffset? now = null)
    {
        return timestampUtc is null || ((now ?? DateTimeOffset.UtcNow) - timestampUtc.Value) > TimeSpan.FromMinutes(10);
    }

    public static string DisplayNumber(double value, GlucoseUnit unit)
    {
        return unit == GlucoseUnit.MmolL
            ? value.ToString("0.0", CultureInfo.CurrentCulture)
            : value.ToString("0", CultureInfo.CurrentCulture);
    }
}
