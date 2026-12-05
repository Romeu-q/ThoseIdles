using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace ThoseIdles.Launcher.Services;

/// <summary>
/// Instalação do ThoseIdles no Windows (por usuário, sem precisar de administrador):
///  - copia o Launcher para %LOCALAPPDATA%\ThoseIdles\Launcher\ThoseIdlesLauncher.exe;
///  - extrai pokeball.ico para ícones de atalhos e Programas e Recursos;
///  - cria/remove atalhos .lnk na Área de Trabalho e no Menu Iniciar via COM nativo (IShellLinkW);
///  - registra entrada em HKCU\...\Uninstall\ThoseIdles para aparecer em "Aplicativos Instalados";
///  - gerencia entrada opcional em HKCU\...\Run (iniciar com o Windows) e desinstalação limpa.
/// </summary>
public sealed class WindowsInstallerService
{
    public const string DefaultUninstallSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ThoseIdles";
    public const string DefaultRunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunValueName = "ThoseIdles";

    public string DesktopDir { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public string StartMenuProgramsDir { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    public string UninstallSubKey { get; init; } = DefaultUninstallSubKey;
    public string RunSubKey { get; init; } = DefaultRunSubKey;
    public bool WriteRegistry { get; init; } = true;

    public string DesktopShortcutPath => Path.Combine(DesktopDir, "ThoseIdles.lnk");
    public string StartMenuShortcutPath => Path.Combine(StartMenuProgramsDir, "ThoseIdles.lnk");

    public bool HasDesktopShortcut() => File.Exists(DesktopShortcutPath);
    public bool HasStartMenuShortcut() => File.Exists(StartMenuShortcutPath);

    /// <summary>
    /// Instala (ou atualiza) o Launcher em %LOCALAPPDATA%\ThoseIdles\Launcher, extrai o ícone,
    /// importa um ThoseIdles.exe vizinho se existir, cria os atalhos e registra no Windows.
    /// </summary>
    public (bool Ok, string Message) InstallSelf(bool desktopShortcut, bool startMenuShortcut, bool launchWithWindows, Version? appVersion = null)
    {
        try
        {
            Directory.CreateDirectory(LauncherPaths.LauncherDir);
            Directory.CreateDirectory(LauncherPaths.AppDir);

            ExtractIcon(LauncherPaths.IconFile);

            var currentExe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(currentExe) && File.Exists(currentExe))
            {
                if (!LauncherPaths.IsRunningFromInstalledLocation())
                {
                    var tmp = LauncherPaths.InstalledLauncherExe + ".tmp";
                    File.Copy(currentExe, tmp, overwrite: true);
                    ReleaseService.ReplaceFileSafely(tmp, LauncherPaths.InstalledLauncherExe);
                }

                // Se houver um ThoseIdles.exe válido ao lado do executável atual, importa se mais novo ou ausente.
                TryImportSiblingApp(Path.GetDirectoryName(currentExe)!);
            }

            ApplyShortcuts(desktopShortcut, startMenuShortcut);
            SetLaunchWithWindows(launchWithWindows);

            var installedVer = appVersion ?? ReleaseService.GetExeVersion(LauncherPaths.InstalledAppExe, ReleaseService.AppProductName)
                ?? ReleaseService.LauncherVersion;
            RegisterUninstallEntry(installedVer);

            LauncherLog.Info($"Launcher instalado em {LauncherPaths.LauncherDir} (Desktop={desktopShortcut}, MenuIniciar={startMenuShortcut}).");
            return (true, "Instalado no Windows com sucesso!");
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Falha na instalação no Windows", ex);
            return (false, ex.Message);
        }
    }

    /// <summary>
    /// Se existir um ThoseIdles.exe na pasta informada (ex.: ao lado do launcher portátil) que seja válido
    /// e mais novo do que o já instalado (ou nenhum instalado), copia para %LOCALAPPDATA%\ThoseIdles\App.
    /// </summary>
    public bool TryImportSiblingApp(string folder)
    {
        try
        {
            var candidate = Path.Combine(folder, "ThoseIdles.exe");
            if (!File.Exists(candidate)) return false;
            if (string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(LauncherPaths.InstalledAppExe), StringComparison.OrdinalIgnoreCase))
                return false;

            var candVer = ReleaseService.GetExeVersion(candidate, ReleaseService.AppProductName);
            if (candVer is null) return false;

            var currentVer = ReleaseService.GetExeVersion(LauncherPaths.InstalledAppExe, ReleaseService.AppProductName);
            if (currentVer is not null && currentVer >= candVer) return false;

            Directory.CreateDirectory(LauncherPaths.AppDir);
            var tmp = LauncherPaths.InstalledAppExe + ".tmp";
            File.Copy(candidate, tmp, overwrite: true);
            ReleaseService.ReplaceFileSafely(tmp, LauncherPaths.InstalledAppExe);
            LauncherLog.Info($"ThoseIdles v{candVer} importado da pasta local para {LauncherPaths.InstalledAppExe}.");
            return true;
        }
        catch (Exception ex)
        {
            LauncherLog.Warn($"Não foi possível importar ThoseIdles.exe local: {ex.Message}");
            return false;
        }
    }

