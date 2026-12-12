using System.Windows.Media;
using System.Windows.Threading;
using ThoseIdles.Launcher.Mvvm;
using ThoseIdles.Launcher.Services;
using ThoseIdles.Launcher.Views;

namespace ThoseIdles.Launcher.ViewModels;

public sealed class LauncherViewModel : ObservableObject, IDisposable
{
    private readonly LauncherConfig _config;
    private readonly WindowsInstallerService _installer;
    private readonly IReadOnlyList<string> _restartArgs;
    private readonly bool _postUpdatePlay;
    private readonly DispatcherTimer _runningPoll;
    private CancellationTokenSource? _workCts;
    private bool _disposed;

    public event Action? RequestClose;
    public event Action? RequestOpenUninstall;

    public LauncherViewModel(LauncherConfig config, WindowsInstallerService installer, IReadOnlyList<string> restartArgs, bool postUpdatePlay = false)
    {
        _config = config;
        _installer = installer;
        _restartArgs = restartArgs;
        _postUpdatePlay = postUpdatePlay;

        PrimaryActionCommand = new AsyncCommand(ExecutePrimaryActionAsync, () => !IsBusy);
        PlayWithoutUpdateCommand = new AsyncCommand(() => LaunchInstalledAppAsync(), () => !IsBusy && InstalledAppVersion is not null && !IsAppRunning);
        CheckUpdatesCommand = new AsyncCommand(() => CheckForUpdatesAsync(autoTriggered: false), () => !IsBusy);
        CancelWorkCommand = new RelayCommand(CancelActiveWork, () => CanCancel);
        InstallInWindowsCommand = new RelayCommand(InstallInWindows, () => !IsBusy);
        DismissInstallBannerCommand = new RelayCommand(DismissInstallBanner);
        UpdateLauncherSelfCommand = new AsyncCommand(UpdateLauncherSelfAsync, () => !IsBusy && HasLauncherUpdate);
        ReinstallAppCommand = new AsyncCommand(ReinstallAppAsync, () => !IsBusy);
        InstallWebView2Command = new AsyncCommand(InstallWebView2OnlyAsync, () => !IsBusy && WebView2Version is null);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        ShowHomeCommand = new RelayCommand(() => ActiveTab = 0);
        ShowSettingsCommand = new RelayCommand(() => ActiveTab = 1);
        OpenReleasesPageCommand = new RelayCommand(() => AppProcessService.OpenUrl(LatestRelease?.HtmlUrl ?? _config.CachedReleaseUrl ?? ReleaseService.ReleasesPage));
        OpenHubUrlCommand = new RelayCommand(() => AppProcessService.OpenUrl("https://pokeidleguide.io/"));
        OpenTrackerUrlCommand = new RelayCommand(() => AppProcessService.OpenUrl("https://pokeidle.io/tracker"));
        OpenToolsUrlCommand = new RelayCommand(() => AppProcessService.OpenUrl("https://briaoale.github.io/tools/"));
        OpenDataFolderCommand = new RelayCommand(() => AppProcessService.OpenFolder(LauncherPaths.Root));
        OpenLogFileCommand = new RelayCommand(() => AppProcessService.OpenFile(LauncherPaths.LogFile));
        OpenUninstallCommand = new RelayCommand(() => RequestOpenUninstall?.Invoke(), () => !IsBusy);
        ClearErrorCommand = new RelayCommand(() => ErrorMessage = null);

        _runningPoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _runningPoll.Tick += (_, _) => RefreshRunningState();

        LoadCachedNotes();
        RefreshLocalState();
    }

    // ------------------------------------------------------------------ Commands

