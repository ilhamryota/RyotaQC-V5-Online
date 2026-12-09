using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using RyotaQC.App.Models;

namespace RyotaQC.App.Services;

public sealed class AppSettingsService : IAppSettingsService
{
    private readonly IAppLogger _logger;
    private readonly string _workspaceRoot;
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public AppSettingsService(IAppLogger logger)
    {
        _logger = logger;
        _workspaceRoot = WorkspacePathService.FindWorkspaceRoot();
        SettingsPath = ResolveSettingsPath();
    }

    public AppSettingsModel Current { get; private set; } = new();

    public string SettingsPath { get; }

    public event Action<AppSettingsModel>? SettingsChanged;

    public void Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var raw = File.ReadAllText(SettingsPath);
                Current = JsonSerializer.Deserialize<AppSettingsModel>(raw, _jsonOptions) ?? new AppSettingsModel();
            }
            else
            {
                Current = LoadBundledDefaultSettings();
                Save(Current, out _);
            }

            ApplyAccentColor(Current.AccentColor);
            SettingsChanged?.Invoke(Current);
            _logger.Info($"App settings loaded from {SettingsPath}.");
        }
        catch (Exception ex)
        {
            Current = new AppSettingsModel();
            _logger.Error("Gagal load appsettings.json", ex);
        }
    }

    public bool Save(AppSettingsModel settings, out string error)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(settings, _jsonOptions);
            File.WriteAllText(SettingsPath, json);
            Current = settings;
            ApplyAccentColor(settings.AccentColor);
            SettingsChanged?.Invoke(Current);
            _logger.Info("App settings saved.");
            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal menyimpan appsettings.json", ex);
            error = ex.Message;
            return false;
        }
    }

    private AppSettingsModel LoadBundledDefaultSettings()
    {
        var bundledPath = Path.Combine(AppContext.BaseDirectory, "Config", "appsettings.json");
        if (File.Exists(bundledPath))
        {
            try
            {
                var raw = File.ReadAllText(bundledPath);
                return JsonSerializer.Deserialize<AppSettingsModel>(raw, _jsonOptions) ?? new AppSettingsModel();
            }
            catch
            {
                // Fall back to defaults below.
            }
        }

        return new AppSettingsModel();
    }

    private static void ApplyAccentColor(string colorValue)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(colorValue);
            Application.Current.Resources["NeonBlueBrush"] = new SolidColorBrush(color);
            Application.Current.Resources["NeonBlueColor"] = color;
        }
        catch
        {
            // Keep existing accent resources if invalid.
        }
    }

    private string ResolveSettingsPath()
    {
        if (WorkspacePathService.IsSourceCheckout(_workspaceRoot))
        {
            return Path.Combine(_workspaceRoot, "src", "RyotaQC.App", "Config", "appsettings.json");
        }

        // Portable mode keeps settings inside the USB App\Config folder if writable so
        // technician preferences travel with the flashdisk; read-only media falls back to LocalAppData.
        if (WorkspacePathService.IsPortable)
        {
            var portableConfigDir = Path.Combine(AppContext.BaseDirectory, "Config");
            if (IsDirectoryWritable(portableConfigDir))
            {
                return Path.Combine(portableConfigDir, "appsettings.json");
            }
        }

        // Installed Windows mode must never try to write under Program Files.
        return Path.Combine(WorkspacePathService.GetWritableAppDataRoot(), "Config", "appsettings.json");
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, $".write-probe-{Environment.ProcessId}.tmp");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
