using System.Text.Json;
using GlucoseTaskbarWidget.Models;

namespace GlucoseTaskbarWidget.Services;

public sealed class SettingsStore
{
    private readonly string _path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GlucoseTaskbarWidget", "settings.json");
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Path => _path;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), _json) ?? new AppSettings();
                settings.Sanitize();
                return settings;
            }
        }
        catch
        {
            // A corrupt settings file should never prevent the tray app from starting.
        }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        settings.Sanitize();
        var directory = System.IO.Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, _json));
        File.Move(temporary, _path, true);
    }
}
