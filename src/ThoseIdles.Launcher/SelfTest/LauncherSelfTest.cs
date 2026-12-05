using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using ThoseIdles.Launcher.Services;
using ThoseIdles.Launcher.ViewModels;
using ThoseIdles.Launcher.Views;

namespace ThoseIdles.Launcher.SelfTest;

/// <summary>
/// Autoteste ponta a ponta do ThoseIdles Launcher (sem tocar nos dados, atalhos ou registro reais do usuário).
/// </summary>
public static class LauncherSelfTest
{
    public sealed record CheckResult(string Name, bool Passed, string Detail);

    public static async Task<bool> RunAsync(string reportPath)
    {
        var results = new List<CheckResult>();
        void Record(string name, bool ok, string detail)
        {
            results.Add(new CheckResult(name, ok, detail));
            LauncherLog.Info($"[SELFTEST] {(ok ? "PASS" : "FAIL")} | {name}: {detail}");
        }

        var testDesktop = Path.Combine(LauncherPaths.Root, "_test_desktop");
        var testStartMenu = Path.Combine(LauncherPaths.Root, "_test_startmenu");
        var testRegUninstall = $@"Software\ThoseIdlesLauncherSelfTest_{Environment.ProcessId}\Uninstall";
        var testRegRun = $@"Software\ThoseIdlesLauncherSelfTest_{Environment.ProcessId}\Run";

        var installer = new WindowsInstallerService
        {
            DesktopDir = testDesktop,
            StartMenuProgramsDir = testStartMenu,
            UninstallSubKey = testRegUninstall,
            RunSubKey = testRegRun,
            WriteRegistry = true,
        };

        try
        {
            // 1. Tema e carregamento das janelas WPF (detecta erro de XAML/recursos/bindings)
            try
            {
                var cfg = new LauncherConfig();
                using var vm = new LauncherViewModel(cfg, installer, Array.Empty<string>());
                LauncherTheme.Apply(true);
                LauncherTheme.Apply(false);
                var win = new MainWindow(vm, installer, autoInitialize: false) { ShowActivated = false, Opacity = 0 };
                win.Show();
                vm.ActiveTab = 1; // força renderização da aba Configurações
                win.UpdateLayout();
                vm.ActiveTab = 0;
                win.UpdateLayout();
                win.Close();

                var unWin = new UninstallWindow(installer) { ShowActivated = false, Opacity = 0 };
                unWin.Show();
                unWin.UpdateLayout();
                unWin.Close();

                Record("ui_xaml_and_theme", true, "MainWindow (Início + Configurações), UninstallWindow e temas claro/escuro validados");
            }
            catch (Exception ex)
            {
                Record("ui_xaml_and_theme", false, ex.Message);
            }

            // 2. Detecção do WebView2 pelo registro
            var wv2 = WebView2Checker.GetInstalledVersion();
            Record("webview2_detection", !string.IsNullOrWhiteSpace(wv2), wv2 is not null ? $"WebView2 {wv2}" : "WebView2 não encontrado neste PC");

            // 3. Persistência atômica do launcher.json
            var cfgSave = new LauncherConfig
            {
                AutoUpdate = false,
                CloseOnLaunch = false,
                DarkTheme = true,
                CachedReleaseTag = "v1.3.1",
                CachedReleaseBody = "## Novidades\n- Item 1\n- Item 2",
            };
            cfgSave.Save(LauncherPaths.ConfigFile);
            var cfgReload = LauncherConfig.Load(LauncherPaths.ConfigFile);
            var cfgOk = !cfgReload.AutoUpdate && !cfgReload.CloseOnLaunch && cfgReload.DarkTheme && cfgReload.CachedReleaseTag == "v1.3.1";
            Record("config_persistence", cfgOk, cfgOk ? "launcher.json salvo e recarregado" : "campos divergiram após reload");

            // 4. Formatação de notas da Release
            var formatted = ReleaseService.FormatReleaseNotes("## Título\n### Sub\n- **Negrito** e [link](https://example.com)");
            var notesOk = formatted.Contains("★ TÍTULO") && formatted.Contains("▸ Sub") && formatted.Contains("• Negrito e link");
            Record("release_notes_formatting", notesOk, notesOk ? "Markdown convertido corretamente" : formatted);

            // 5. Instalação no Windows (cópia do launcher, ícone, atalhos .lnk via COM e Registro)
            var (instOk, instMsg) = installer.InstallSelf(desktopShortcut: true, startMenuShortcut: true, launchWithWindows: true, appVersion: new Version(1, 3, 1));
            var exeCopied = File.Exists(LauncherPaths.InstalledLauncherExe);
            var iconCopied = File.Exists(LauncherPaths.IconFile) && new FileInfo(LauncherPaths.IconFile).Length > 0;
            var deskTarget = WindowsInstallerService.ReadShortcutTarget(installer.DesktopShortcutPath);
            var startTarget = WindowsInstallerService.ReadShortcutTarget(installer.StartMenuShortcutPath);
            var shortcutsOk = string.Equals(deskTarget, LauncherPaths.InstalledLauncherExe, StringComparison.OrdinalIgnoreCase)
                && string.Equals(startTarget, LauncherPaths.InstalledLauncherExe, StringComparison.OrdinalIgnoreCase);

            bool regOk = false;
            using (var k = Registry.CurrentUser.OpenSubKey(testRegUninstall))
            using (var kr = Registry.CurrentUser.OpenSubKey(testRegRun))
            {
                regOk = k is not null
                    && (k.GetValue("DisplayName") as string) == "ThoseIdles"
                    && (k.GetValue("DisplayVersion") as string) == "1.3.1"
                    && (k.GetValue("UninstallString") as string)?.Contains("--uninstall") == true
                    && kr is not null
                    && (kr.GetValue(WindowsInstallerService.RunValueName) as string)?.Contains("ThoseIdlesLauncher.exe") == true;
            }
            Record("windows_install_shortcuts_registry", instOk && exeCopied && iconCopied && shortcutsOk && regOk,
                $"ok={instOk}, exe={exeCopied}, icon={iconCopied}, shortcuts={shortcutsOk}, reg={regOk} ({instMsg})");

            // 6. Extração do cliente embutido (BundledApp.pak), se empacotado nesta publicação
            if (EmbeddedAppPayload.IsAvailable)
            {
                var sawExtractProgress = false;
                var extProg = new Progress<DownloadProgress>(p => { if (p.BytesReceived > 0) sawExtractProgress = true; });
                var (extOk, extMsg) = await EmbeddedAppPayload.ExtractAndVerifyAsync(
                    LauncherPaths.InstalledAppExe, extProg, null, CancellationToken.None);
                await Task.Delay(50);
                var extVer = ReleaseService.GetExeVersion(LauncherPaths.InstalledAppExe, ReleaseService.AppProductName);
                Record("bundled_app_payload_extract", extOk && extVer == ReleaseService.LauncherVersion && sawExtractProgress,
                    $"ok={extOk}, appVersion={extVer}, progress={sawExtractProgress} ({extMsg})");
            }

            // 7. Servidor local simulando GitHub Releases + validações de segurança e download com progresso
            await RunReleaseServerTestsAsync(Record);

            // 7. Desinstalação preservando dados das contas e depois com remoção completa
            Directory.CreateDirectory(LauncherPaths.AppDir);
            await File.WriteAllTextAsync(LauncherPaths.InstalledAppExe, "dummy");
            Directory.CreateDirectory(Path.Combine(LauncherPaths.Root, "WebView2"));
            await File.WriteAllTextAsync(Path.Combine(LauncherPaths.Root, "WebView2", "sessao.txt"), "ok");
            await File.WriteAllTextAsync(LauncherPaths.AppSettingsFile, "{}");

            var (unOk1, _, unMsg1) = installer.Uninstall(removeUserData: false);
            var keptUserData = File.Exists(Path.Combine(LauncherPaths.Root, "WebView2", "sessao.txt"))
                && File.Exists(LauncherPaths.AppSettingsFile);
            var removedAppAndShortcuts = !File.Exists(LauncherPaths.InstalledAppExe)
                && !File.Exists(installer.DesktopShortcutPath)
                && !File.Exists(installer.StartMenuShortcutPath)
                && Registry.CurrentUser.OpenSubKey(testRegUninstall) is null;
            Record("uninstall_keep_user_data", unOk1 && keptUserData && removedAppAndShortcuts,
                $"ok={unOk1}, keptData={keptUserData}, cleaned={removedAppAndShortcuts} ({unMsg1})");

            var (unOk2, _, unMsg2) = installer.Uninstall(removeUserData: true);
            var purgedAll = !Directory.Exists(Path.Combine(LauncherPaths.Root, "WebView2"))
                && !File.Exists(LauncherPaths.AppSettingsFile);
            Record("uninstall_purge_all", unOk2 && purgedAll, $"ok={unOk2}, purged={purgedAll} ({unMsg2})");
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\ThoseIdlesLauncherSelfTest_{Environment.ProcessId}", throwOnMissingSubKey: false); } catch { }
        }

        var allPassed = results.All(r => r.Passed);
        var dir = Path.GetDirectoryName(reportPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(new
        {
            passed = allPassed,
            total = results.Count,
            failed = results.Count(r => !r.Passed),
            checks = results,
        }, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(reportPath, json);
        return allPassed;
    }

    private static async Task RunReleaseServerTestsAsync(Action<string, bool, string> record)
    {
        var selfExe = Environment.ProcessPath!;
        var selfBytes = await File.ReadAllBytesAsync(selfExe);
        var selfSha = Convert.ToHexString(SHA256.HashData(selfBytes)).ToLowerInvariant();
        var selfVer = ReleaseService.LauncherVersion;

        var port = GetFreePort();
        var baseUrl = $"http://127.0.0.1:{port}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(baseUrl);
        listener.Start();

        var cts = new CancellationTokenSource();
        var serverTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); }
                catch { break; }

                var path = ctx.Request.Url?.AbsolutePath ?? "";
                if (path == "/releases/latest")
                {
                    // Coloca ThoseIdlesLauncher.exe ANTES de ThoseIdles.exe de propósito para validar separação de ativos.
                    var payload = JsonSerializer.Serialize(new
                    {
                        tag_name = $"v{selfVer.ToString(3)}",
                        name = $"Versão {selfVer.ToString(3)}",
                        body = "## Novidades\n- Launcher próprio funcionando",
                        published_at = DateTimeOffset.UtcNow,
                        html_url = $"{ReleaseService.ReleasesPage}/tag/v{selfVer.ToString(3)}",
                        draft = false,
                        prerelease = false,
                        assets = new object[]
                        {
                            new
                            {
                                name = "ThoseIdlesLauncher.exe",
                                browser_download_url = $"{baseUrl}asset/ThoseIdlesLauncher.exe",
                                size = selfBytes.Length,
                                digest = $"sha256:{selfSha}",
                            },
                            new
                            {
                                name = "ThoseIdles.exe",
                                browser_download_url = $"{baseUrl}asset/ThoseIdles.exe",
                                size = selfBytes.Length,
                                digest = $"sha256:{selfSha}",
                            },
                        },
                    });
                    var data = Encoding.UTF8.GetBytes(payload);
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = data.Length;
                    await ctx.Response.OutputStream.WriteAsync(data);
                    ctx.Response.Close();
                }
                else if (path is "/asset/ThoseIdlesLauncher.exe" or "/asset/ThoseIdles.exe")
                {
                    ctx.Response.ContentType = "application/octet-stream";
                    ctx.Response.ContentLength64 = selfBytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(selfBytes);
                    ctx.Response.Close();
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                }
            }
        });

        var oldApi = ReleaseService.LatestReleaseApi;
        var oldPrefix = ReleaseService.AllowedAssetPrefix;
        try
        {
            ReleaseService.LatestReleaseApi = $"{baseUrl}releases/latest";
            ReleaseService.AllowedAssetPrefix = $"{baseUrl}asset/";

            var (rel, err) = await ReleaseService.GetLatestAsync(CancellationToken.None);
            var parsedOk = rel is not null
                && rel.LauncherAsset?.Name == "ThoseIdlesLauncher.exe"
                && rel.AppAsset?.Name == "ThoseIdles.exe"
                && rel.LauncherAsset.Sha256 == selfSha;
            record("release_asset_separation", parsedOk, parsedOk ? $"App={rel!.AppAsset!.Name}, Launcher={rel.LauncherAsset!.Name}" : $"err={err}");

            if (rel?.LauncherAsset is not null)
            {
                // Segurança 1: URL fora do prefixo permitido
                var badUrlAsset = rel.LauncherAsset with { DownloadUrl = "https://evil.example.com/ThoseIdlesLauncher.exe" };
                var (okUrl, msgUrl) = await ReleaseService.DownloadAndVerifyAsync(badUrlAsset, selfVer, ReleaseService.LauncherProductName,
                    Path.Combine(LauncherPaths.Root, "badurl.exe"), null, null, CancellationToken.None);
                record("security_reject_untrusted_url", !okUrl, msgUrl);

                // Segurança 2: SHA-256 inválido
                var badShaAsset = rel.LauncherAsset with { Sha256 = new string('0', 64) };
                var badShaPath = Path.Combine(LauncherPaths.Root, "badsha.exe");
                var (okSha, msgSha) = await ReleaseService.DownloadAndVerifyAsync(badShaAsset, selfVer, ReleaseService.LauncherProductName,
                    badShaPath, null, null, CancellationToken.None);
                record("security_reject_bad_sha256", !okSha && !File.Exists(badShaPath) && !File.Exists(badShaPath + ".part"), msgSha);

                // Segurança 3: versão divergente
                var (okVer, msgVer) = await ReleaseService.DownloadAndVerifyAsync(rel.LauncherAsset, new Version(9, 9, 9), ReleaseService.LauncherProductName,
                    Path.Combine(LauncherPaths.Root, "badver.exe"), null, null, CancellationToken.None);
                record("security_reject_version_mismatch", !okVer, msgVer);

                // Segurança 4: ProductName divergente (tentar baixar Launcher no lugar do App "ThoseIdles")
                var (okProd, msgProd) = await ReleaseService.DownloadAndVerifyAsync(rel.AppAsset!, selfVer, ReleaseService.AppProductName,
                    Path.Combine(LauncherPaths.Root, "badprod.exe"), null, null, CancellationToken.None);
                record("security_reject_wrong_product", !okProd, msgProd);

                // Caminho feliz: download com progresso + SHA-256 + versão + ProductName corretos
                var sawProgress = false;
                var progress = new Progress<DownloadProgress>(p => { if (p.BytesReceived > 0) sawProgress = true; });
                var goodDest = Path.Combine(LauncherPaths.Root, "verified-launcher.exe");
                var (okGood, msgGood) = await ReleaseService.DownloadAndVerifyAsync(rel.LauncherAsset, selfVer, ReleaseService.LauncherProductName,
                    goodDest, progress, null, CancellationToken.None);
                // Dá um breve tick para o Progress<T> entregar no SynchronizationContext
                await Task.Delay(50);
                var goodExists = File.Exists(goodDest) && new FileInfo(goodDest).Length == selfBytes.Length;
                record("download_verify_happy_path", okGood && goodExists && sawProgress,
                    $"ok={okGood}, exists={goodExists}, progress={sawProgress} ({msgGood})");
            }
        }
        finally
        {
            ReleaseService.LatestReleaseApi = oldApi;
            ReleaseService.AllowedAssetPrefix = oldPrefix;
            cts.Cancel();
            listener.Stop();
            try { await serverTask; } catch { }
        }
    }

    private static int GetFreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }
}
