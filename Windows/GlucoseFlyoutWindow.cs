using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Windows;

public sealed class GlucoseFlyoutWindow : Window
{
    private readonly AppCoordinator _coordinator;
    private readonly GlucoseWidgetWindow _owner;
    private readonly TextBlock _title = new();
    private readonly TextBlock _subtitle = new();
    private readonly TextBlock _status = new();
    private readonly TextBlock _sensor = new();
    private readonly Sparkline _graph = new();
    private readonly TextBlock _zoomHint = new();
    private readonly DispatcherTimer _clock = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    private static readonly TimeSpan?[] ZoomRanges =
    {
        TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2),
        TimeSpan.FromHours(4), TimeSpan.FromHours(6), TimeSpan.FromHours(10), null
    };
    private int _zoomIndex = 4; // A useful default without hiding the longer history.

    public GlucoseFlyoutWindow(AppCoordinator coordinator, GlucoseWidgetWindow owner)
    {
        _coordinator = coordinator; _owner = owner;
        Width = 380; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ShowActivated = true;
        Deactivated += (_, _) => _coordinator.CloseFlyout(this);
        PreviewMouseWheel += OnPreviewMouseWheel;
        BuildView();
        _clock.Tick += (_, _) => Render(_coordinator.Data.Snapshot);
        _clock.Start();
        Loaded += (_, _) => { Position(); Activate(); Focus(); };
        SizeChanged += (_, _) => { if (IsLoaded) Position(); };
        Closed += (_, _) => _clock.Stop();
    }

    private void BuildView()
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(250, 24, 31, 43)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(190, 88, 103, 125)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14)
        };
        var panel = new StackPanel();
        _title.FontSize = 25; _title.FontWeight = FontWeights.SemiBold; _title.Foreground = Brushes.White;
        _subtitle.FontSize = 12; _subtitle.Foreground = new SolidColorBrush(Color.FromRgb(192, 203, 217));
        _graph.Height = 142; _graph.ShowAxes = true; _graph.Margin = new Thickness(0, 12, 0, 3);
        _zoomHint.FontSize = 10; _zoomHint.Foreground = new SolidColorBrush(Color.FromRgb(155, 171, 191));
        _status.FontSize = 12;
        _status.TextWrapping = TextWrapping.Wrap;
        _status.LineHeight = 16;
        _status.Margin = new Thickness(0, 4, 0, 0);
        _status.Foreground = new SolidColorBrush(Color.FromRgb(192, 203, 217));
        _sensor.FontSize = 12;
        _sensor.LineHeight = 17;
        _sensor.TextWrapping = TextWrapping.Wrap;
        _sensor.Margin = new Thickness(0, 9, 0, 0);
        _sensor.Foreground = new SolidColorBrush(Color.FromRgb(192, 203, 217));
        panel.Children.Add(_title); panel.Children.Add(_subtitle); panel.Children.Add(_graph); panel.Children.Add(_zoomHint); panel.Children.Add(_status); panel.Children.Add(_sensor);
        border.Child = new ScrollViewer
        {
            Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Content = border;
    }

    public void RenderForCoordinator() => Render(_coordinator.Data.Snapshot);

    private void Render(ReadingSnapshot snapshot)
    {
        var latest = snapshot.Latest;
        var settings = _coordinator.Settings;
        var age = GlucoseFormat.Age(latest?.TimestampUtc);
        var stale = GlucoseFormat.IsStale(latest?.TimestampUtc);
        var outsideTarget = latest is not null && GlucoseFormat.IsOutsideTarget(latest.ValueMgDl, settings.TargetLowMmolL, settings.TargetHighMmolL);
        var target = GlucoseFormat.TargetRange(settings.TargetLowMmolL, settings.TargetHighMmolL, settings.Unit);
        _title.Text = latest is null ? "No reading" : $"{GlucoseFormat.Value(latest.ValueMgDl, settings.Unit)} {GlucoseFormat.UnitLabel(settings.Unit)}  {latest.TrendArrow}";
        _title.Foreground = outsideTarget ? Brushes.IndianRed : Brushes.White;
        _subtitle.Text = latest is null ? "Waiting for glucose data" : $"{age} • trend {latest.TrendArrow}";
        var state = snapshot.Error is not null
            ? snapshot.Error
            : stale
                ? "Stale reading — check the Juggluco connection"
                : settings.DemoMode ? "Demo data • updates automatically" : "Live • updates automatically";
        _status.Text = $"{state} • Target {target}";
        _status.Foreground = snapshot.Error is not null || stale ? Brushes.Orange : new SolidColorBrush(Color.FromRgb(192, 203, 217));
        var info = _coordinator.Data.SensorInfo;
        // Old v11 caches can contain raw metadata without the parsed start.
        var start = info.StartUtc ?? (info.LastReadingUtc is { } lastReading
            ? SensorTiming.ParseStart(info.JugglucoStatus, lastReading, TimeZoneInfo.Local) : null);
        var effectiveEnd = start?.AddDays(settings.SensorDurationDays) ?? settings.SensorEndUtc;
        _sensor.Text = start is { } sensorStart
            ? SensorTiming.Format(sensorStart, settings.SensorDurationDays, DateTimeOffset.UtcNow)
            : SensorEndDisplay.Format(settings.SensorEndUtc, settings.SensorEndForKey, info.Key, DateTimeOffset.UtcNow);
        if (start is null && settings.SensorEndUtc is null)
            _sensor.Text = "Estimated end unavailable — no valid sensor start received.\nCheck phone/PC time zones, or set a manual end in Settings.";
        if (settings.DemoMode) _sensor.Text += "\nSaved real-sensor information (not demo).";
        else if (stale || snapshot.Error is not null)
            _sensor.Text += "\nSaved information — expiry alone cannot confirm why data stopped.";
        _sensor.Foreground = effectiveEnd <= DateTimeOffset.UtcNow ||
            (start is null && !string.IsNullOrEmpty(settings.SensorEndForKey) && !string.IsNullOrEmpty(info.Key) && settings.SensorEndForKey != info.Key)
            ? Brushes.Orange : new SolidColorBrush(Color.FromRgb(192, 203, 217));
        var selectedRange = ZoomRanges[_zoomIndex];
        var graphReadings = Sparkline.FilterByTime(snapshot.Readings, selectedRange);
        _graph.Update(graphReadings, settings.Unit, settings.TargetLowMmolL, settings.TargetHighMmolL, Brushes.LightSkyBlue);
        _zoomHint.Text = $"{ZoomLabel(selectedRange)} • scroll to zoom";
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var next = _zoomIndex + (e.Delta < 0 ? 1 : -1);
        if (next >= 0 && next < ZoomRanges.Length) _zoomIndex = next;
        Render(_coordinator.Data.Snapshot);
        e.Handled = true;
    }

    private static string ZoomLabel(TimeSpan? range)
    {
        if (range is null) return "All available";
        return range.Value < TimeSpan.FromHours(1)
            ? $"Last {range.Value.TotalMinutes:0} minutes"
            : $"Last {range.Value.TotalHours:0} {(range.Value.TotalHours == 1 ? "hour" : "hours")}";
    }

    private void Position()
    {
        var area = WindowSizing.WorkingArea(_owner);
        MaxHeight = Math.Max(1, area.Height - 16);
        MaxWidth = Math.Max(1, area.Width - 16);
        var height = ActualHeight;
        var width = ActualWidth;
        Left = Math.Clamp(_owner.Left, area.Left + 8, Math.Max(area.Left + 8, area.Right - width - 8));
        var above = _owner.Top - height - 6;
        var desired = above >= area.Top + 8 ? above : _owner.Top + _owner.ActualHeight + 6;
        Top = Math.Clamp(desired, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - height - 8));
    }
}
