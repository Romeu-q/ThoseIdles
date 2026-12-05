using System.Text.Json;

namespace ThoseIdles.Launcher.Services;

public sealed class LauncherConfig
{
    public bool AutoUpdate { get; set; } = true;
    public bool CloseOnLaunch { get; set; } = true;
    public bool AutoPlayWhenUpToDate { get; set; }
    public bool DarkTheme { get; set; }
    public bool DesktopShortcut { get; set; } = true;
    public bool StartMenuShortcut { get; set; } = true;
    public bool LaunchWithWindows { get; set; }
    public bool DismissInstallBanner { get; set; }

    // Cache da última Release lida (para mostrar patch notes mesmo offline).
    public string? CachedReleaseTag { get; set; }
    public string? CachedReleaseTitle { get; set; }
    public string? CachedReleaseBody { get; set; }
    public string? CachedReleaseUrl { get; set; }
    public DateTimeOffset? CachedReleaseDate { get; set; }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static LauncherConfig Load(string path, string? appSettingsPath = null)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(path), JsonOpts);
                if (loaded is not null) return loaded;
            }
        }
        catch (Exception ex)
        {
            LauncherLog.Warn($"Não foi possível ler {path}: {ex.Message}");
        }

        // Primeira abertura: aproveita a preferência de modo escuro do ThoseIdles, se já existir.
        var cfg = new LauncherConfig();
        if (!string.IsNullOrWhiteSpace(appSettingsPath) && File.Exists(appSettingsPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(appSettingsPath));
                if (doc.RootElement.TryGetProperty("modoEscuro", out var dark) && dark.ValueKind == JsonValueKind.True)
                    cfg.DarkTheme = true;
                else if (doc.RootElement.TryGetProperty("ModoEscuro", out var dark2) && dark2.ValueKind == JsonValueKind.True)
                    cfg.DarkTheme = true;
            }
            catch { }
        }
        return cfg;
    }

    public void Save(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            LauncherLog.Warn($"Não foi possível salvar {path}: {ex.Message}");
        }
    }
}
