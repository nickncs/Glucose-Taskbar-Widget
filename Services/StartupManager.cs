using Microsoft.Win32;

namespace GlucoseTaskbarWidget.Services;

public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GlucoseTaskbarWidget";

    public static bool TrySetEnabled(bool enabled, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = "Windows did not allow access to the current-user startup list.";
                return false;
            }

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }

            var executablePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executablePath) ||
                !string.Equals(Path.GetExtension(executablePath), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                error = "The application must be launched from GlucoseTaskbarWidget.exe before startup can be enabled.";
                return false;
            }

            key.SetValue(ValueName, $"\"{executablePath}\"", RegistryValueKind.String);
            return true;
        }
        catch (Exception ex)
        {
            error = "Windows startup could not be updated: " + ex.Message;
            return false;
        }
    }
}
