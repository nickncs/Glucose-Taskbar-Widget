using System.Text.Json;
using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

// Kept separately from glucose history and settings. Never populated by demo data.
public sealed class SensorInfoStore
{
    public string Key { get; set; } = string.Empty;
    public string? JugglucoStatus { get; set; }
    public DateTimeOffset? LastReadingUtc { get; set; }
    public DateTimeOffset? StartUtc { get; set; }

    private static string CachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GlucoseTaskbarWidget", "last-sensor.json");

    public static string SensorKey(string? readingId)
    {
        if (string.IsNullOrWhiteSpace(readingId)) return string.Empty;
        var separator = readingId.LastIndexOf('#');
        return separator > 0 ? readingId[..separator] : string.Empty;
    }

    public static SensorInfoStore Load()
    {
        try { return JsonSerializer.Deserialize<SensorInfoStore>(File.ReadAllText(CachePath)) ?? new(); }
        catch { return new(); }
    }

    public void Update(GlucoseReading reading)
    {
        // Do not let an older history response replace metadata for a newer reading.
        if (LastReadingUtc is not null && reading.TimestampUtc < LastReadingUtc) return;
        var key = SensorKey(reading.SourceId);
        var status = reading.SensorStatus;
        var sameSensor = key.Length > 0 && key == Key;
        var parsedStart = SensorTiming.ParseStart(status, reading.TimestampUtc, TimeZoneInfo.Local);
        // Missing metadata must not erase a verified cached start for the same sensor.
        // A new/unknown sensor must never inherit another sensor's start.
        StartUtc = parsedStart ?? (sameSensor ? StartUtc : null);
        if (status is null && sameSensor) status = JugglucoStatus;
        var changed = key != Key || status != JugglucoStatus || reading.TimestampUtc != LastReadingUtc;
        if (!changed) return;
        JugglucoStatus = status;
        Key = key;
        LastReadingUtc = reading.TimestampUtc;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            File.WriteAllText(CachePath + ".tmp", JsonSerializer.Serialize(this));
            File.Move(CachePath + ".tmp", CachePath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A cache write failure must not interrupt live glucose updates.
        }
    }
}
