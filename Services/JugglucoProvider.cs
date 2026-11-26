using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

/// <summary>Reads the compatible Nightscout/Juggluco SGV JSON endpoint without depending on a client SDK.</summary>
public sealed class JugglucoProvider : IGlucoseProvider
{
    private readonly HttpClient _http;
    private readonly Func<AppSettings> _settings;

    public JugglucoProvider(HttpClient http, Func<AppSettings> settings)
    {
        _http = http;
        _settings = settings;
    }

    public async Task<IReadOnlyList<GlucoseReading>> GetReadingsAsync(int count, CancellationToken cancellationToken)
    {
        var settings = _settings();
        if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var baseUri))
            throw new InvalidOperationException("The Juggluco server URL is not a valid absolute URL.");

        var builder = new UriBuilder(baseUri);
        var basePath = builder.Path.TrimEnd('/');
        builder.Path = basePath + "/api/v1/entries/sgv.json";
        builder.Query = $"count={Math.Clamp(count, 1, 120)}&sensor=true";
        using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        // Juggluco's lightweight phone server can leave an idle keep-alive connection unusable.
        // A fresh connection per poll avoids later requests hanging on a stale socket.
        request.Headers.ConnectionClose = true;
        if (!string.IsNullOrWhiteSpace(settings.ApiSecret))
        {
            request.Headers.TryAddWithoutValidation("API-SECRET", settings.ApiSecret.Trim());
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + settings.ApiSecret.Trim());
        }

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var result = new List<GlucoseReading>();
        foreach (var item in Entries(document.RootElement))
        {
            if (TryRead(item, out var reading)) result.Add(reading);
        }
        return result.OrderByDescending(x => x.TimestampUtc).Take(count).ToList();
    }

    private static IEnumerable<JsonElement> Entries(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray()) yield return item;
            yield break;
        }
        if (root.ValueKind != JsonValueKind.Object) yield break;
        foreach (var key in new[] { "entries", "sgv", "data", "results" })
        {
            if (TryProperty(root, key, out var child))
            {
                foreach (var item in Entries(child)) yield return item;
                yield break;
            }
        }
        yield return root;
    }

    private static bool TryRead(JsonElement item, out GlucoseReading reading)
    {
        reading = default!;
        if (item.ValueKind != JsonValueKind.Object) return false;
        var value = Number(item, "sgv") ?? Number(item, "glucose") ?? Number(item, "value");
        if (value is null || !double.IsFinite(value.Value) || value <= 0 || value > 1000) return false;

        var timestamp = Date(item, "date") ?? Date(item, "dateString") ?? Date(item, "timestamp") ?? Date(item, "time") ?? DateTimeOffset.UtcNow;
        var trend = Text(item, "trend") ?? Text(item, "direction") ?? Text(item, "trendArrow") ?? "Flat";
        var id = Text(item, "_id") ?? Text(item, "id");
        reading = new GlucoseReading(value.Value, timestamp, trend, id, Text(item, "sensor_status"));
        return true;
    }

    private static bool TryProperty(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var property in obj.EnumerateObject())
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) { value = property.Value; return true; }
        value = default;
        return false;
    }

    private static string? Text(JsonElement obj, string name)
    {
        if (!TryProperty(obj, name, out var value)) return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }

    private static double? Number(JsonElement obj, string name)
    {
        if (!TryProperty(obj, name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return number;
        return null;
    }

    private static DateTimeOffset? Date(JsonElement obj, string name)
    {
        if (!TryProperty(obj, name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
        {
            try
            {
                var milliseconds = number > 100_000_000_000 ? number : number * 1000;
                return DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds);
            }
            catch (ArgumentOutOfRangeException) { return null; }
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var numeric))
            {
                try
                {
                    var milliseconds = numeric > 100_000_000_000 ? numeric : numeric * 1000;
                    return DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds);
                }
                catch (ArgumentOutOfRangeException) { return null; }
            }
            if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)) return parsed.ToUniversalTime();
        }
        return null;
    }
}
