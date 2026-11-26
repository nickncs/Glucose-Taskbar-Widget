using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using GlucoseTaskbarWidget.Models;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using Control = System.Windows.Controls.Control;
using TextBox = System.Windows.Controls.TextBox;

namespace GlucoseTaskbarWidget.Windows;

public sealed class SettingsWindow : Window
{
    private readonly AppCoordinator _coordinator;
    private readonly TextBox _url = new();
    private readonly TextBox _port = new();
    private readonly PasswordBox _secret = new();
    private readonly ComboBox _units = new();
    private readonly TextBox _poll = new();
    private readonly TextBox _x = new();
    private readonly TextBox _y = new();
    private readonly TextBox _width = new();
    private readonly TextBox _targetLow = new();
    private readonly TextBox _targetHigh = new();
    private readonly CheckBox _demo = new();
    private readonly CheckBox _startup = new();
    private readonly CheckBox _autoDiscover = new();
    private readonly CheckBox _discordPresence = new();
    private readonly TextBox _discordApplicationId = new();
    private readonly TextBox _sensorEnd = new();
    private readonly TextBox _sensorDuration = new();
    private bool _sensorEndEdited;
    private Grid _settingsGrid = null!;
    private readonly List<(UIElement Element, int Row, int Column)> _settingsCells = new();
    private readonly Dictionary<string, CheckBox> _alwaysOnTopByMonitor = new(StringComparer.OrdinalIgnoreCase);