    public AsyncCommand PrimaryActionCommand { get; }
    public AsyncCommand PlayWithoutUpdateCommand { get; }
    public AsyncCommand CheckUpdatesCommand { get; }
    public RelayCommand CancelWorkCommand { get; }
    public RelayCommand InstallInWindowsCommand { get; }
    public RelayCommand DismissInstallBannerCommand { get; }
    public AsyncCommand UpdateLauncherSelfCommand { get; }
    public AsyncCommand ReinstallAppCommand { get; }
    public AsyncCommand InstallWebView2Command { get; }
    public RelayCommand ToggleThemeCommand { get; }
    public RelayCommand ShowHomeCommand { get; }
    public RelayCommand ShowSettingsCommand { get; }
    public RelayCommand OpenReleasesPageCommand { get; }
    public RelayCommand OpenHubUrlCommand { get; }
    public RelayCommand OpenTrackerUrlCommand { get; }
    public RelayCommand OpenToolsUrlCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }
    public RelayCommand OpenLogFileCommand { get; }
    public RelayCommand OpenUninstallCommand { get; }
    public RelayCommand ClearErrorCommand { get; }

    // ------------------------------------------------------------------ Navigation & Appearance

    private int _activeTab;
    public int ActiveTab
    {
        get => _activeTab;
        set
        {
            if (Set(ref _activeTab, value))
            {
                OnPropertyChanged(nameof(IsHomeTab));
                OnPropertyChanged(nameof(IsSettingsTab));
            }
        }
    }

    public bool IsHomeTab => ActiveTab == 0;
    public bool IsSettingsTab => ActiveTab == 1;

    public string LauncherVersionText => ReleaseService.LauncherVersion is var lv && lv.Build > 0 ? $"v{lv.ToString(3)}" : lv.Minor > 0 ? $"v{lv.Major}.{lv.Minor}" : $"v{lv.Major}";
    public string InstallLocationText => LauncherPaths.Root;
    public string ThemeButtonText => _config.DarkTheme ? "☀ Claro" : "🌙 Escuro";

    // ------------------------------------------------------------------ Config Properties

    public bool AutoUpdate
    {
        get => _config.AutoUpdate;
        set
        {
            if (_config.AutoUpdate == value) return;
            _config.AutoUpdate = value;
            SaveConfig();
            OnPropertyChanged();
            RaiseActionProperties();
        }
    }

    public bool CloseOnLaunch
    {
        get => _config.CloseOnLaunch;
        set
        {
            if (_config.CloseOnLaunch == value) return;
            _config.CloseOnLaunch = value;
            SaveConfig();
            OnPropertyChanged();
        }
    }

    public bool AutoPlayWhenUpToDate
    {
        get => _config.AutoPlayWhenUpToDate;
        set
        {
            if (_config.AutoPlayWhenUpToDate == value) return;
            _config.AutoPlayWhenUpToDate = value;
            SaveConfig();
            OnPropertyChanged();
        }
    }

    public bool DesktopShortcut
    {
        get => _config.DesktopShortcut;
        set
        {
            if (_config.DesktopShortcut == value) return;
            _config.DesktopShortcut = value;
            SaveConfig();
            if (IsInstalledInWindows) _installer.ApplyShortcuts(_config.DesktopShortcut, _config.StartMenuShortcut);
            OnPropertyChanged();
        }
    }

    public bool StartMenuShortcut
    {
        get => _config.StartMenuShortcut;
        set
        {
            if (_config.StartMenuShortcut == value) return;
            _config.StartMenuShortcut = value;
            SaveConfig();
            if (IsInstalledInWindows) _installer.ApplyShortcuts(_config.DesktopShortcut, _config.StartMenuShortcut);
            OnPropertyChanged();
        }
    }

    public bool LaunchWithWindows
    {
        get => _config.LaunchWithWindows;
        set
        {
            if (_config.LaunchWithWindows == value) return;
            _config.LaunchWithWindows = value;
            SaveConfig();
            if (IsInstalledInWindows) _installer.SetLaunchWithWindows(value);
            OnPropertyChanged();
        }
    }

    // ------------------------------------------------------------------ Environment & Release State

    private Version? _installedAppVersion;
    public Version? InstalledAppVersion
    {
        get => _installedAppVersion;
        private set
        {
            if (Set(ref _installedAppVersion, value))
            {
                OnPropertyChanged(nameof(InstalledAppVersionText));
                RaiseActionProperties();
            }
        }
    }

    public string InstalledAppVersionText =>
        InstalledAppVersion is not null ? $"v{InstalledAppVersion.ToString(3)}" : "Não instalado";

    private ReleaseInfo? _latestRelease;
    public ReleaseInfo? LatestRelease
    {
        get => _latestRelease;
        private set
        {
            if (Set(ref _latestRelease, value))
            {
                OnPropertyChanged(nameof(LatestReleaseVersionText));
                OnPropertyChanged(nameof(HasLauncherUpdate));
                OnPropertyChanged(nameof(LauncherUpdateBannerText));
                RaiseActionProperties();
            }
        }
    }

    public string LatestReleaseVersionText =>
        LatestRelease is not null ? LatestRelease.Tag
        : !string.IsNullOrWhiteSpace(_config.CachedReleaseTag) ? $"{_config.CachedReleaseTag} (cache)"
        : "—";

    private string? _webView2Version;
    public string? WebView2Version
    {
        get => _webView2Version;
        private set
        {
            if (Set(ref _webView2Version, value))
            {
                OnPropertyChanged(nameof(IsWebView2Ready));
                OnPropertyChanged(nameof(WebView2StatusText));
                RaiseActionProperties();
            }
        }
    }

    public bool IsWebView2Ready => WebView2Version is not null;
    public string WebView2StatusText => WebView2Version is not null ? $"✓ v{WebView2Version}" : "⚠ Faltando (instalar)";

    private bool _isInstalledInWindows;
    public bool IsInstalledInWindows
    {
        get => _isInstalledInWindows;
        private set
        {
            if (Set(ref _isInstalledInWindows, value))
            {
                OnPropertyChanged(nameof(ShowInstallBanner));
                OnPropertyChanged(nameof(InstallStatusText));
                OnPropertyChanged(nameof(InstallButtonText));
            }
        }
    }

    public bool ShowInstallBanner => !IsInstalledInWindows && !_config.DismissInstallBanner;
    public string InstallStatusText => IsInstalledInWindows
        ? (LauncherPaths.IsRunningFromInstalledLocation() ? "✓ Instalado no Windows" : "✓ Instalado (atalhos prontos)")
        : "Modo portátil";
    public string InstallButtonText => IsInstalledInWindows ? "↻ Reparar instalação e atalhos" : "⬇ Instalar no Windows";

    private bool _isAppRunning;
    public bool IsAppRunning
    {
        get => _isAppRunning;
        private set
        {
            if (Set(ref _isAppRunning, value))
                RaiseActionProperties();
        }
    }

    public bool CanInstallBundledLocally =>
        EmbeddedAppPayload.IsAvailable
        && (InstalledAppVersion is null || EmbeddedAppPayload.BundledVersion > InstalledAppVersion);

    public bool HasRemoteReleaseAsset =>
        LatestRelease is not null && (LatestRelease.AppAsset is not null || LatestRelease.LauncherAsset is not null);

    public bool HasAppUpdate =>
        CanInstallBundledLocally
        || (HasRemoteReleaseAsset && (InstalledAppVersion is null || LatestRelease!.Version > InstalledAppVersion));

    public bool HasNewerAppUpdate =>
        HasRemoteReleaseAsset
        && InstalledAppVersion is not null
        && LatestRelease!.Version > InstalledAppVersion
        && (!EmbeddedAppPayload.IsAvailable || LatestRelease.Version > EmbeddedAppPayload.BundledVersion);

    public bool HasLauncherUpdate =>
        LatestRelease?.LauncherAsset is not null
        && LatestRelease.Version > ReleaseService.LauncherVersion;

    public string LauncherUpdateBannerText =>
        HasLauncherUpdate && LatestRelease is not null
            ? $"Nova versão do Launcher disponível ({LatestRelease.Tag})."
            : "";

    // ------------------------------------------------------------------ Patch Notes

    private string _releaseHeader = "Novidades do ThoseIdles";
    public string ReleaseHeader { get => _releaseHeader; private set => Set(ref _releaseHeader, value); }

    private string _releaseDateText = "";
    public string ReleaseDateText { get => _releaseDateText; private set => Set(ref _releaseDateText, value); }

    private string _releaseNotesText = "Verificando a última versão publicada no GitHub…";
    public string ReleaseNotesText { get => _releaseNotesText; private set => Set(ref _releaseNotesText, value); }

    // ------------------------------------------------------------------ Progress & Status

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(ShowProgressBar));
                RaiseActionProperties();
            }
        }
    }

    private bool _isIndeterminate;
    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        private set => Set(ref _isIndeterminate, value);
    }

    private double _progressPercent;
    public double ProgressPercent
    {
        get => _progressPercent;
        private set => Set(ref _progressPercent, value);
    }

    private bool _canCancel;
    public bool CanCancel
    {
        get => _canCancel;
        private set => Set(ref _canCancel, value);
    }

    public bool ShowProgressBar => IsBusy || ProgressPercent > 0;

    private string _statusMessage = "Preparando launcher…";
    public string StatusMessage { get => _statusMessage; private set => Set(ref _statusMessage, value); }

    private string? _statusDetail;
    public string? StatusDetail { get => _statusDetail; private set => Set(ref _statusDetail, value); }

    private string? _errorMessage;
    public string? ErrorMessage { get => _errorMessage; private set => Set(ref _errorMessage, value); }

    private string? _noticeMessage;
    public string? NoticeMessage { get => _noticeMessage; private set => Set(ref _noticeMessage, value); }

    // ------------------------------------------------------------------ Computed Primary Button & Status Pill

    public string PrimaryButtonText
    {
        get
        {
            if (IsBusy) return "AGUARDE…";
            if (IsAppRunning) return "↗ ABRIR JANELA";
            if (!IsWebView2Ready) return "⚙ INSTALAR WEBVIEW2";
            if (InstalledAppVersion is null)
                return (EmbeddedAppPayload.IsAvailable || HasRemoteReleaseAsset) ? "⬇ INSTALAR E JOGAR" : "↻ VERIFICAR E INSTALAR";
            if (CanInstallBundledLocally || (HasNewerAppUpdate && AutoUpdate)) return "⬇ ATUALIZAR E JOGAR";
            return "▶ JOGAR";
        }
    }

    public bool ShowSkipUpdateButton =>
        !IsBusy && !IsAppRunning && IsWebView2Ready && HasNewerAppUpdate && AutoUpdate;

    public string SkipUpdateButtonText =>
        InstalledAppVersion is not null ? $"Jogar v{InstalledAppVersion.ToString(3)}" : "Jogar atual";

    public string StatusPillText
    {
        get
        {
            if (IsBusy) return "Trabalhando…";
            if (IsAppRunning) return "Em execução";
            if (!IsWebView2Ready) return "Falta WebView2";
            if (InstalledAppVersion is null) return "Pronto para instalar";
            if (HasNewerAppUpdate) return $"Atualização {LatestRelease!.Tag}";
            return $"Atualizado • {InstalledAppVersionText}";
        }
    }

    public Brush StatusPillDotBrush
    {
        get
        {
            if (IsBusy) return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4A8AB8"));
            if (IsAppRunning) return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6FD08A"));
            if (!IsWebView2Ready || InstalledAppVersion is null) return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F5C451"));
            if (HasNewerAppUpdate) return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2A93F"));
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6FD08A"));
        }
    }

    // ------------------------------------------------------------------ Lifecycle

    public async Task InitializeAsync()
    {
        _runningPoll.Start();

        // Se o usuário colocou o Launcher ao lado de um ThoseIdles.exe local (ex.: pasta de build), importa automaticamente.
        var myDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrWhiteSpace(myDir) && _installer.TryImportSiblingApp(myDir))
            RefreshLocalState();

        // Pós-auto-atualização do Launcher: extrai o cliente novo do pacote embutido e já abre o jogo!
        if (_postUpdatePlay && CanInstallBundledLocally)
        {
            if (await ExtractBundledAppAsync())
            {
                await LaunchInstalledAppAsync();
                return;
            }
        }

        await CheckForUpdatesAsync(autoTriggered: true);
    }

    public void RefreshLocalState()
    {
        InstalledAppVersion = ReleaseService.GetExeVersion(LauncherPaths.InstalledAppExe, ReleaseService.AppProductName);
        WebView2Version = WebView2Checker.GetInstalledVersion();
        IsInstalledInWindows = LauncherPaths.IsLauncherInstalled();
        IsAppRunning = AppProcessService.IsAppRunning(LauncherPaths.Root);
        RaiseActionProperties();
    }

    private void RefreshRunningState()
    {
        var running = AppProcessService.IsAppRunning(LauncherPaths.Root);
        if (running != IsAppRunning)
        {
            IsAppRunning = running;
            if (!IsBusy)
            {
                StatusMessage = running
                    ? "ThoseIdles está aberto agora."
                    : BuildIdleStatusMessage();
            }
        }
    }

    // ------------------------------------------------------------------ Core Workflows

    public async Task CheckForUpdatesAsync(bool autoTriggered)
    {
        if (IsBusy) return;
        ErrorMessage = null;
        NoticeMessage = null;
        IsBusy = true;
        IsIndeterminate = true;
        ProgressPercent = 0;
        CanCancel = true;
        StatusMessage = "Verificando a versão mais recente no GitHub…";
        StatusDetail = null;

        _workCts = new CancellationTokenSource();
        var shouldAutoPlay = false;

        try
        {
            var (release, err) = await ReleaseService.GetLatestAsync(_workCts.Token);
            if (release is not null)
            {
                LatestRelease = release;
                ApplyReleaseNotes(release.Tag, release.Title, release.Body, release.PublishedAt);
                _config.CachedReleaseTag = release.Tag;
                _config.CachedReleaseTitle = release.Title;
                _config.CachedReleaseBody = release.Body;
                _config.CachedReleaseUrl = release.HtmlUrl;
                _config.CachedReleaseDate = release.PublishedAt;
                SaveConfig();

                StatusMessage = BuildIdleStatusMessage();
                shouldAutoPlay = autoTriggered
                    && AutoPlayWhenUpToDate
                    && InstalledAppVersion is not null
                    && !HasNewerAppUpdate
                    && IsWebView2Ready
                    && !IsAppRunning;
            }
            else
            {
                if (InstalledAppVersion is not null)
                {
                    StatusMessage = $"Modo offline — ThoseIdles {InstalledAppVersionText} pronto para abrir.";
                    StatusDetail = $"Não foi possível consultar o GitHub ({err ?? "sem conexão"}).";
                }
                else if (EmbeddedAppPayload.IsAvailable)
                {
                    StatusMessage = $"Pronto para instalar ThoseIdles v{EmbeddedAppPayload.BundledVersion.ToString(3)} (pacote incluso).";
                    StatusDetail = "Sem conexão com o GitHub no momento, mas o pacote de instalação já está embutido.";
                }
                else
                {
                    StatusMessage = "Não foi possível consultar a última versão no GitHub.";
                    ErrorMessage = $"Sem acesso às Releases do GitHub: {err ?? "verifique sua conexão com a internet."}";
                }
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Verificação cancelada.";
        }
        finally
        {
            FinishWork();
        }

        if (shouldAutoPlay)
        {
            // O Launcher pode trazer um jogo mais novo dentro dele (depois de se atualizar): instala antes de abrir.
            if (CanInstallBundledLocally && !await ExtractBundledAppAsync()) return;
            await LaunchInstalledAppAsync();
        }
    }

    private async Task ExecutePrimaryActionAsync()
    {
        if (IsAppRunning)
        {
            var ok = AppProcessService.TryBringProcessToFront("ThoseIdles");
            StatusMessage = ok
                ? "Janela do ThoseIdles trazida para frente."
                : "O ThoseIdles já está em execução.";
            return;
        }

        ErrorMessage = null;
        NoticeMessage = null;

        // 1. Garante WebView2 antes de tudo
        if (!IsWebView2Ready)
        {
            var wvOk = await RunWebView2InstallAsync();
            if (!wvOk) return;
        }

        // 2. Na primeira execução fora da pasta instalada (se o usuário não dispensou), instala o launcher e atalhos no Windows.
        if (!IsInstalledInWindows && !_config.DismissInstallBanner)
        {
            var (instOk, _) = _installer.InstallSelf(_config.DesktopShortcut, _config.StartMenuShortcut, _config.LaunchWithWindows, InstalledAppVersion);
            if (instOk)
            {
                IsInstalledInWindows = true;
                NoticeMessage = "Launcher instalado no Windows com seus atalhos.";
            }
        }

        // 3. Atualiza pela nuvem (se houver versão mais nova no GitHub) ou extrai o pacote embutido local.
        if (HasNewerAppUpdate && AutoUpdate && LatestRelease is not null)
        {
            if (LatestRelease.AppAsset is not null)
            {
                if (!await DownloadAppReleaseAsync(LatestRelease)) return;
            }
            else if (LatestRelease.LauncherAsset is not null)
            {
                // Release com ativo único (somente o Launcher): baixa o novo Launcher, troca e reabre extraindo o jogo!
                await UpdateLauncherSelfAsync(playAfterRestart: true);
                return;
            }
        }
        else if (CanInstallBundledLocally)
        {
            if (!await ExtractBundledAppAsync()) return;
        }
        else if (InstalledAppVersion is null)
        {
            await CheckForUpdatesAsync(autoTriggered: false);
            if (LatestRelease?.AppAsset is not null)
            {
                if (!await DownloadAppReleaseAsync(LatestRelease)) return;
            }
            else if (LatestRelease?.LauncherAsset is not null && LatestRelease.Version > ReleaseService.LauncherVersion)
            {
                await UpdateLauncherSelfAsync(playAfterRestart: true);
                return;
            }
            else
            {
                ErrorMessage ??= "Não foi possível localizar o pacote do ThoseIdles para instalar.";
                return;
            }
        }

        // 4. Abre o ThoseIdles!
        await LaunchInstalledAppAsync();
    }

    private async Task<bool> ExtractBundledAppAsync()
    {
        if (AppProcessService.IsAppRunning(LauncherPaths.Root))
        {
            ErrorMessage = "O ThoseIdles está aberto agora. Feche o jogo antes de atualizar.";
            return false;
        }

        IsBusy = true;
        IsIndeterminate = false;
        ProgressPercent = 0;
        CanCancel = true;
        StatusMessage = $"Instalando ThoseIdles v{EmbeddedAppPayload.BundledVersion.ToString(3)}…";
        StatusDetail = null;

        _workCts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<DownloadProgress>(p =>
            {
                ProgressPercent = p.Fraction * 100.0;
                StatusDetail = $"{p.Fraction * 100:0}%  —  {ReleaseService.FormatBytes(p.BytesReceived)} / {ReleaseService.FormatBytes(p.TotalBytes)}";
            });
            var phase = new Progress<string>(msg => StatusMessage = msg);

            var (ok, msg) = await EmbeddedAppPayload.ExtractAndVerifyAsync(
                LauncherPaths.InstalledAppExe,
                progress,
                phase,
                _workCts.Token);

            if (!ok)
            {
                ErrorMessage = $"Falha ao instalar pacote do ThoseIdles: {msg}";
                StatusMessage = "Falha na instalação.";
                return false;
            }

            RefreshLocalState();
            if (IsInstalledInWindows)
                _installer.RegisterUninstallEntry(EmbeddedAppPayload.BundledVersion);

            ProgressPercent = 100;
            StatusMessage = $"ThoseIdles v{EmbeddedAppPayload.BundledVersion.ToString(3)} pronto!";
            StatusDetail = null;
            return true;
        }
        finally
        {
            FinishWork();
        }
    }

    private async Task<bool> DownloadAppReleaseAsync(ReleaseInfo release)
    {
        if (release.AppAsset is null)
        {
            ErrorMessage = "Esta Release não contém o arquivo ThoseIdles.exe.";
            return false;
        }

        if (AppProcessService.IsAppRunning(LauncherPaths.Root))
        {
            ErrorMessage = "O ThoseIdles está aberto agora. Feche o jogo antes de instalar a atualização.";
            return false;
        }

        IsBusy = true;
        IsIndeterminate = false;
        ProgressPercent = 0;
        CanCancel = true;
        StatusMessage = $"Baixando ThoseIdles {release.Tag}…";
        StatusDetail = release.AppAsset.Size > 0 ? $"Tamanho: {ReleaseService.FormatBytes(release.AppAsset.Size)}" : null;

        _workCts = new CancellationTokenSource();
        try
        {
            var dlProgress = new Progress<DownloadProgress>(p =>
            {
                ProgressPercent = p.Fraction * 100.0;
                IsIndeterminate = p.TotalBytes <= 0;
                var totalText = p.TotalBytes > 0 ? $" / {ReleaseService.FormatBytes(p.TotalBytes)}" : "";
                var speedText = p.BytesPerSecond > 1024 ? $" • {ReleaseService.FormatBytes((long)p.BytesPerSecond)}/s" : "";
                StatusDetail = $"{p.Fraction * 100:0}%  —  {ReleaseService.FormatBytes(p.BytesReceived)}{totalText}{speedText}";
            });

            var phaseProgress = new Progress<string>(msg =>
            {
                StatusMessage = msg;
                if (msg.Contains("Conferindo", StringComparison.OrdinalIgnoreCase) || msg.Contains("Instalando", StringComparison.OrdinalIgnoreCase) || msg.Contains("Procurando", StringComparison.OrdinalIgnoreCase))
                    IsIndeterminate = true;
            });

            var (ok, msg) = await ReleaseService.DownloadAndVerifyAsync(
                release.AppAsset,
                release.Version,
                ReleaseService.AppProductName,
                LauncherPaths.InstalledAppExe,
                dlProgress,
                phaseProgress,
                _workCts.Token);

            if (!ok)
            {
                ErrorMessage = $"Não foi possível baixar/validar {release.Tag}: {msg}";
                StatusMessage = "Falha na atualização.";
                return false;
            }

            RefreshLocalState();
            if (IsInstalledInWindows)
                _installer.RegisterUninstallEntry(release.Version);

            ProgressPercent = 100;
            StatusMessage = $"ThoseIdles {release.Tag} instalado e verificado!";
            StatusDetail = null;
            return true;
        }
        finally
        {
            FinishWork();
        }
    }

    private async Task ReinstallAppAsync()
    {
        ErrorMessage = null;
        NoticeMessage = null;

        if (AppProcessService.IsAppRunning(LauncherPaths.Root))
        {
            ErrorMessage = "Feche o ThoseIdles antes de reparar ou reinstalar o executável.";
            return;
        }

        if (LatestRelease is null)
            await CheckForUpdatesAsync(autoTriggered: false);

        if (LatestRelease?.AppAsset is not null && (!EmbeddedAppPayload.IsAvailable || LatestRelease.Version >= EmbeddedAppPayload.BundledVersion))
        {
            var ok = await DownloadAppReleaseAsync(LatestRelease);
            if (ok) NoticeMessage = $"ThoseIdles {LatestRelease.Tag} verificado e reinstalado com sucesso.";
            return;
        }

        if (LatestRelease?.LauncherAsset is not null && LatestRelease.Version > ReleaseService.LauncherVersion)
        {
            await UpdateLauncherSelfAsync(playAfterRestart: false);
            return;
        }

        if (EmbeddedAppPayload.IsAvailable)
        {
            var ok = await ExtractBundledAppAsync();
            if (ok) NoticeMessage = $"ThoseIdles v{EmbeddedAppPayload.BundledVersion.ToString(3)} reparado e verificado com sucesso.";
            return;
        }

        ErrorMessage ??= "Nenhum pacote disponível para reparar no momento.";
    }

    private Task UpdateLauncherSelfAsync() => UpdateLauncherSelfAsync(playAfterRestart: false);

    private async Task UpdateLauncherSelfAsync(bool playAfterRestart)
    {
        if (LatestRelease?.LauncherAsset is null) return;
        ErrorMessage = null;
        NoticeMessage = null;
        IsBusy = true;
        IsIndeterminate = false;
        ProgressPercent = 0;
        CanCancel = true;
        StatusMessage = $"Baixando atualização {LatestRelease.Tag}…";
        StatusDetail = null;

        _workCts = new CancellationTokenSource();
        var tempExe = Path.Combine(LauncherPaths.LauncherDir, $"ThoseIdlesLauncher-{LatestRelease.Version}.new.exe");

        try
        {
            Directory.CreateDirectory(LauncherPaths.LauncherDir);
            var dlProgress = new Progress<DownloadProgress>(p =>
            {
                ProgressPercent = p.Fraction * 100.0;
                var speedText = p.BytesPerSecond > 1024 ? $" • {ReleaseService.FormatBytes((long)p.BytesPerSecond)}/s" : "";
                StatusDetail = $"{p.Fraction * 100:0}% — {ReleaseService.FormatBytes(p.BytesReceived)} / {ReleaseService.FormatBytes(p.TotalBytes)}{speedText}";
            });
            var phaseProgress = new Progress<string>(msg => StatusMessage = msg);

            var (ok, msg) = await ReleaseService.DownloadAndVerifyAsync(
                LatestRelease.LauncherAsset,
                LatestRelease.Version,
                ReleaseService.LauncherProductName,
                tempExe,
                dlProgress,
                phaseProgress,
                _workCts.Token);

            if (!ok)
            {
                ErrorMessage = $"Falha ao baixar atualização: {msg}";
                return;
            }

            // Se rodava fora da pasta instalada mas já estava instalado no Windows, atualiza também a cópia instalada.
            if (!LauncherPaths.IsRunningFromInstalledLocation() && File.Exists(LauncherPaths.InstalledLauncherExe))
            {
                try
                {
                    var copyTmp = LauncherPaths.InstalledLauncherExe + ".upd";
                    File.Copy(tempExe, copyTmp, overwrite: true);
                    ReleaseService.ReplaceFileSafely(copyTmp, LauncherPaths.InstalledLauncherExe);
                }
                catch { }
            }

            var args = new List<string>(_restartArgs);
            if (playAfterRestart) args.Add("--post-update-play");

            StatusMessage = "Reiniciando na versão nova…";
            if (!WindowsInstallerService.ReplaceSelfAndRestart(tempExe, args, out var swapErr))
            {
                ErrorMessage = $"Não foi possível aplicar a atualização: {swapErr}";
                return;
            }

            RequestClose?.Invoke();
        }
        finally
        {
            try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
            FinishWork();
        }
    }

    private async Task InstallWebView2OnlyAsync()
    {
        ErrorMessage = null;
        await RunWebView2InstallAsync();
    }

    private async Task<bool> RunWebView2InstallAsync()
    {
        IsBusy = true;
        IsIndeterminate = true;
        ProgressPercent = 0;
        CanCancel = true;
        StatusMessage = "Preparando instalação do WebView2…";
        StatusDetail = "Componente oficial e gratuito da Microsoft necessário para abrir o jogo.";

        _workCts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<string>(s => StatusMessage = s);
            var (ok, msg) = await WebView2Checker.InstallAsync(progress, _workCts.Token);
            RefreshLocalState();
            if (!ok)
            {
                ErrorMessage = $"Não foi possível instalar o WebView2 automaticamente: {msg}";
                StatusMessage = "Falha ao instalar WebView2.";
                return false;
            }

            NoticeMessage = msg;
            StatusMessage = BuildIdleStatusMessage();
            return true;
        }
        finally
        {
            FinishWork();
        }
    }

    private async Task LaunchInstalledAppAsync()
    {
        ErrorMessage = null;
        StatusMessage = "Abrindo o ThoseIdles…";
        StatusDetail = null;

        var (ok, msg) = AppProcessService.LaunchApp(LauncherPaths.InstalledAppExe);
        if (!ok)
        {
            ErrorMessage = $"Não foi possível abrir o ThoseIdles: {msg}";
            StatusMessage = "Falha ao iniciar o aplicativo.";
            return;
        }

        IsAppRunning = true;
        if (CloseOnLaunch)
        {
            await Task.Delay(450);
            RequestClose?.Invoke();
        }
        else
        {
            StatusMessage = "ThoseIdles iniciado!";
        }
    }

    private void InstallInWindows()
    {
        ErrorMessage = null;
        var (ok, msg) = _installer.InstallSelf(_config.DesktopShortcut, _config.StartMenuShortcut, _config.LaunchWithWindows, InstalledAppVersion);
        if (ok)
        {
            RefreshLocalState();
            NoticeMessage = "✓ Instalado no Windows! Atalhos e registro configurados.";
            StatusMessage = BuildIdleStatusMessage();
        }
        else
        {
            ErrorMessage = $"Não foi possível instalar no Windows: {msg}";
        }
    }

    private void DismissInstallBanner()
    {
        _config.DismissInstallBanner = true;
        SaveConfig();
        OnPropertyChanged(nameof(ShowInstallBanner));
    }

    private void ToggleTheme()
    {
        _config.DarkTheme = !_config.DarkTheme;
        SaveConfig();
        LauncherTheme.Apply(_config.DarkTheme);
        OnPropertyChanged(nameof(ThemeButtonText));
    }

    private void CancelActiveWork()
    {
        try { _workCts?.Cancel(); } catch { }
    }

    private void FinishWork()
    {
        _workCts?.Dispose();
        _workCts = null;
        IsBusy = false;
        IsIndeterminate = false;
        CanCancel = false;
        ProgressPercent = 0;
        RaiseActionProperties();
    }

    // ------------------------------------------------------------------ Helpers

    private void LoadCachedNotes()
    {
        if (!string.IsNullOrWhiteSpace(_config.CachedReleaseBody) || !string.IsNullOrWhiteSpace(_config.CachedReleaseTag))
            ApplyReleaseNotes(_config.CachedReleaseTag ?? "", _config.CachedReleaseTitle ?? "", _config.CachedReleaseBody, _config.CachedReleaseDate);
    }

    private void ApplyReleaseNotes(string tag, string title, string? body, DateTimeOffset? published)
    {
        ReleaseHeader = string.IsNullOrWhiteSpace(title) || string.Equals(title, tag, StringComparison.OrdinalIgnoreCase)
            ? $"Novidades da versão {tag}"
            : $"{tag} — {title}";
        ReleaseDateText = published is not null ? published.Value.ToLocalTime().ToString("dd/MM/yyyy") : "";
        ReleaseNotesText = ReleaseService.FormatReleaseNotes(body);
    }

    private string BuildIdleStatusMessage()
    {
        if (IsAppRunning) return "ThoseIdles está em execução.";
        if (!IsWebView2Ready) return "Falta o Microsoft Edge WebView2 Runtime para abrir o jogo.";
        if (InstalledAppVersion is null)
        {
            if (EmbeddedAppPayload.IsAvailable)
                return $"Pronto para instalar o ThoseIdles v{EmbeddedAppPayload.BundledVersion.ToString(3)}.";
            return HasRemoteReleaseAsset
                ? $"Pronto para instalar o ThoseIdles {LatestRelease!.Tag}."
                : "ThoseIdles ainda não foi instalado.";
        }
        if (HasNewerAppUpdate)
            return $"Nova versão disponível: {InstalledAppVersionText} → {LatestRelease!.Tag}.";
        if (CanInstallBundledLocally)
            return $"Atualização pronta para aplicar: {InstalledAppVersionText} → v{EmbeddedAppPayload.BundledVersion.ToString(3)}.";
        return $"Tudo pronto — ThoseIdles {InstalledAppVersionText} atualizado.";
    }

    private void RaiseActionProperties()
    {
        OnPropertyChanged(nameof(CanInstallBundledLocally));
        OnPropertyChanged(nameof(HasRemoteReleaseAsset));
        OnPropertyChanged(nameof(HasAppUpdate));
        OnPropertyChanged(nameof(HasNewerAppUpdate));
        OnPropertyChanged(nameof(PrimaryButtonText));
        OnPropertyChanged(nameof(ShowSkipUpdateButton));
        OnPropertyChanged(nameof(SkipUpdateButtonText));
        OnPropertyChanged(nameof(StatusPillText));
        OnPropertyChanged(nameof(StatusPillDotBrush));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private void SaveConfig() => _config.Save(LauncherPaths.ConfigFile);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _runningPoll.Stop();
        try { _workCts?.Cancel(); } catch { }
        _workCts?.Dispose();
    }
}
