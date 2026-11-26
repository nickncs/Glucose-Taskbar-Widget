using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

public sealed class DemoGlucoseProvider : IGlucoseProvider
{
    public Task<IReadOnlyList<GlucoseReading>> GetReadingsAsync(int count, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var list = new List<GlucoseReading>(Math.Min(count, 120));
        for (var i = 0; i < Math.Min(count, 120); i++)
        {
            var minutesAgo = i * 5;
            var value = 112 + Math.Sin((now.ToUnixTimeSeconds() / 900.0) - i * 0.20) * 18 + Math.Sin(i * 0.73) * 4;
            var trend = i == 0 ? "FortyFiveUp" : "Flat";
            list.Add(new GlucoseReading(value, now.AddMinutes(-minutesAgo), trend, $"demo-{i}"));
        }
        return Task.FromResult<IReadOnlyList<GlucoseReading>>(list);
    }
}
