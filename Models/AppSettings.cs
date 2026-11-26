using System.Text.Json.Serialization;

namespace GlucoseTaskbarWidget.Models;

public enum GlucoseUnit
{
    MgDl,
    MmolL
}

public sealed class AppSettings
{
    public const double DefaultTargetLowMmolL = 3.9;
    public const double DefaultTargetHighMmolL = 10.0;

    public string BaseUrl { get; set; } = "http://192.168.1.100:17580";
    public string ApiSecret { get; set; } = string.Empty;
    public GlucoseUnit Unit { get; set; } = GlucoseUnit.MmolL;
    public int PollSeconds { get; set; } = 60;
    public int XOffset { get; set; } = 300;
    public int YOffset { get; set; } = -2;
    public int WidgetWidth { get; set; } = 154;
    public bool DemoMode { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool AutoDiscoverJuggluco { get; set; } = false;
    public bool DiscordRichPresenceEnabled { get; set; } = false;
    public string DiscordApplicationId { get; set; } = string.Empty;
    public DateTimeOffset? SensorEndUtc { get; set; }
    public double SensorDurationDays { get; set; } = 15;
    public string SensorEndForKey { get; set; } = string.Empty;

    // Window z-order is persisted independently for each physical monitor. A
    // monitor with no entry (including older settings files) defaults to true.
    public Dictionary<string, bool> AlwaysOnTopByMonitor { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Targets are persisted canonically in mmol/L, regardless of the display unit.
    public double TargetLowMmolL { get; set; } = DefaultTargetLowMmolL;
    public double TargetHighMmolL { get; set; } = DefaultTargetHighMmolL;

    [JsonIgnore]
    public TimeSpan PollInterval => TimeSpan.FromSeconds(Math.Clamp(PollSeconds, 15, 3600));

    public AppSettings Clone() => new()
    {
        BaseUrl = BaseUrl,
        ApiSecret = ApiSecret,
        Unit = Unit,
        PollSeconds = PollSeconds,
        XOffset = XOffset,
        YOffset = YOffset,
        WidgetWidth = WidgetWidth,
        DemoMode = DemoMode,
        StartWithWindows = StartWithWindows,
        AutoDiscoverJuggluco = AutoDiscoverJuggluco,
        DiscordRichPresenceEnabled = DiscordRichPresenceEnabled,
        DiscordApplicationId = DiscordApplicationId,
        SensorEndUtc = SensorEndUtc,
        SensorDurationDays = SensorDurationDays,
        SensorEndForKey = SensorEndForKey,
        AlwaysOnTopByMonitor = new Dictionary<string, bool>(
            AlwaysOnTopByMonitor ?? new Dictionary<string, bool>(), StringComparer.OrdinalIgnoreCase),
        TargetLowMmolL = TargetLowMmolL,
        TargetHighMmolL = TargetHighMmolL
    };

    public void Sanitize()
    {
        BaseUrl = (BaseUrl ?? string.Empty).Trim();
        ApiSecret = ApiSecret ?? string.Empty;
        DiscordApplicationId = (DiscordApplicationId ?? string.Empty).Trim();
        PollSeconds = Math.Clamp(PollSeconds, 15, 3600);
        if (!double.IsFinite(SensorDurationDays) || SensorDurationDays <= 0 || SensorDurationDays > 365)
            SensorDurationDays = 15;
        XOffset = Math.Clamp(XOffset, -1000, 1000);
        YOffset = Math.Clamp(YOffset, -1000, 1000);
        WidgetWidth = Math.Clamp(WidgetWidth, 110, 260);

        // Normalize keys while retaining compatibility with settings files that
        // predate this map. A missing monitor entry intentionally means enabled.
        var normalizedTopmost = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in AlwaysOnTopByMonitor ?? new Dictionary<string, bool>())
        {
            var deviceName = (entry.Key ?? string.Empty).Trim();
            if (deviceName.Length > 0) normalizedTopmost[deviceName] = entry.Value;
        }
        AlwaysOnTopByMonitor = normalizedTopmost;

        // JSON can contain non-finite values only through programmatic settings,
        // but guard them too so drawing and persistence never receive NaN/infinity.
        TargetLowMmolL = SanitizeTarget(TargetLowMmolL, DefaultTargetLowMmolL);
        TargetHighMmolL = SanitizeTarget(TargetHighMmolL, DefaultTargetHighMmolL);
        if (TargetLowMmolL >= TargetHighMmolL)
        {
            TargetLowMmolL = DefaultTargetLowMmolL;
            TargetHighMmolL = DefaultTargetHighMmolL;
        }
    }

    public bool IsAlwaysOnTop(string deviceName) =>
        string.IsNullOrWhiteSpace(deviceName) || AlwaysOnTopByMonitor is null ||
        !AlwaysOnTopByMonitor.TryGetValue(deviceName.Trim(), out var enabled) || enabled;

    public void SetAlwaysOnTop(string deviceName, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return;
        AlwaysOnTopByMonitor ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        AlwaysOnTopByMonitor[deviceName.Trim()] = enabled;
    }

    private static double SanitizeTarget(double value, double fallback)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;
        // Physiologically useful display bounds while still permitting unusual plans.
        return Math.Clamp(value, 0.1, 50.0);
    }
}
