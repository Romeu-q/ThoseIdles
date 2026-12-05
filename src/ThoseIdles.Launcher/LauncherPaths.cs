namespace ThoseIdles.Launcher;

/// <summary>
/// Todos os caminhos do Launcher em disco. Fica na mesma raiz %LOCALAPPDATA%\ThoseIdles
/// para preservar 100% das contas, perfis WebView2 e configurações já existentes.
/// </summary>
public static class LauncherPaths
{
    public static string Root { get; private set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThoseIdles");

    /// <summary>Indica se o usuário/teste passou --data-root personalizado.</summary>
    public static bool HasCustomRoot { get; private set; }

    public static void UseRoot(string root)
    {
        Root = Path.GetFullPath(root);
        HasCustomRoot = true;
    }

    public static string LauncherDir => Path.Combine(Root, "Launcher");
    public static string InstalledLauncherExe => Path.Combine(LauncherDir, "ThoseIdlesLauncher.exe");
    public static string IconFile => Path.Combine(LauncherDir, "pokeball.ico");

    public static string AppDir => Path.Combine(Root, "App");
    public static string InstalledAppExe => Path.Combine(AppDir, "ThoseIdles.exe");

    public static string ConfigFile => Path.Combine(Root, "launcher.json");
    public static string AppSettingsFile => Path.Combine(Root, "settings.json");
    public static string LogsDir => Path.Combine(Root, "logs");
    public static string LogFile => Path.Combine(LogsDir, "launcher.log");

    public static bool IsRunningFromInstalledLocation()
    {
        var current = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(current)) return false;
        return string.Equals(
            Path.GetFullPath(current),
            Path.GetFullPath(InstalledLauncherExe),
            StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsLauncherInstalled() => File.Exists(InstalledLauncherExe);
    public static bool IsAppInstalled() => File.Exists(InstalledAppExe);
}
