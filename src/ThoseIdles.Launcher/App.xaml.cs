using System.Windows;
using ThoseIdles.Launcher.SelfTest;
using ThoseIdles.Launcher.Services;
using ThoseIdles.Launcher.ViewModels;
using ThoseIdles.Launcher.Views;

namespace ThoseIdles.Launcher;

/// <summary>
/// Argumentos aceitos pelo Launcher:
///   --data-root &lt;pasta&gt;     usa outra pasta raiz (para testes isolados)
///   --update-feed &lt;url&gt;     feed de Release alternativo (aceito SÓ em localhost/loopback)
///   --wait-pid &lt;pid&gt;        aguarda a versão antiga do Launcher encerrar após auto-atualização
///   --install               instala silenciosamente no Windows e abre o Launcher
///   --uninstall [--quiet] [--purge]  desinstala o ThoseIdles (chamado por "Aplicativos Instalados")
///   --selftest &lt;json&gt;       roda a suíte automatizada ponta a ponta do Launcher
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private LauncherViewModel? _vm;
    private int? _exitCode;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            StartLauncher(e.Args);
        }
        catch (Exception ex)
        {
            try { LauncherLog.Error("Falha crítica ao abrir Launcher", ex); } catch { }
            MessageBox.Show($"O ThoseIdles Launcher não conseguiu abrir:\n\n{ex.Message}",
                "ThoseIdles Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            _exitCode = 4;
            Shutdown(4);
        }
    }

    private void StartLauncher(string[] rawArgs)
    {
        var args = ParseArgs(rawArgs);

        if (args.TryGetValue("data-root", out var customRoot) && !string.IsNullOrWhiteSpace(customRoot))
            LauncherPaths.UseRoot(customRoot);

        var isSelfTest = args.TryGetValue("selftest", out var selfTestJson) && !string.IsNullOrWhiteSpace(selfTestJson);
        if (isSelfTest && !LauncherPaths.HasCustomRoot)
            LauncherPaths.UseRoot(Path.Combine(Path.GetTempPath(), "ThoseIdlesLauncher-selftest"));

        Directory.CreateDirectory(LauncherPaths.Root);
        LauncherLog.Initialize(LauncherPaths.LogsDir);
        LauncherLog.Info($"==== ThoseIdles Launcher {ReleaseService.LauncherVersion} iniciando (pid {Environment.ProcessId}) ====");

        if (args.TryGetValue("wait-pid", out var waitPid))
            AppProcessService.WaitForProcessExit(waitPid);
        WindowsInstallerService.CleanupOldSelf();

        var restartArgs = new List<string>();
        if (LauncherPaths.HasCustomRoot)
        {
            restartArgs.Add("--data-root");
            restartArgs.Add(LauncherPaths.Root);
        }

        if (args.TryGetValue("update-feed", out var feed) && Uri.TryCreate(feed, UriKind.Absolute, out var feedUri) && feedUri.IsLoopback)
        {
            ReleaseService.LatestReleaseApi = new Uri(feedUri, "releases/latest").ToString();
            ReleaseService.AllowedAssetPrefix = new Uri(feedUri, "asset/").ToString();
            restartArgs.Add("--update-feed");
            restartArgs.Add(feed!);
        }

        var config = LauncherConfig.Load(LauncherPaths.ConfigFile, LauncherPaths.AppSettingsFile);
        LauncherTheme.Apply(config.DarkTheme);

        // Modo autoteste automatizado
        if (isSelfTest)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = RunSelfTestModeAsync(selfTestJson!);
            return;
        }

        var installer = new WindowsInstallerService();

        // Modo desinstalação (chamado por "Aplicativos Instalados" do Windows)
        if (args.ContainsKey("uninstall"))
        {
            if (args.ContainsKey("quiet"))
            {
                var purge = args.ContainsKey("purge");
                var (ok, needsSelfDelete, _) = installer.Uninstall(removeUserData: purge);
                if (ok && needsSelfDelete) WindowsInstallerService.ScheduleSelfDelete(alsoRemoveRootIfEmpty: purge);
                _exitCode = ok ? 0 : 2;
                Shutdown(_exitCode.Value);
                return;
            }

            var uninstallWin = new UninstallWindow(installer);
            MainWindow = uninstallWin;
            uninstallWin.Show();
            return;
        }

        // Instância única do Launcher por pasta de dados
        if (!AcquireSingleInstance())
        {
            AppProcessService.TryBringProcessToFront("ThoseIdlesLauncher");
            Shutdown(0);
            return;
        }

        if (args.ContainsKey("install"))
            installer.InstallSelf(config.DesktopShortcut, config.StartMenuShortcut, config.LaunchWithWindows);

        var postUpdatePlay = args.ContainsKey("post-update-play");
        _vm = new LauncherViewModel(config, installer, restartArgs, postUpdatePlay);
        var window = new MainWindow(_vm, installer);
        MainWindow = window;
        window.Show();
    }

    private async Task RunSelfTestModeAsync(string outputJson)
    {
        try
        {
            var ok = await LauncherSelfTest.RunAsync(outputJson);
            _exitCode = ok ? 0 : 3;
            Shutdown(_exitCode.Value);
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Autoteste falhou com exceção", ex);
            _exitCode = 3;
            Shutdown(3);
        }
    }

    private bool AcquireSingleInstance()
    {
        _singleInstance = new Mutex(true, AppProcessService.GetLauncherMutexName(LauncherPaths.Root), out var created);
        if (!created)
        {
            _singleInstance.Dispose();
            _singleInstance = null;
        }
        return created;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_exitCode is int code) e.ApplicationExitCode = code;
        _vm?.Dispose();
        try { _singleInstance?.ReleaseMutex(); } catch { }
        _singleInstance?.Dispose();
        LauncherLog.Info($"==== Launcher encerrado (código {e.ApplicationExitCode}) ====");
        base.OnExit(e);
    }

    private static Dictionary<string, string?> ParseArgs(string[] args)
    {
        var d = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            var key = args[i][2..];
            string? val = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : null;
            d[key] = val;
        }
        return d;
    }
}