    public SettingsWindow(AppCoordinator coordinator)
    {
        _coordinator = coordinator;
        Title = "Glucose widget settings"; Width = 940; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        BuildView(); LoadValues();
        _sensorEnd.TextChanged += (_, _) => _sensorEndEdited = true;
        SourceInitialized += (_, _) => FitToScreen();
        SourceInitialized += (_, _) => NativeWindowTheme.ApplyDarkTitleBar(this);
        Loaded += (_, _) => FitToScreen();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(FitToScreen));
        SizeChanged += (_, _) => { if (IsLoaded) KeepOnScreen(); };
    }

    private void BuildView()
    {
        var root = new DockPanel { Margin = new Thickness(18) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Save", Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
        cancel.Click += (_, _) => Close(); save.Click += (_, _) => SaveValues();
        buttons.Children.Add(cancel); buttons.Children.Add(save); DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var grid = new Grid();
        _settingsGrid = grid;
        for (var i = 0; i < 18; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        AddRow(grid, 0, "Juggluco phone address", _url, "IP address only; for example 192.168.1.50");
        AddRow(grid, 1, "Juggluco port", _port, "Normally 17580; discovery keeps this port unchanged");
        AddRow(grid, 2, "API secret (optional)", _secret, "");
        _units.ItemsSource = new[] { GlucoseUnit.MgDl, GlucoseUnit.MmolL }; AddRow(grid, 3, "Display units", _units, "");
        AddRow(grid, 4, "Poll interval (seconds)", _poll, "15–3600");
        AddRow(grid, 5, "X offset (pixels)", _x, "Right-side taskbar placement");
        AddRow(grid, 6, "Y offset (pixels)", _y, "Negative moves up");
        AddRow(grid, 7, "Widget width (pixels)", _width, "110–260");
        AddRow(grid, 8, "Target low (mmol/L)", _targetLow, "Lower boundary; e.g. 3.9");
        AddRow(grid, 9, "Target high (mmol/L)", _targetHigh, "Upper boundary; e.g. 10.0");
        _autoDiscover.Content = "Automatically find Juggluco if its IP changes";
        _autoDiscover.Foreground = Brushes.White;
        AddRow(grid, 10, "Connection recovery", _autoDiscover, "Scans the local network; API secrets are never sent to unknown devices");
        _discordPresence.Content = "Display glucose as Discord Rich Presence";
        _discordPresence.Foreground = Brushes.White;
        AddRow(grid, 11, "Discord", _discordPresence, "Visible to people allowed to see your activity; no password or user token is required");
        AddRow(grid, 12, "Discord application ID", _discordApplicationId, "Application ID from discord.com/developers/applications");
        var monitorOptions = new StackPanel { Margin = new Thickness(0, 7, 0, 4) };
        var monitorNumber = 1;
        foreach (var screen in Forms.Screen.AllScreens)
        {
            var checkBox = new CheckBox
            {
                Content = $"Monitor {monitorNumber}{(screen.Primary ? " (primary)" : "")} — {screen.DeviceName}",
                Foreground = Brushes.White,
                Margin = new Thickness(0, 2, 0, 2)
            };
            _alwaysOnTopByMonitor[screen.DeviceName] = checkBox;
            monitorOptions.Children.Add(checkBox);
            monitorNumber++;
        }
        AddRow(grid, 13, "Always on top", monitorOptions, "Set independently for each connected monitor");
        _startup.Content = "Start automatically with Windows"; _startup.Foreground = Brushes.White; _startup.Margin = new Thickness(0, 8, 0, 2); Grid.SetRow(_startup, 14); Grid.SetColumn(_startup, 1); grid.Children.Add(_startup);
        _demo.Content = "Use demo data (runs immediately)"; _demo.Foreground = Brushes.White; _demo.Margin = new Thickness(0, 4, 0, 8); Grid.SetRow(_demo, 15); Grid.SetColumn(_demo, 1); grid.Children.Add(_demo);
        var sensorOptions = new StackPanel();
        sensorOptions.Children.Add(_sensorEnd);
        var confirmLabel = new TextBlock { Text = "Use date for latest sensor", TextWrapping = TextWrapping.Wrap };
        var confirmSensor = new Button { Content = confirmLabel, Margin = new Thickness(0, 4, 0, 0), Padding = new Thickness(4) };
        confirmSensor.Click += (_, _) =>
        {
            _sensorEndEdited = true;
            confirmLabel.Text = "Will apply to latest sensor on Save";
        };
        sensorOptions.Children.Add(confirmSensor);
        AddRow(grid, 16, "Manual end fallback", sensorOptions,
            "Copy from Juggluco: dd/MM/yyyy HH:mm.\nManual date; leave blank to clear. Confirm for each new sensor.");
        AddRow(grid, 17, "Sensor duration (days)", _sensorDuration,
            "Used with Juggluco's sensor start; e.g. 15 days.\nPhone and PC must use the same time zone.\nAutomatic estimate takes priority over manual fallback.");
        foreach (UIElement element in grid.Children)
            _settingsCells.Add((element, Grid.GetRow(element), Grid.GetColumn(element)));
        // CheckBox strings do not wrap by default, even inside a constrained grid.
        foreach (var check in new[] { _autoDiscover, _discordPresence, _startup, _demo }.Concat(_alwaysOnTopByMonitor.Values))
            check.Content = new TextBlock { Text = check.Content?.ToString(), TextWrapping = TextWrapping.Wrap };
        scroll.Content = grid; root.Children.Add(scroll); Content = root;
        Background = new SolidColorBrush(Color.FromRgb(35, 42, 55)); Foreground = Brushes.White;
    }

    private static void AddRow(Grid grid, int row, string label, FrameworkElement control, string hint)
    {
        var labelBlock = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 9, 10, 0), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Top };
        Grid.SetRow(labelBlock, row); Grid.SetColumn(labelBlock, 0); grid.Children.Add(labelBlock);
        var panel = new StackPanel(); control.Margin = new Thickness(0, 5, 0, 0); panel.Children.Add(control);
        if (!string.IsNullOrWhiteSpace(hint)) panel.Children.Add(new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(170, 181, 198)) });
        Grid.SetRow(panel, row); Grid.SetColumn(panel, 1); grid.Children.Add(panel);
    }

    private void FitToScreen()
    {
        var area = WindowSizing.WorkingArea(this);
        MaxWidth = Math.Max(1, area.Width - 32);
        MaxHeight = Math.Max(1, area.Height - 32);
        Width = Math.Min(940, MaxWidth);
        var twoColumns = Width >= 860;
        foreach (var cell in _settingsCells)
            if (VisualTreeHelper.GetParent(cell.Element) is Grid parent) parent.Children.Remove(cell.Element);
        _settingsGrid.Children.Clear();
        _settingsGrid.RowDefinitions.Clear();
        _settingsGrid.ColumnDefinitions.Clear();
        _settingsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        if (twoColumns)
        {
            _settingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            _settingsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        }
        var leftGrid = CreateSettingsColumn();
        var rightGrid = twoColumns ? CreateSettingsColumn() : leftGrid;
        _settingsGrid.Children.Add(leftGrid);
        if (twoColumns)
        {
            Grid.SetColumn(rightGrid, 2);
            _settingsGrid.Children.Add(rightGrid);
        }
        foreach (var cell in _settingsCells)
        {
            var right = twoColumns && cell.Row >= 10;
            Grid.SetRow(cell.Element, right ? cell.Row - 10 : cell.Row);
            Grid.SetColumn(cell.Element, cell.Column);
            (right ? rightGrid : leftGrid).Children.Add(cell.Element);
        }
        if (IsLoaded) Dispatcher.BeginInvoke(new Action(KeepOnScreen));
    }

    private static Grid CreateSettingsColumn()
    {
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Top };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var row = 0; row < 18; row++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        return grid;
    }

    private void KeepOnScreen()
    {
        var area = WindowSizing.WorkingArea(this);
        Left = Math.Clamp(Left, area.Left + 16, Math.Max(area.Left + 16, area.Right - ActualWidth - 16));
        Top = Math.Clamp(Top, area.Top + 16, Math.Max(area.Top + 16, area.Bottom - ActualHeight - 16));
    }

    private void LoadValues()
    {
        var s = _coordinator.Settings;
        if (Uri.TryCreate(s.BaseUrl, UriKind.Absolute, out var serverUri))
        {
            _url.Text = serverUri.Host;
            _port.Text = serverUri.Port.ToString(CultureInfo.CurrentCulture);
        }
        else
        {
            _url.Text = s.BaseUrl;
            _port.Text = "17580";
        }
        _secret.Password = s.ApiSecret; _units.SelectedItem = s.Unit;
        _autoDiscover.IsChecked = s.AutoDiscoverJuggluco;
        _discordPresence.IsChecked = s.DiscordRichPresenceEnabled;
        _discordApplicationId.Text = s.DiscordApplicationId;
        _poll.Text = s.PollSeconds.ToString(CultureInfo.CurrentCulture); _x.Text = s.XOffset.ToString(CultureInfo.CurrentCulture); _y.Text = s.YOffset.ToString(CultureInfo.CurrentCulture); _width.Text = s.WidgetWidth.ToString(CultureInfo.CurrentCulture);
        _targetLow.Text = s.TargetLowMmolL.ToString("0.0##", CultureInfo.CurrentCulture);
        _targetHigh.Text = s.TargetHighMmolL.ToString("0.0##", CultureInfo.CurrentCulture);
        foreach (var entry in _alwaysOnTopByMonitor)
            entry.Value.IsChecked = s.IsAlwaysOnTop(entry.Key);
        _startup.IsChecked = s.StartWithWindows;
        _demo.IsChecked = s.DemoMode;
        _sensorEnd.Text = s.SensorEndUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;
        _sensorDuration.Text = s.SensorDurationDays.ToString("0.###", CultureInfo.CurrentCulture);
    }

    private void SaveValues()
    {
        if (!int.TryParse(_port.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var port) || port is < 1 or > 65535 ||
            !int.TryParse(_poll.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var poll) ||
            !int.TryParse(_x.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var x) ||
            !int.TryParse(_y.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var y) ||
            !int.TryParse(_width.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var width))
        {
            MessageBox.Show(this, "Port, poll interval, and offsets must be valid whole numbers.", "Check settings", MessageBoxButton.OK, MessageBoxImage.Warning); return;
        }

        if (!TryParseDecimal(_targetLow.Text, out var low) || !TryParseDecimal(_targetHigh.Text, out var high))
        {
            MessageBox.Show(this, "Target low and high must be decimal numbers in mmol/L (for example, 3.9 and 10.0).", "Check settings", MessageBoxButton.OK, MessageBoxImage.Warning); return;
        }
        if (low <= 0 || high <= 0 || low >= high)
        {
            MessageBox.Show(this, "Target low must be greater than zero and lower than target high.", "Check target range", MessageBoxButton.OK, MessageBoxImage.Warning); return;
        }

        if (!TryBuildServerUrl(_url.Text, port, _coordinator.Settings.BaseUrl, out var serverUrl))
        {
            MessageBox.Show(this, "Enter a valid phone IP address or host name without the port.", "Check Juggluco address", MessageBoxButton.OK, MessageBoxImage.Warning); return;
        }

        var discordId = (_discordApplicationId.Text ?? string.Empty).Trim();
        if (_discordPresence.IsChecked == true &&
            (discordId.Length is < 17 or > 20 || discordId.Any(character => !char.IsDigit(character))))
        {
            MessageBox.Show(this, "Enter the numeric Application ID from the Discord Developer Portal before enabling Rich Presence.", "Check Discord settings", MessageBoxButton.OK, MessageBoxImage.Warning); return;
        }

        if (!TryParseDecimal(_sensorDuration.Text, out var durationDays) || durationDays <= 0 || durationDays > 365)
        {
            MessageBox.Show(this, "Enter a sensor duration greater than zero and at most 365 days (for example, 15).", "Check sensor duration", MessageBoxButton.OK, MessageBoxImage.Warning); return;
        }

        DateTimeOffset? sensorEnd = null;
        if (!string.IsNullOrWhiteSpace(_sensorEnd.Text))
        {
            if (!DateTime.TryParseExact(_sensorEnd.Text.Trim(), "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var localEnd) || TimeZoneInfo.Local.IsInvalidTime(localEnd) || TimeZoneInfo.Local.IsAmbiguousTime(localEnd))
            {
                MessageBox.Show(this, "Enter the sensor end in local time as dd/MM/yyyy HH:mm (for example, 30/11/2026 18:30), or leave it blank. Avoid the ambiguous or skipped hour when clocks change.", "Check sensor end date", MessageBoxButton.OK, MessageBoxImage.Warning); return;
            }
            sensorEnd = new DateTimeOffset(localEnd, TimeZoneInfo.Local.GetUtcOffset(localEnd)).ToUniversalTime();
        }

        var s = _coordinator.Settings.Clone();
        s.SensorDurationDays = (double)durationDays;
        // Preserve a previous binding on unrelated saves. Changing the date explicitly
        // associates it with the latest observed real sensor (if identity is available).
        if (sensorEnd != s.SensorEndUtc || _sensorEndEdited || string.IsNullOrEmpty(s.SensorEndForKey))
            s.SensorEndForKey = sensorEnd is null ? string.Empty : _coordinator.Data.SensorInfo.Key;
        s.SensorEndUtc = sensorEnd;
        s.BaseUrl = serverUrl; s.ApiSecret = _secret.Password;
        s.AutoDiscoverJuggluco = _autoDiscover.IsChecked == true;
        s.DiscordRichPresenceEnabled = _discordPresence.IsChecked == true;
        s.DiscordApplicationId = discordId;
        s.Unit = _units.SelectedItem is GlucoseUnit unit ? unit : GlucoseUnit.MmolL;
        s.PollSeconds = poll; s.XOffset = x; s.YOffset = y; s.WidgetWidth = width;
        s.TargetLowMmolL = (double)low; s.TargetHighMmolL = (double)high; s.DemoMode = _demo.IsChecked == true; s.StartWithWindows = _startup.IsChecked == true;
        foreach (var entry in _alwaysOnTopByMonitor)
            s.SetAlwaysOnTop(entry.Key, entry.Value.IsChecked == true);
        s.Sanitize();
        _coordinator.ApplySettings(s); Close();
    }

    private static bool TryBuildServerUrl(string addressText, int port, string previousUrl, out string serverUrl)
    {
        serverUrl = string.Empty;
        var address = (addressText ?? string.Empty).Trim();
        if (Uri.TryCreate(address, UriKind.Absolute, out var enteredUri)) address = enteredUri.Host;
        if (address.Length == 0 || address.Contains('/') || address.Contains('\\') || Uri.CheckHostName(address) == UriHostNameType.Unknown)
            return false;

        var scheme = Uri.TryCreate(previousUrl, UriKind.Absolute, out var previous) && previous.Scheme == Uri.UriSchemeHttps
            ? Uri.UriSchemeHttps
            : Uri.UriSchemeHttp;
        serverUrl = new UriBuilder(scheme, address, port).Uri.GetLeftPart(UriPartial.Authority);
        return true;
    }

    private static bool TryParseDecimal(string text, out decimal value)
    {
        const NumberStyles styles = NumberStyles.Float;
        if (decimal.TryParse(text, styles, CultureInfo.CurrentCulture, out value)) return true;
        return decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out value);
    }
}
