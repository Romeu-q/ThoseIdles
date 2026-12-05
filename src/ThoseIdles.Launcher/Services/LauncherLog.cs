using System.Text.RegularExpressions;

namespace ThoseIdles.Launcher.Services;

/// <summary>Log simples e seguro em %LOCALAPPDATA%\ThoseIdles\logs\launcher.log (com rotação em 1 MB).</summary>
public static class LauncherLog
{
    private static readonly object Gate = new();
    private static readonly Regex QueryString = new(@"(https?://[^\s?]+)\?[^\s""')>]+", RegexOptions.IgnoreCase);
    private static string? _file;

    public static void Initialize(string logsDir)
    {
        try
        {
            Directory.CreateDirectory(logsDir);
            _file = Path.Combine(logsDir, "launcher.log");
            RotateIfNeeded();
        }
        catch { }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERRO", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        if (_file is null) return;
        try
        {
            var clean = QueryString.Replace(message, "$1");
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {clean}{Environment.NewLine}";
            lock (Gate)
            {
                RotateIfNeeded();
                File.AppendAllText(_file, line);
            }
        }
        catch { }
    }

    private static void RotateIfNeeded()
    {
        if (_file is null || !File.Exists(_file)) return;
        try
        {
            if (new FileInfo(_file).Length < 1024 * 1024) return;
            var prev = _file + ".1";
            if (File.Exists(prev)) File.Delete(prev);
            File.Move(_file, prev);
        }
        catch { }
    }
}
