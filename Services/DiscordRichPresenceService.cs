using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

/// <summary>
/// Publishes glucose data through Discord's supported local Rich Presence IPC.
/// It never requests, receives, or stores a Discord user token.
/// </summary>
public sealed class DiscordRichPresenceService : IDisposable
{
    private readonly SemaphoreSlim _updateLock = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _minuteTimer;
    private NamedPipeClientStream? _pipe;
    private AppSettings _settings;
    private ReadingSnapshot _snapshot = new(Array.Empty<GlucoseReading>(), null, DateTimeOffset.UtcNow);
    private DateTimeOffset? _lastReadingTimestamp;
    private string? _lastPublishedText;
    private bool _disposed;

    public DiscordRichPresenceService(AppSettings settings)
    {
        _settings = settings.Clone();
        _minuteTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMinutes(1)
        };
        _minuteTimer.Tick += (_, _) => QueueUpdate(false);
    }

    public void Start()
    {
        _minuteTimer.Start();
        QueueUpdate(true);
    }

    public void SetSnapshot(ReadingSnapshot snapshot)
    {
        _snapshot = snapshot;
        var timestamp = snapshot.Latest?.TimestampUtc;
        var isNewReading = timestamp is not null && timestamp != _lastReadingTimestamp;
        if (isNewReading) _lastReadingTimestamp = timestamp;
        if (isNewReading) QueueUpdate(true);
    }

    public void ApplySettings(AppSettings settings)
    {
        var oldEnabled = _settings.DiscordRichPresenceEnabled;
        var oldApplicationId = _settings.DiscordApplicationId;
        _settings = settings.Clone();

        if (oldApplicationId != _settings.DiscordApplicationId)
            Disconnect();

        if (!_settings.DiscordRichPresenceEnabled)
        {
            if (oldEnabled) _ = ClearAndDisconnectAsync();
            return;
        }

        QueueUpdate(true);
    }

    private void QueueUpdate(bool force)
    {
        if (_disposed || !_settings.DiscordRichPresenceEnabled ||
            string.IsNullOrWhiteSpace(_settings.DiscordApplicationId)) return;
        _ = PublishAsync(force);
    }

    private async Task PublishAsync(bool force)
    {
        if (!await _updateLock.WaitAsync(0)) return;
        try
        {
            var latest = _snapshot.Latest;
            if (latest is null) return;

            var text = BuildPresenceText(latest, _settings.Unit, DateTimeOffset.UtcNow);
            if (!force && string.Equals(text, _lastPublishedText, StringComparison.Ordinal)) return;

            if (!await EnsureConnectedAsync(_lifetime.Token)) return;
            try
            {
                await SendActivityAsync(text, _settings.Unit, _lifetime.Token);
                _lastPublishedText = text;
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
            {
                Disconnect();
                if (await EnsureConnectedAsync(_lifetime.Token))
                {
                    await SendActivityAsync(text, _settings.Unit, _lifetime.Token);
                    _lastPublishedText = text;
                }
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch
        {
            // Discord may be closed or restarting. The minute timer/new reading will retry.
            Disconnect();
        }
        finally
        {
            _updateLock.Release();
        }
    }

    internal static string BuildPresenceText(GlucoseReading reading, GlucoseUnit unit, DateTimeOffset now)
    {
        var text = $"{GlucoseFormat.Value(reading.ValueMgDl, unit)} {reading.TrendArrow}";
        if (now - reading.TimestampUtc > TimeSpan.FromMinutes(2))
            text += " " + GlucoseFormat.Age(reading.TimestampUtc, now);
        return text;
    }

    private async Task<bool> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_pipe?.IsConnected == true) return true;
        Disconnect();

        for (var index = 0; index < 10; index++)
        {
            var candidate = new NamedPipeClientStream(
                ".", $"discord-ipc-{index}", PipeDirection.InOut,
                PipeOptions.Asynchronous);
            try
            {
                await candidate.ConnectAsync(150, cancellationToken);
                _pipe = candidate;
                await WriteFrameAsync(0, new
                {
                    v = 1,
                    client_id = _settings.DiscordApplicationId
                }, cancellationToken);
                // Wait for Discord's READY response before setting activity.
                await ReadFrameAsync(cancellationToken);
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                candidate.Dispose();
                throw;
            }
            catch
            {
                candidate.Dispose();
                _pipe = null;
            }
        }
        return false;
    }

    private async Task SendActivityAsync(string text, GlucoseUnit unit, CancellationToken cancellationToken)
    {
        await WriteFrameAsync(1, new
        {
            cmd = "SET_ACTIVITY",
            args = new
            {
                pid = Environment.ProcessId,
                activity = new
                {
                    details = text,
                    state = $"Target: {GlucoseFormat.TargetRange(_settings.TargetLowMmolL, _settings.TargetHighMmolL, unit)}",
                    instance = false
                }
            },
            nonce = Guid.NewGuid().ToString("N")
        }, cancellationToken);
        await ReadFrameAsync(cancellationToken);
    }

    private async Task ClearActivityAsync(CancellationToken cancellationToken)
    {
        await WriteFrameAsync(1, new
        {
            cmd = "SET_ACTIVITY",
            args = new { pid = Environment.ProcessId, activity = (object?)null },
            nonce = Guid.NewGuid().ToString("N")
        }, cancellationToken);
        await ReadFrameAsync(cancellationToken);
    }

    private async Task WriteFrameAsync(int opcode, object payload, CancellationToken cancellationToken)
    {
        if (_pipe?.IsConnected != true) throw new IOException("Discord is not connected.");
        var json = JsonSerializer.SerializeToUtf8Bytes(payload);
        var header = new byte[8];
        BitConverter.TryWriteBytes(header.AsSpan(0, 4), opcode);
        BitConverter.TryWriteBytes(header.AsSpan(4, 4), json.Length);
        await _pipe.WriteAsync(header, cancellationToken);
        await _pipe.WriteAsync(json, cancellationToken);
        await _pipe.FlushAsync(cancellationToken);
    }

    private async Task ReadFrameAsync(CancellationToken cancellationToken)
    {
        if (_pipe?.IsConnected != true) throw new IOException("Discord is not connected.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        var header = new byte[8];
        await ReadExactlyAsync(_pipe, header, timeout.Token);
        var length = BitConverter.ToInt32(header, 4);
        if (length is < 0 or > 1024 * 1024) throw new InvalidDataException("Invalid Discord IPC frame.");
        if (length > 0)
        {
            var payload = new byte[length];
            await ReadExactlyAsync(_pipe, payload, timeout.Token);
        }
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset), cancellationToken);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }
    }

    private async Task ClearAndDisconnectAsync()
    {
        await _updateLock.WaitAsync();
        try
        {
            if (_pipe?.IsConnected == true)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await ClearActivityAsync(timeout.Token); } catch { }
            }
            _lastPublishedText = null;
            Disconnect();
        }
        finally
        {
            _updateLock.Release();
        }
    }

    private void Disconnect()
    {
        try { _pipe?.Dispose(); } catch { }
        _pipe = null;
        _lastPublishedText = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _minuteTimer.Stop();
        _lifetime.Cancel();
        Disconnect();
        _lifetime.Dispose();
        _updateLock.Dispose();
    }
}
