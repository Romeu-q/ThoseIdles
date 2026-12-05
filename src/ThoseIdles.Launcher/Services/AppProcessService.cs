using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ThoseIdles.Launcher.Services;

/// <summary>
/// Detecta se o ThoseIdles (ou outra janela do Launcher) já está em execução, traz a janela para frente
/// e inicia o executável do cliente com os argumentos adequados.
/// </summary>
public static class AppProcessService
{
    public static string GetAppMutexName(string root)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(root).ToLowerInvariant())))[..16];
        return $"Local\\ThoseIdles-{hash}";
    }

    public static string GetLauncherMutexName(string root)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(root).ToLowerInvariant())))[..16];
        return $"Local\\ThoseIdlesLauncher-{hash}";
    }

    public static bool IsAppRunning(string root)
    {
        try
        {
            if (Mutex.TryOpenExisting(GetAppMutexName(root), out var m))
            {
                m.Dispose();
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryBringProcessToFront(string processName)
    {
        try
        {
            var myPid = Environment.ProcessId;
            foreach (var p in Process.GetProcessesByName(processName))
            {
                using (p)
                {
                    if (p.Id == myPid) continue;
                    var hwnd = p.MainWindowHandle;
                    if (hwnd == IntPtr.Zero) continue;
                    if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
                    else ShowWindow(hwnd, SW_SHOW);
                    SetForegroundWindow(hwnd);
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    public static (bool Ok, string Message) LaunchApp(string exePath)
    {
        if (!File.Exists(exePath))
            return (false, "O executável do ThoseIdles não foi encontrado.");

        try
        {
            var psi = new ProcessStartInfo(exePath)
            {
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? LauncherPaths.AppDir,
                UseShellExecute = false,
            };
            if (LauncherPaths.HasCustomRoot)
            {
                psi.ArgumentList.Add("--data-root");
                psi.ArgumentList.Add(LauncherPaths.Root);
            }

            if (Process.Start(psi) is null)
                return (false, "O Windows não conseguiu iniciar o ThoseIdles.");

            LauncherLog.Info($"ThoseIdles iniciado: {exePath}");
            return (true, "ok");
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Falha ao iniciar o ThoseIdles", ex);
            return (false, ex.Message);
        }
    }

    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
        try { Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true }); } catch { }
    }

    public static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    public static void OpenFile(string path)
    {
        try
        {
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    public static void WaitForProcessExit(string? pidText)
    {
        if (!int.TryParse(pidText, out var pid)) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(30_000);
        }
        catch { }
    }

    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
