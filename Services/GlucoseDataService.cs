using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

public sealed class GlucoseDataService : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly DemoGlucoseProvider _demo = new();
    private readonly JugglucoDiscoveryService _discovery;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _timer;
    private AppSettings _settings;
    private bool _refreshing;
    private bool _disposed;
    private int _consecutiveFailures;

    public ReadingSnapshot Snapshot { get; private set; } = new(Array.Empty<GlucoseReading>(), "Waiting for a reading", DateTimeOffset.UtcNow);
    public event EventHandler<ReadingSnapshot>? SnapshotChanged;
    public event Action<string>? JugglucoServerDiscovered;
    public SensorInfoStore SensorInfo { get; } = SensorInfoStore.Load();

    public GlucoseDataService(AppSettings settings)
    {
        _settings = settings.Clone();
        _discovery = new JugglucoDiscoveryService(_http);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = _settings.PollInterval };
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    public void Start()
    {
        _timer.Start();
        _ = RefreshAsync();
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings.Clone();
        _timer.Interval = _settings.PollInterval;
    }

    public async Task RefreshAsync()
    {
        if (_disposed || _refreshing) return;
        _refreshing = true;
        try
        {
            var readings = await FetchReadingsAsync(_lifetime.Token);
            if (readings.Count == 0)
                throw new InvalidDataException("No readings returned");
            SetSuccess(readings);
        }
        catch (OperationCanceledException) when (_disposed || _lifetime.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (IsConnectionFailure(ex))
        {
            if (!_settings.DemoMode && _settings.AutoDiscoverJuggluco)
            {
                PublishDiscoveryStatus();
                try
                {
                    var foundUrl = await _discovery.FindAsync(_settings.Clone(), _lifetime.Token);
                    if (!string.IsNullOrWhiteSpace(foundUrl))
                    {
                        _settings.BaseUrl = foundUrl;
                        JugglucoServerDiscovered?.Invoke(foundUrl);
                        var readings = await FetchReadingsAsync(_lifetime.Token);
                        if (readings.Count > 0)
                        {
                            SetSuccess(readings);
                            return;
                        }
                    }
                    HandleFailure("Cannot find Juggluco on the local network. Retrying automatically.");
                }
                catch (OperationCanceledException) when (_disposed || _lifetime.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception retryEx) when (IsConnectionFailure(retryEx))
                {
                    HandleFailure(FriendlyError(retryEx));
                }
            }
            else
            {
                HandleFailure(FriendlyError(ex));
            }
        }
        catch (Exception ex)
        {
            HandleFailure("Provider error: " + ex.Message);
        }
        finally
        {
            _refreshing = false;
            if (!_disposed) SnapshotChanged?.Invoke(this, Snapshot);
        }
    }

    private Task<IReadOnlyList<GlucoseReading>> FetchReadingsAsync(CancellationToken cancellationToken)
    {
        IGlucoseProvider provider = _settings.DemoMode
            ? _demo
            : new JugglucoProvider(_http, () => _settings);
        return provider.GetReadingsAsync(120, cancellationToken);
    }

    private void SetSuccess(IReadOnlyList<GlucoseReading> readings)
    {
        _consecutiveFailures = 0;
        if (!_settings.DemoMode && readings.FirstOrDefault() is { } latest)
            SensorInfo.Update(latest);
        Snapshot = new ReadingSnapshot(readings, null, DateTimeOffset.UtcNow);
    }

    private void PublishDiscoveryStatus()
    {
        var latest = Snapshot.Latest;
        if (latest is null || GlucoseFormat.IsStale(latest.TimestampUtc))
        {
            Snapshot = new ReadingSnapshot(Snapshot.Readings, "Searching the local network for Juggluco…", DateTimeOffset.UtcNow);
            SnapshotChanged?.Invoke(this, Snapshot);
        }
    }

    private void HandleFailure(string message)
    {
        _consecutiveFailures++;
        var latest = Snapshot.Latest;
        var stale = GlucoseFormat.IsStale(latest?.TimestampUtc);

        // Keep showing the last valid reading through brief Wi-Fi/server hiccups.
        var visibleError = latest is null || (_consecutiveFailures >= 2 && stale)
            ? message
            : null;
        Snapshot = new ReadingSnapshot(Snapshot.Readings, visibleError, DateTimeOffset.UtcNow);
    }

    private static bool IsConnectionFailure(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException or InvalidDataException;

    private static string FriendlyError(Exception ex)
    {
        if (ex is TaskCanceledException)
            return "Juggluco did not respond in time. Retrying automatically.";
        if (ex is HttpRequestException http && http.StatusCode is not null)
            return $"Juggluco returned HTTP {(int)http.StatusCode.Value} ({http.StatusCode.Value}). Check the server settings.";
        if (ex is HttpRequestException)
            return "Cannot reach Juggluco. Check the phone Wi-Fi and that its web server is active.";
        if (ex is InvalidDataException)
            return "Juggluco responded but returned no glucose readings.";
        return "Connection error: " + ex.Message;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _lifetime.Cancel();
        // Outstanding probes observe the cancellation token. The process is exiting,
        // so avoid disposing HttpClient underneath their asynchronous continuations.
    }
}
