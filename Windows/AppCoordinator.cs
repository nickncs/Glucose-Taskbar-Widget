using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using GlucoseTaskbarWidget.Models;
using GlucoseTaskbarWidget.Services;

namespace GlucoseTaskbarWidget.Windows;

public sealed class AppCoordinator : IDisposable
{
    private readonly SettingsStore _store;
    private readonly List<GlucoseWidgetWindow> _widgets = new();
    private Forms.NotifyIcon? _tray;
    private System.Drawing.Icon? _appIcon;
    private GlucoseFlyoutWindow? _flyout;
    private SettingsWindow? _settingsWindow;
    private bool _isExiting;
    private readonly DiscordRichPresenceService _discord;

    public AppSettings Settings { get; private set; }
    public GlucoseDataService Data { get; }

    public AppCoordinator()
    {
        _store = new SettingsStore(); Settings = _store.Load(); Data = new GlucoseDataService(Settings);
        _discord = new DiscordRichPresenceService(Settings);
        Data.SnapshotChanged += (_, snapshot) =>
        {
            foreach (var widget in _widgets.ToArray()) widget.SetSnapshot(snapshot);
            _discord.SetSnapshot(snapshot);
        };
        Data.JugglucoServerDiscovered += foundUrl =>
        {
            var updated = Settings.Clone();
            updated.BaseUrl = foundUrl;
            Settings = updated;
            _store.Save(Settings);
        };
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
    }

    public void Start()
    {
        // Reconcile the saved preference on every launch so moving the app updates
        // the registered executable path without requiring administrator rights.
        StartupManager.TrySetEnabled(Settings.StartWithWindows, out _);
        CreateTray(); RebuildWidgets(); _discord.Start(); Data.Start();
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        var settings = new Forms.ToolStripMenuItem("Settings"); settings.Click += (_, _) => ShowSettings();
        var demo = new Forms.ToolStripMenuItem("Demo mode") { CheckOnClick = true, Checked = Settings.DemoMode }; demo.Click += (_, _) => { var s = Settings.Clone(); s.DemoMode = demo.Checked; ApplySettings(s); };
        var refresh = new Forms.ToolStripMenuItem("Refresh widgets"); refresh.Click += async (_, _) => await Data.RefreshAsync();
        var exit = new Forms.ToolStripMenuItem("Exit"); exit.Click += (_, _) => Exit();
        menu.Items.Add(settings); menu.Items.Add(demo); menu.Items.Add(refresh); menu.Items.Add(new Forms.ToolStripSeparator()); menu.Items.Add(exit);
        if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
            _appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        _tray = new Forms.NotifyIcon { Icon = _appIcon ?? System.Drawing.SystemIcons.Application, Text = "Glucose taskbar widget", Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) => ShowSettings();
    }

    private void DisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_isExiting) return;
        Application.Current.Dispatcher.BeginInvoke(new Action(RebuildWidgets));
    }

    public void RebuildWidgets()
    {
        foreach (var widget in _widgets.ToArray()) { widget.Close(); _widgets.Remove(widget); }
        CloseFlyout();
        foreach (var screen in Forms.Screen.AllScreens)
        {
            var widget = new GlucoseWidgetWindow(this, screen); widget.SetSnapshot(Data.Snapshot); widget.Show(); _widgets.Add(widget);
        }
    }

    public void ToggleFlyout(GlucoseWidgetWindow widget)
    {
        if (_flyout is not null) { CloseFlyout(); return; }
        _flyout = new GlucoseFlyoutWindow(this, widget); _flyout.RenderForCoordinator(); _flyout.Show();
    }

    public void CloseFlyout(GlucoseFlyoutWindow? flyout = null)
    {
        if (flyout is not null && !ReferenceEquals(_flyout, flyout)) return;
        var current = _flyout; _flyout = null; if (current is not null && current.IsVisible) current.Close();
    }

    public void ShowSettings()
    {
        if (_settingsWindow is not null) { _settingsWindow.Activate(); return; }
        _settingsWindow = new SettingsWindow(this); _settingsWindow.Closed += (_, _) => _settingsWindow = null; _settingsWindow.Show();
    }

    public void ApplySettings(AppSettings settings)
    {
        settings.Sanitize();
        if (settings.StartWithWindows != Settings.StartWithWindows &&
            !StartupManager.TrySetEnabled(settings.StartWithWindows, out var startupError))
        {
            settings.StartWithWindows = Settings.StartWithWindows;
            MessageBox.Show(startupError ?? "Windows startup could not be updated.", "Startup setting", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        Settings = settings; _store.Save(Settings); Data.ApplySettings(Settings); _discord.ApplySettings(Settings);
        RebuildWidgets(); _ = Data.RefreshAsync();
        if (_tray?.ContextMenuStrip?.Items.OfType<Forms.ToolStripMenuItem>().FirstOrDefault(x => x.Text == "Demo mode") is { } demo) demo.Checked = Settings.DemoMode;
    }

    public void SetWidgetAlwaysOnTop(GlucoseWidgetWindow widget, bool enabled)
    {
        var updated = Settings.Clone();
        updated.SetAlwaysOnTop(widget.MonitorDeviceName, enabled);
        updated.Sanitize();
        Settings = updated;
        _store.Save(Settings);
        // This is intentionally applied in place: changing one monitor's z-order
        // must not rebuild the other widgets or close the open context menu.
        widget.ApplyAlwaysOnTop(enabled);
    }

    public void Exit()
    {
        if (_isExiting) return; _isExiting = true;
        CloseFlyout(); foreach (var widget in _widgets.ToArray()) widget.Close(); _widgets.Clear(); _tray?.Dispose(); _appIcon?.Dispose(); _appIcon = null; _discord.Dispose(); Data.Dispose(); Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (!_isExiting) { _isExiting = true; _tray?.Dispose(); _appIcon?.Dispose(); _appIcon = null; _discord.Dispose(); Data.Dispose(); }
        SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
    }
}