    public void ApplyShortcuts(bool desktopShortcut, bool startMenuShortcut)
    {
        var target = File.Exists(LauncherPaths.InstalledLauncherExe)
            ? LauncherPaths.InstalledLauncherExe
            : Environment.ProcessPath ?? LauncherPaths.InstalledLauncherExe;
        var workDir = Path.GetDirectoryName(target) ?? LauncherPaths.LauncherDir;
        var icon = File.Exists(LauncherPaths.IconFile) ? LauncherPaths.IconFile : target;

        if (desktopShortcut)
            CreateShortcut(DesktopShortcutPath, target, workDir, "Launcher oficial do ThoseIdles (PokeIdle.io)", icon);
        else
            TryDeleteFile(DesktopShortcutPath);

        if (startMenuShortcut)
            CreateShortcut(StartMenuShortcutPath, target, workDir, "Launcher oficial do ThoseIdles (PokeIdle.io)", icon);
        else
            TryDeleteFile(StartMenuShortcutPath);
    }

    public void SetLaunchWithWindows(bool enabled)
    {
        if (!WriteRegistry) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunSubKey);
            if (key is null) return;
            if (enabled)
            {
                var target = File.Exists(LauncherPaths.InstalledLauncherExe)
                    ? LauncherPaths.InstalledLauncherExe
                    : Environment.ProcessPath ?? LauncherPaths.InstalledLauncherExe;
                key.SetValue(RunValueName, $"\"{target}\"");
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            LauncherLog.Warn($"Não foi possível atualizar inicialização com o Windows: {ex.Message}");
        }
    }

    public void RegisterUninstallEntry(Version version)
    {
        if (!WriteRegistry) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(UninstallSubKey);
            if (key is null) return;

            var launcherExe = LauncherPaths.InstalledLauncherExe;
            var icon = File.Exists(LauncherPaths.IconFile) ? LauncherPaths.IconFile : launcherExe;
            var sizeKb = EstimateInstalledSizeKb();

            key.SetValue("DisplayName", "ThoseIdles");
            key.SetValue("DisplayVersion", version.ToString(3));
            key.SetValue("Publisher", "ThoseIdles");
            key.SetValue("DisplayIcon", icon);
            key.SetValue("InstallLocation", LauncherPaths.Root);
            key.SetValue("UninstallString", $"\"{launcherExe}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{launcherExe}\" --uninstall --quiet");
            key.SetValue("URLInfoAbout", "https://github.com/Romeu-q/ThoseIdles");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
        }
        catch (Exception ex)
        {
            LauncherLog.Warn($"Não foi possível registrar desinstalador no Windows: {ex.Message}");
        }
    }

    /// <summary>
    /// Remove atalhos, registro no Windows, pasta App e (se pedido) dados das contas.
    /// Se o próprio Launcher estiver rodando dentro de LauncherDir, agenda a remoção dessa pasta ao sair.
    /// </summary>
    public (bool Ok, bool NeedsSelfDelete, string Message) Uninstall(bool removeUserData)
    {
        try
        {
            TryDeleteFile(DesktopShortcutPath);
            TryDeleteFile(StartMenuShortcutPath);

            if (WriteRegistry)
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallSubKey, throwOnMissingSubKey: false); } catch { }
                try
                {
                    using var run = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: true);
                    run?.DeleteValue(RunValueName, throwOnMissingValue: false);
                }
                catch { }
            }

            TryDeleteDirectory(LauncherPaths.AppDir);

            if (removeUserData)
            {
                TryDeleteFile(LauncherPaths.ConfigFile);
                TryDeleteFile(LauncherPaths.AppSettingsFile);
                TryDeleteDirectory(Path.Combine(LauncherPaths.Root, "WebView2"));
                TryDeleteDirectory(Path.Combine(LauncherPaths.Root, "extensions"));
                TryDeleteDirectory(Path.Combine(LauncherPaths.Root, "benchmark"));
                TryDeleteDirectory(Path.Combine(LauncherPaths.Root, "logs"));
            }

            var runningFromInstalled = LauncherPaths.IsRunningFromInstalledLocation();
            if (!runningFromInstalled)
            {
                TryDeleteDirectory(LauncherPaths.LauncherDir);
                if (removeUserData) TryDeleteDirectoryIfEmpty(LauncherPaths.Root);
                return (true, false, "ThoseIdles desinstalado com sucesso.");
            }

            return (true, true, "ThoseIdles desinstalado. Limpando arquivos finais…");
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Falha ao desinstalar", ex);
            return (false, false, ex.Message);
        }
    }

    /// <summary>Agenda a exclusão da pasta Launcher (e Root se vazia) ~2 segundos depois que este processo encerrar.</summary>
    public static void ScheduleSelfDelete(bool alsoRemoveRootIfEmpty)
    {
        try
        {
            var launcherDir = LauncherPaths.LauncherDir;
            var root = LauncherPaths.Root;
            var cmd = alsoRemoveRootIfEmpty
                ? $"ping 127.0.0.1 -n 3 >nul & rmdir /S /Q \"{launcherDir}\" & rmdir \"{root}\""
                : $"ping 127.0.0.1 -n 3 >nul & rmdir /S /Q \"{launcherDir}\"";
            Process.Start(new ProcessStartInfo("cmd.exe", $"/C {cmd}")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        catch { }
    }

    /// <summary>
    /// Auto-atualização do próprio Launcher: substitui o .exe atual (via .old) e inicia a nova versão com --wait-pid.
    /// </summary>
    public static bool ReplaceSelfAndRestart(string downloadedLauncherExe, IEnumerable<string> keepArgs, out string message)
    {
        var current = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(current) || !File.Exists(current))
        {
            message = "Executável do launcher não encontrado.";
            return false;
        }
        var old = current + ".old";
        try
        {
            if (File.Exists(old)) File.Delete(old);
            File.Move(current, old);
            try
            {
                File.Move(downloadedLauncherExe, current);
            }
            catch
            {
                File.Move(old, current);
                throw;
            }

            var psi = new ProcessStartInfo(current)
            {
                WorkingDirectory = Path.GetDirectoryName(current)!,
                UseShellExecute = false,
            };
            psi.ArgumentList.Add("--wait-pid");
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            foreach (var a in keepArgs) psi.ArgumentList.Add(a);

            if (Process.Start(psi) is null)
            {
                File.Move(current, downloadedLauncherExe, overwrite: true);
                File.Move(old, current);
                throw new InvalidOperationException("O Windows não permitiu iniciar a nova versão do launcher.");
            }
            message = "ok";
            return true;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            LauncherLog.Warn($"Não foi possível atualizar o próprio launcher: {ex.Message}");
            return false;
        }
    }

    public static void CleanupOldSelf()
    {
        try
        {
            var old = Environment.ProcessPath + ".old";
            if (File.Exists(old)) File.Delete(old);
        }
        catch { }
    }

    public static void ExtractIcon(string destinationPath)
    {
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Pokeball.ico");
        if (stream is null) return;
        using var fs = File.Create(destinationPath);
        stream.CopyTo(fs);
    }

    private static int EstimateInstalledSizeKb()
    {
        long bytes = 0;
        if (File.Exists(LauncherPaths.InstalledLauncherExe)) bytes += new FileInfo(LauncherPaths.InstalledLauncherExe).Length;
        if (File.Exists(LauncherPaths.InstalledAppExe)) bytes += new FileInfo(LauncherPaths.InstalledAppExe).Length;
        return (int)Math.Clamp(bytes / 1024, 1024, int.MaxValue);
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }

    private static void TryDeleteDirectoryIfEmpty(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                Directory.Delete(path, recursive: false);
        }
        catch { }
    }

    // ------------------------------------------------------------------ Native COM Shortcut (.lnk)

    public static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description, string? iconPath = null, string? arguments = null)
    {
        var dir = Path.GetDirectoryName(shortcutPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var link = (IShellLinkW)new ShellLinkCoClass();
        try
        {
            link.SetPath(targetPath);
            link.SetWorkingDirectory(workingDirectory);
            link.SetDescription(description);
            if (!string.IsNullOrEmpty(arguments)) link.SetArguments(arguments);
            if (!string.IsNullOrEmpty(iconPath)) link.SetIconLocation(iconPath, 0);

            var file = (IPersistFile)link;
            file.Save(shortcutPath, false);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    /// <summary>Lê o destino de um atalho .lnk (usado nos autotestes para comprovar o atalho criado).</summary>
    public static string? ReadShortcutTarget(string shortcutPath)
    {
        if (!File.Exists(shortcutPath)) return null;
        var link = (IShellLinkW)new ShellLinkCoClass();
        try
        {
            ((IPersistFile)link).Load(shortcutPath, 0);
            var sb = new StringBuilder(1024);
            link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
            return sb.ToString();
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLinkCoClass { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
