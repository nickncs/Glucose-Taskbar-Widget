using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using GlucoseTaskbarWidget.Models;
using GlucoseTaskbarWidget.Services;

namespace GlucoseTaskbarWidget.Windows;

public sealed class GlucoseWidgetWindow : Window
{
    private readonly AppCoordinator _coordinator;
    private readonly Forms.Screen _screen;
    private readonly TextBlock _value = new();
    private readonly TextBlock _arrow = new();
    private readonly TextBlock _age = new();
    private readonly Sparkline _sparkline = new();
    private readonly Border _border = new();
    private readonly DispatcherTimer _clock = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _topmostGuard = new(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(500) };
    private ReadingSnapshot _snapshot = new(Array.Empty<GlucoseReading>(), "Waiting", DateTimeOffset.UtcNow);
    private bool _alwaysOnTop;

    public string MonitorDeviceName => _screen.DeviceName;

    public GlucoseWidgetWindow(AppCoordinator coordinator, Forms.Screen screen)
    {
        _coordinator = coordinator;
        _screen = screen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        _alwaysOnTop = coordinator.Settings.IsAlwaysOnTop(_screen.DeviceName);
        Topmost = _alwaysOnTop;
        ShowActivated = false;
        Focusable = false;
        Width = coordinator.Settings.WidgetWidth;
        Height = 44;
        Cursor = System.Windows.Input.Cursors.Hand;
        BuildView();
        MouseLeftButtonUp += (_, _) => _coordinator.ToggleFlyout(this);
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            OpenWidgetMenu();
        };
        SourceInitialized += (_, _) =>
        {
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source?.AddHook(WndProc);
            Position();
            ReassertTopmost();
        };
        _clock.Tick += (_, _) => Render(_snapshot);
        _topmostGuard.Tick += (_, _) => ReassertTopmost();
        _clock.Start();
        if (_alwaysOnTop) _topmostGuard.Start();
    }

    private void BuildView()
    {
        _border.Background = new SolidColorBrush(Color.FromArgb(243, 27, 35, 48));
        _border.BorderBrush = new SolidColorBrush(Color.FromArgb(145, 74, 85, 104));
        _border.BorderThickness = new Thickness(1);
        _border.CornerRadius = new CornerRadius(7);
        _border.Padding = new Thickness(7, 2, 7, 2);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(11) });

        var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _value.FontSize = 17; _value.FontWeight = FontWeights.SemiBold; _value.Foreground = Brushes.White; _value.VerticalAlignment = VerticalAlignment.Center;
        _arrow.FontSize = 18; _arrow.Margin = new Thickness(5, -1, 0, 0); _arrow.VerticalAlignment = VerticalAlignment.Center;
        stack.Children.Add(_value); stack.Children.Add(_arrow);
        Grid.SetColumn(stack, 0); Grid.SetRow(stack, 0); grid.Children.Add(stack);

        _age.FontSize = 10; _age.Foreground = new SolidColorBrush(Color.FromRgb(186, 198, 214));
        Grid.SetColumn(_age, 0); Grid.SetRow(_age, 1); grid.Children.Add(_age);
        _sparkline.Height = 31; _sparkline.Width = 46; _sparkline.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_sparkline, 1); Grid.SetRowSpan(_sparkline, 2); grid.Children.Add(_sparkline);
        _border.Child = grid;
        Content = _border;
    }

    protected override void OnClosed(EventArgs e)
    {
        _clock.Stop();
        _topmostGuard.Stop();
        base.OnClosed(e);
    }

    public void SetSnapshot(ReadingSnapshot snapshot)
    {
        _snapshot = snapshot;
        Render(snapshot);
    }

    public void ApplySettings()
    {
        Width = _coordinator.Settings.WidgetWidth;
        Position();
        Render(_snapshot);
    }

    public void ApplyAlwaysOnTop(bool enabled)
    {
        _alwaysOnTop = enabled;
        Topmost = enabled;
        if (enabled)
        {
            _topmostGuard.Start();
            ReassertTopmost();
        }
        else
        {
            _topmostGuard.Stop();
        }
    }

    private void OpenWidgetMenu()
    {
        var menu = new ContextMenu();

        var settings = new MenuItem { Header = "Settings" };
        settings.Click += (_, _) => _coordinator.ShowSettings();

        var demo = new MenuItem
        {
            Header = "Demo mode",
            IsCheckable = true,
            IsChecked = _coordinator.Settings.DemoMode
        };
        demo.Click += (_, _) =>
        {
            var updated = _coordinator.Settings.Clone();
            updated.DemoMode = demo.IsChecked;
            _coordinator.ApplySettings(updated);
        };

        var refresh = new MenuItem { Header = "Refresh widgets" };
        refresh.Click += async (_, _) => await _coordinator.Data.RefreshAsync();

        var alwaysOnTop = new MenuItem
        {
            Header = "Always on top",
            IsCheckable = true,
            IsChecked = _alwaysOnTop
        };
        alwaysOnTop.Click += (_, _) => _coordinator.SetWidgetAlwaysOnTop(this, alwaysOnTop.IsChecked);

        var exit = new MenuItem { Header = "Exit" };
        exit.Click += (_, _) => _coordinator.Exit();

        menu.Items.Add(settings);
        menu.Items.Add(demo);
        menu.Items.Add(refresh);
        menu.Items.Add(alwaysOnTop);
        menu.Items.Add(new Separator());
        menu.Items.Add(exit);
        menu.PlacementTarget = this;
        menu.IsOpen = true;
    }

    public void Position()
    {
        var area = _screen.WorkingArea;
        Left = area.Right - Width - _coordinator.Settings.XOffset;
        // WorkingArea.Bottom is the upper edge of the bottom taskbar on typical Windows 11 setups.
        // Place the overlay into that taskbar strip rather than consuming app working area.
        Top = area.Bottom + _coordinator.Settings.YOffset;
    }

    private void Render(ReadingSnapshot snapshot)
    {
        var latest = snapshot.Latest;
        var stale = GlucoseFormat.IsStale(latest?.TimestampUtc);
        var error = snapshot.HasError;
        var settings = _coordinator.Settings;
        var outsideTarget = latest is not null && GlucoseFormat.IsOutsideTarget(latest.ValueMgDl, settings.TargetLowMmolL, settings.TargetHighMmolL);
        _value.Text = latest is null ? "--" : GlucoseFormat.Value(latest.ValueMgDl, settings.Unit);
        _arrow.Text = latest is null ? "" : latest.TrendArrow;
        _age.Text = error && latest is null ? "offline" : GlucoseFormat.Age(latest?.TimestampUtc);
        _age.Foreground = error || stale ? new SolidColorBrush(Color.FromRgb(255, 183, 77)) : new SolidColorBrush(Color.FromRgb(186, 198, 214));
        _value.Foreground = outsideTarget ? Brushes.IndianRed : error || stale ? new SolidColorBrush(Color.FromRgb(255, 205, 105)) : Brushes.White;
        _arrow.Foreground = latest is null ? Brushes.Gray : outsideTarget ? Brushes.IndianRed : latest.TrendArrow is "↑" or "⇈" or "↗" ? Brushes.LightGreen : latest.TrendArrow is "↓" or "⇊" or "↘" ? Brushes.Salmon : Brushes.LightGray;
        // Warning state belongs in the text/status; target violations remain red in the graph.
        var compactReadings = Sparkline.FilterByTime(snapshot.Readings, TimeSpan.FromHours(1));
        _sparkline.Update(compactReadings, settings.Unit, settings.TargetLowMmolL, settings.TargetHighMmolL, Brushes.LightSkyBlue);
        ToolTip = null;
    }

    private void ReassertTopmost()
    {
        if (!_alwaysOnTop || !IsVisible) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;

        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOMOVE = 0x0002;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_SHOWWINDOW = 0x0040;
        SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0,
            SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_MOUSEACTIVATE = 0x0021;
        const int WM_DPICHANGED = 0x02E0;
        const int MA_NOACTIVATE = 3;
        if (message == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(MA_NOACTIVATE); }
        if (message == WM_DPICHANGED) Dispatcher.BeginInvoke(new Action(Position));
        return IntPtr.Zero;
    }
}
