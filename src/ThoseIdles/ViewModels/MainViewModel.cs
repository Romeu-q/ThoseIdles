using System.Diagnostics;
using System.Text;
using System.Windows.Input;
using ThoseIdles.Mvvm;
using ThoseIdles.Services;

namespace ThoseIdles.ViewModels;

/// <summary>Um botão do seletor "Contas: 1 2 3 4".</summary>
public sealed class AccountCountChoice : ObservableObject
{
    private readonly MainViewModel _main;

    public AccountCountChoice(int count, MainViewModel main)
    {
        Count = count;
        _main = main;
    }

    public int Count { get; }

    public bool IsSelected
    {
        get => _main.VisibleAccounts == Count;
        set { if (value) _main.VisibleAccounts = Count; else Refresh(); }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private readonly BrowserSessionManager _manager;
    private readonly MemoryMonitor _memory;
    private readonly BenchmarkService _benchmark;

    private bool _isFocusMode;
    private bool _isSoloMode;
    private bool _minimized;
    private DateTime _ultimoLogMemoria = DateTime.MinValue;
    private bool _isSummaryMode;
    private int _focusedSlot;
    private bool _showSettings;
    private string _summaryText = "";
    private string _memoryText = "RAM: medindo…";
    private string _memoryTooltip = "";
    private string _notice = "";

    private readonly HuntExtensionService? _hunt;
    private readonly HuntExtensionService? _rotom;
    private bool _huntBusy;

    public MainViewModel(SettingsService settingsService, BrowserSessionManager manager, MemoryMonitor memory, BenchmarkService benchmark,
        HuntExtensionService? hunt = null, HuntExtensionService? rotom = null)
    {
        _settingsService = settingsService;
        _settings = settingsService.Current;
        _manager = manager;
        _memory = memory;
        _benchmark = benchmark;
        _hunt = hunt;
        _rotom = rotom;
        DownloadHuntCommand = new AsyncCommand(DownloadHuntAsync, () => _hunt is not null && !_huntBusy);

        Accounts = manager.Sessions.Select(s => new AccountViewModel(s, this, _settings)).ToList();
        // Mercado PvP: consulta pela primeira conta com a página do jogo conectada (a conta 1 primeiro).
        ThoseIdles.Views.PaginaWebView.Nick = async () =>
        {
            foreach (var x in manager.Sessions.OrderBy(x => x.Slot).Where(x => x.Core is not null))
                if (await System.Windows.Application.Current.Dispatcher.Invoke(() => x.LerNickAsync()) is { Length: > 0 } n) return n;
            return null;
        };
        ThoseIdles.Views.PaginaWebView.VerAnuncio = async anuncio =>
        {
            var s = manager.Sessions.OrderBy(x => x.Slot).FirstOrDefault(x => x.Core is not null && x.Status == SessionStatus.Connected)
                    ?? manager.Sessions.OrderBy(x => x.Slot).FirstOrDefault(x => x.Core is not null);
            if (s is null) return "Abra uma conta com a página do jogo para ver o anúncio.";
            return await System.Windows.Application.Current.Dispatcher.Invoke(async () =>
            {
                var erro = await s.AbrirAnuncioAsync(anuncio);
                if (erro is null && System.Windows.Application.Current.MainWindow is { } w)
                {
                    // Deixa à vista a conta onde o anúncio abriu (no "Uma só" e no "Ver uma grande").
                    if (_isSoloMode && _focusedSlot != s.Slot) ShowSoloCommand.Execute(s.Slot);
                    else if (_isFocusMode && _focusedSlot != s.Slot) ToggleFocus(s.Slot);
                    if (w.WindowState == System.Windows.WindowState.Minimized) w.WindowState = System.Windows.WindowState.Normal;
                    w.Show(); w.Activate();
                }
                return erro;
            });
        };
        ThoseIdles.Views.PaginaWebView.Mercado = (pagina, busca, gemas, shiny, filtro) =>
        {
            // Qualquer conta conectada serve: com a página do jogo aberta ou no modo leve.
            var s = manager.Sessions.OrderBy(x => x.Slot).FirstOrDefault(x => x.Core is not null && x.Status == SessionStatus.Connected)
                    ?? manager.Sessions.OrderBy(x => x.Slot).FirstOrDefault(x => x.IsEconomy && x.Status == SessionStatus.Connected)
                    ?? manager.Sessions.OrderBy(x => x.Slot).FirstOrDefault(x => x.Core is not null);
            return s is null ? Task.FromResult<(string?, string?)>((null, "Abra uma conta (com o jogo aberto ou no modo leve) para consultar o mercado."))
                             : System.Windows.Application.Current.Dispatcher.Invoke(() => s.ListarMercadoAsync(pagina, busca, gemas, shiny, filtro));
        };
        _isFocusMode = _settings.FocusMode;
        _isSoloMode = _settings.SoloMode;
        SummaryBuilder.NivelAlvo = _settings.NivelAlvoPokemon;
        _isSummaryMode = _settings.SummaryMode || _settings.IniciarResumido;
        _focusedSlot = _settings.FocusedSlot;
        ApplyRoles();

        StartAllCommand = new AsyncCommand(() => _manager.StartAllAsync());
        CloseAllCommand = new RelayCommand(() => _manager.CloseAll());
        RestartAllCommand = new AsyncCommand(() => _manager.RestartAllAsync());
        ToggleLayoutCommand = new RelayCommand(() => IsFocusMode = !IsFocusMode);
        ToggleSummaryCommand = new RelayCommand(() => IsSummaryMode = !IsSummaryMode);
        EconomySummaryCommand = new AsyncCommand(EconomySummaryAsync);
        foreach (var a in Accounts)
            a.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(AccountViewModel.IsEconomy) or nameof(AccountViewModel.IsRunning))
                {
                    OnPropertyChanged(nameof(EconomySummaryActive));
                    OnPropertyChanged(nameof(EconomySummaryText));
                }
            };
        ToggleSettingsCommand = new RelayCommand(() => ShowSettings = !ShowSettings);
        ExportSnapshotCommand = new AsyncCommand(ExportSnapshotAsync);
        OpenLogsCommand = new RelayCommand(() => OpenFolder(AppPaths.LogsFolder));
        OpenDataCommand = new RelayCommand(() => OpenFolder(AppPaths.Root));
        OpenDeckHubCommand = new AsyncCommand(() => GetDeckTargetSession().OpenHubAsync("pokedex"));
        OpenDeckTrackerCommand = new AsyncCommand(() => GetDeckTargetSession().OpenTrackerAsync());
        OpenDeckToolsCommand = new AsyncCommand(() => GetDeckTargetSession().OpenToolsAsync());

        _memory.Sampled += OnMemorySampled;
        OnSessionStatusChanged();
        IniciarIlha();
    }

    public IReadOnlyList<AccountViewModel> Accounts { get; }
    public AccountViewModel Account1 => Accounts[0];
    public AccountViewModel Account2 => Accounts[1];
    public AccountViewModel Account3 => Accounts[2];
    public AccountViewModel Account4 => Accounts[3];

    public ICommand StartAllCommand { get; }
    public ICommand CloseAllCommand { get; }
    public ICommand RestartAllCommand { get; }
    public ICommand ToggleLayoutCommand { get; }
    public ICommand ToggleSummaryCommand { get; }
    public ICommand EconomySummaryCommand { get; }
    public ICommand ToggleSettingsCommand { get; }
    public ICommand ExportSnapshotCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand OpenDataCommand { get; }
    public ICommand OpenDeckHubCommand { get; }
    public ICommand OpenDeckTrackerCommand { get; }
    public ICommand OpenDeckToolsCommand { get; }

    private BrowserSession GetDeckTargetSession()
    {
        if ((_isSoloMode || _isFocusMode) && _focusedSlot >= 1 && _focusedSlot <= Accounts.Count)
            return Accounts[_focusedSlot - 1].Session;
        return Accounts.Take(VisibleAccounts).FirstOrDefault(a => a.IsRunning)?.Session ?? Accounts[0].Session;
    }

    public string RuntimeVersion { get; } = ProfileManager.GetRuntimeVersion() ?? "não encontrado";
    public string DataFolder => AppPaths.Root;

    // ------------------------------------------------------------------ layout

    public bool IsFocusMode
    {
        get => _isFocusMode;
        set
        {
            if (!Set(ref _isFocusMode, value)) return;
            OnPropertyChanged(nameof(LayoutButtonText));
            _settings.FocusMode = value;
            ApplyRoles();
            SaveSettings();
        }
    }

    // ------------------------------------------------------------------ Resumo (a função que observa as 4 contas)

    /// <summary>
    /// O Resumo no lugar da grade de jogos. Não abre janela nenhuma: é um modo da janela principal, e as contas seguem
    /// rodando por baixo. Guardado nas configurações (o app reabre no mesmo modo).
    /// </summary>
    public bool IsSummaryMode
    {
        get => _isSummaryMode;
        set
        {
            if (!Set(ref _isSummaryMode, value)) return;
            _settings.SummaryMode = value;
            OnPropertyChanged(nameof(SummaryButtonText));
            OnPropertyChanged(nameof(EconomySummaryActive));
            OnPropertyChanged(nameof(EconomySummaryText));
            SaveSettings();
        }
    }

    public string SummaryButtonText => IsSummaryMode ? "Ver contas" : "Resumo";

    /// <summary>A "Econômica resumida" está valendo: Resumo na tela e todas as contas abertas em modo econômico.</summary>
    public bool EconomySummaryActive =>
        IsSummaryMode && Accounts.Where(a => a.Slot <= VisibleAccounts && a.IsRunning).ToList() is { Count: > 0 } abertas && abertas.All(a => a.IsEconomy);

    public string EconomySummaryText => EconomySummaryActive ? "Voltar aos jogos" : "Ligar Modo -RAM";

    /// <summary>
    /// "Econômica resumida" = o Resumo + o modo econômico em todas as contas abertas (sem a página do jogo, quase sem RAM).
    /// Clicar de novo desliga: as contas voltam para o jogo e a grade volta à tela.
    /// </summary>
    private async Task EconomySummaryAsync()
    {
        if (EconomySummaryActive)
        {
            IsSummaryMode = false;
            foreach (var a in Accounts.Where(a => a.Session.IsEconomy)) await a.Session.ExitEconomyAsync();
            return;
        }
        foreach (var a in Accounts.Where(a => a.Slot <= VisibleAccounts && a.Session.IsRunning && !a.Session.IsEconomy))
        {
            var problem = await a.Session.EnterEconomyAsync();
            if (problem is not null) Notice = $"{a.DisplayName}: {problem}";
        }
        IsSummaryMode = true;
    }

    /// <summary>Clicar no nome da conta no Resumo: abre o jogo dela grande; as outras seguem no modo leve.</summary>
    public async void AbrirConta(int slot)
    {
        foreach (var a in Accounts) if (a.Slot != slot) _ecoAutomatico.Remove(a.Slot);
        _ecoAutomatico.Remove(slot);
        IsSummaryMode = false;
        _focusedSlot = slot; _settings.FocusedSlot = slot; OnPropertyChanged(nameof(FocusedIndex));
        if (!_isFocusMode) IsFocusMode = true; else { ApplyRoles(); SaveSettings(); }
        var s = Accounts[slot - 1].Session;
        if (s.IsEconomy) await s.ExitEconomyAsync();
    }

    /// <summary>Índice 0-based da conta em foco (usado pelo painel de layout).</summary>
    public int FocusedIndex => _focusedSlot - 1;

    public string LayoutButtonText => _isFocusMode ? "Ver todas" : "Ver uma grande";

    public int[] AccountCountOptions { get; } = Enumerable.Range(1, AppSettings.AccountCount).ToArray();

    /// <summary>Botões 1 2 3 4 da barra (um marcado por vez).</summary>
    public IReadOnlyList<AccountCountChoice> AccountCountChoices => _countChoices ??=
        AccountCountOptions.Select(n => new AccountCountChoice(n, this)).ToList();
    private List<AccountCountChoice>? _countChoices;

    /// <summary>
    /// Quantas contas usar. As que saem são fechadas (o login fica salvo no perfil: voltar a
    /// mostrar a conta e abri-la não pede login de novo).
    /// </summary>
    public int VisibleAccounts
    {
        get => _settings.VisibleAccounts;
        set
        {
            value = Math.Clamp(value, 1, AppSettings.AccountCount);
            if (value == _settings.VisibleAccounts) return;
            var grew = value > _settings.VisibleAccounts;
            _settings.VisibleAccounts = value;
            foreach (var a in Accounts.Where(a => a.Slot > value)) a.Session.Close();
            if (_focusedSlot > value)
            {
                _focusedSlot = 1;
                _settings.FocusedSlot = 1;
                OnPropertyChanged(nameof(FocusedIndex));
                ApplyRoles();
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanToggleLayout));
            foreach (var c in AccountCountChoices) c.Refresh();
            OnSessionStatusChanged();
            SaveSettings();
            if (grew) _ = _manager.StartAllAsync();
        }
    }

    /// <summary>Com uma conta só não há o que destacar.</summary>
    public bool CanToggleLayout => _settings.VisibleAccounts > 1;

    /// <summary>Foca a conta; se ela já está em foco, volta para a grade.</summary>
    public void ToggleFocus(int slot)
    {
        if (_isFocusMode && _focusedSlot == slot)
        {
            IsFocusMode = false;
            return;
        }
        _focusedSlot = slot;
        _settings.FocusedSlot = slot;
        OnPropertyChanged(nameof(FocusedIndex));
        if (!_isFocusMode) IsFocusMode = true;
        else { ApplyRoles(); SaveSettings(); }
    }

    private void ApplyRoles()
    {
        foreach (var a in Accounts)
        {
            // Janela minimizada: ninguém precisa ser desenhado. "Uma só": só a conta em foco aparece.
            a.Role = _minimized ? PanelRole.Hidden
                : _isSoloMode ? (a.Slot == _focusedSlot ? PanelRole.Focused : PanelRole.Hidden)
                : !_isFocusMode ? PanelRole.Grid
                : a.Slot == _focusedSlot ? PanelRole.Focused
                : PanelRole.Thumbnail;
        }
    }

    /// <summary>
    /// "Uma só": a conta em foco ocupa a janela inteira; as outras ficam ocultas (o Chromium para de desenhar a página,
    /// o que alivia a GPU e o processador) mas seguem conectadas e caçando.
    /// </summary>
    public bool IsSoloMode
    {
        get => _isSoloMode;
        set
        {
            if (!Set(ref _isSoloMode, value)) return;
            _settings.SoloMode = value;
            OnPropertyChanged(nameof(SoloButtonText));
            ApplyRoles();
            SaveSettings();
        }
    }

    /// <summary>O nível desejado do Pokémon (caixa "🎯" do Resumo); guardado nas configurações.</summary>
    public long NivelAlvoPokemon
    {
        get => _settings.NivelAlvoPokemon;
        set
        {
            if (_settings.NivelAlvoPokemon == value) return;
            _settings.NivelAlvoPokemon = value;
            SummaryBuilder.NivelAlvo = value;
            OnPropertyChanged();
            SaveSettings();
        }
    }

    /// <summary>A barra lateral recolhida: só os ícones (os nomes ficam nos tooltips). Guardado nas configurações.</summary>
    public bool SidebarCompacta
    {
        get => _settings.SidebarCompacta;
        set { if (_settings.SidebarCompacta == value) return; _settings.SidebarCompacta = value; OnPropertyChanged(); SaveSettings(); }
    }

    /// <summary>Modo escuro (o tema do PokeIdle com fundo escuro). Troca na hora; guardado nas configurações.</summary>
    public bool ModoEscuro
    {
        get => _settings.ModoEscuro;
        set
        {
            if (_settings.ModoEscuro == value) return;
            _settings.ModoEscuro = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TemaBotaoTexto));
            SaveSettings();
            if (!ThoseIdles.Views.Tema.Aplicar(value)) Notice = "O tema muda por completo quando você reabrir o app.";
        }
    }

    public string TemaBotaoTexto => _settings.ModoEscuro ? "☀ Claro" : "🌙 Escuro";
    public ICommand ToggleTemaCommand => _toggleTema ??= new RelayCommand(() => ModoEscuro = !ModoEscuro);
    private ICommand? _toggleTema;

    public ICommand ToggleSidebarCommand => _toggleSidebar ??= new RelayCommand(() => SidebarCompacta = !SidebarCompacta);
    private ICommand? _toggleSidebar;

    public string SoloButtonText => _isSoloMode ? "✓ Uma só" : "Uma só";

    public ICommand ToggleSoloCommand => _toggleSolo ??= new RelayCommand(() => IsSoloMode = !IsSoloMode);
    private ICommand? _toggleSolo;

    /// <summary>Mostra a conta escolhida no modo "Uma só" (as outras continuam conectadas, ocultas).</summary>
    public ICommand ShowSoloCommand => _showSolo ??= new RelayCommand((object? p) =>
    {
        if (p is null || !int.TryParse(p.ToString(), out var slot) || slot < 1 || slot > Math.Min(Accounts.Count, _settings.VisibleAccounts)) return;
        _focusedSlot = slot;
        _settings.FocusedSlot = slot;
        OnPropertyChanged(nameof(FocusedIndex));
        if (!_isSoloMode) IsSoloMode = true;
        else { ApplyRoles(); SaveSettings(); }
    });
    private ICommand? _showSolo;

    /// <summary>A janela foi minimizada (ou voltou): minimizada, nenhuma conta é desenhada; todas seguem conectadas.</summary>
    public void SetMinimized(bool minimized)
    {
        if (_minimized == minimized) return;
        _minimized = minimized;
        ApplyRoles();
        LoggingService.Log.Info(minimized ? "Janela minimizada: contas ocultas (seguem conectadas)." : "Janela restaurada.");
    }

    /// <summary>
    /// A cada 10 min (ou quando a RAM livre do PC fica baixa), anota no log o consumo do app e a RAM livre do Windows:
    /// é o que permite entender depois uma travada ("o mouse começou a travar").
    /// </summary>
    private void RegistrarMemoria(MemorySnapshot s, long pws)
    {
        try
        {
            var livre = SistemaMemoria.LivreBytes();
            var pouca = livre is { } l && l < 1L << 30; // menos de 1 GB livre
            if (!pouca && DateTime.UtcNow - _ultimoLogMemoria < TimeSpan.FromMinutes(10)) return;
            if (pouca && DateTime.UtcNow - _ultimoLogMemoria < TimeSpan.FromMinutes(2)) return;
            _ultimoLogMemoria = DateTime.UtcNow;
            var contas = string.Join(", ", Enumerable.Range(0, Math.Min(4, s.Accounts.Length)).Select(i => $"c{i + 1} {MemoryMonitor.Format(s.Accounts[i].PrivateWorkingSet)}"));
            var msg = $"Memória: app+WebView2 {MemoryMonitor.Format(pws)} em {s.Total.Processes} processos ({contas}); RAM livre do PC {(livre is { } lv ? MemoryMonitor.Format(lv) : "?")}.";
            if (pouca) LoggingService.Log.Warn(msg + " Pouca RAM livre: o Windows pode começar a travar (feche outros programas ou use \"Uma só\" / a Econômica resumida).");
            else LoggingService.Log.Info(msg);
        }
        catch { }
    }

    // ------------------------------------------------------------------ estado geral

    public string SummaryText
    {
        get => _summaryText;
        private set => Set(ref _summaryText, value);
    }

    public string MemoryText
    {
        get => _memoryText;
        private set => Set(ref _memoryText, value);
    }

    public string MemoryTooltip
    {
        get => _memoryTooltip;
        private set => Set(ref _memoryTooltip, value);
    }

    public string Notice
    {
        get => _notice;
        set { if (Set(ref _notice, value) && !string.IsNullOrWhiteSpace(value)) MostrarNaIlha(value); }
    }

    public void OnSessionStatusChanged()
    {
        var n = _settings.VisibleAccounts;
        var used = Accounts.Where(a => a.Slot <= n).ToList();
        var c = used.Count(a => a.Session.Status == SessionStatus.Connected);
        var running = used.Count(a => a.Session.IsRunning);
        var errors = used.Count(a => a.Session.Status == SessionStatus.Error);
        // Frase simples: "2 de 3 contas jogando", "Nenhuma conta aberta", "Todas as 4 contas jogando".
        var sb = new StringBuilder();
        if (running == 0) sb.Append("Nenhuma conta aberta");
        else if (c == n) sb.Append(n == 1 ? "A conta está jogando" : $"Todas as {n} contas jogando");
        else sb.Append(c).Append(" de ").Append(n).Append(n == 1 ? " conta jogando" : " contas jogando");
        if (errors > 0) sb.Append(" · ").Append(errors).Append(errors == 1 ? " com erro" : " com erro");
        SummaryText = sb.ToString();
        _benchmark.SetConnectedCount(c);
    }

    // ------------------------------------------------------------------ barra de status, relatório e "não dormir"

    private string _statusBarText = "";
    private string _twitchLives = "—", _kickLives = "—";
    public string TwitchLivesText { get => _twitchLives; private set => Set(ref _twitchLives, value); }
    public string KickLivesText { get => _kickLives; private set => Set(ref _kickLives, value); }
    /// <summary>Barra de baixo: CPU, RAM, lives da Twitch/Kick (MB e pontos) e contas abertas.</summary>
    public string StatusBarText { get => _statusBarText; private set => Set(ref _statusBarText, value); }

    private TimeSpan _cpuAntes; private DateTime _cpuEm;
    public double CpuPercent { get; private set; }
    public long UltimaRam { get; private set; }
    public MemorySnapshot? UltimaMemoria { get; private set; }

    private void AtualizarBarraDeStatus(MemorySnapshot s, long pws)
    {
        // CPU: soma do tempo de processador de todos os processos medidos (app + WebView2) desde a amostra anterior.
        var cpu = TimeSpan.Zero;
        foreach (var pid in s.Processes.Select(p => p.Pid).Append(Environment.ProcessId).Distinct())
        {
            try { using var pr = System.Diagnostics.Process.GetProcessById(pid); cpu += pr.TotalProcessorTime; } catch { }
        }
        var agora = DateTime.UtcNow;
        string cpuTxt = "CPU …";
        if (_cpuEm != default && agora > _cpuEm)
        {
            var pct = (cpu - _cpuAntes).TotalMilliseconds / (agora - _cpuEm).TotalMilliseconds / Environment.ProcessorCount * 100;
            CpuPercent = Math.Clamp(pct, 0, 100);
            cpuTxt = $"CPU {CpuPercent:0.0}%";
        }
        _cpuAntes = cpu; _cpuEm = agora;
        UltimaMemoria = s; UltimaRam = pws;

        var partes = new List<string> { cpuTxt, $"RAM {MemoryMonitor.Format(pws)}" };
        long livesMem = s.Lives.Sum(g => g.PrivateWorkingSet);
        foreach (var (nome, kick) in new[] { ("Twitch", false), ("Kick", true) })
        {
            var lives = Accounts.SelectMany(a => a.Session.Lives).Where(l => l.IsKick == kick).ToList();
            if (lives.Count > 0) partes.Add($"{nome} {lives.Count} live{(lives.Count > 1 ? "s" : "")} · {lives.Sum(l => l.Pontos ?? 0):N0} pts");
        }
        if (livesMem > 0) partes.Add($"Lives {MemoryMonitor.Format(livesMem)}");
        var abertas = Accounts.Count(a => a.Session.IsRunning);
        partes.Add($"{abertas} conta{(abertas == 1 ? "" : "s")} aberta{(abertas == 1 ? "" : "s")}");
        StatusBarText = string.Join("  ·  ", partes);
        int tw = Accounts.Sum(a => a.Session.Lives.Count(l => !l.IsKick)), kk = Accounts.Sum(a => a.Session.Lives.Count(l => l.IsKick));
        TwitchLivesText = tw == 0 ? "desligado" : $"{tw} live{(tw > 1 ? "s" : "")}";
        KickLivesText = kk == 0 ? "desligado" : $"{kk} live{(kk > 1 ? "s" : "")}";

        AplicarNaoDormir(abertas > 0);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
    private bool? _naoDormirAplicado;

    /// <summary>Com conta aberta e a opção ligada, o Windows não entra em repouso (a tela pode apagar).</summary>
    private void AplicarNaoDormir(bool temConta)
    {
        var quer = temConta && _settings.KeepAwake;
        if (_naoDormirAplicado == quer) return;
        _naoDormirAplicado = quer;
        const uint Continuous = 0x80000000, SystemRequired = 0x00000001;
        SetThreadExecutionState(quer ? Continuous | SystemRequired : Continuous);
    }

    public bool KeepAwake
    {
        get => _settings.KeepAwake;
        set { _settings.KeepAwake = value; OnPropertyChanged(); SaveSettings(); _naoDormirAplicado = null; AplicarNaoDormir(Accounts.Any(a => a.Session.IsRunning)); }
    }

    // ------------------------------------------------------------------ economia automática e avisos no Discord

    private readonly Dictionary<int, DateTime> _foraDaTelaDesde = new();
    private readonly HashSet<int> _ecoAutomatico = new();
    private System.Windows.Threading.DispatcherTimer? _timerFundo;
    private bool _fundoOcupado;
    internal bool Escondida { get; set; }

    /// <summary>Liga o timer de 30 s da economia automática e dos avisos (chamado uma vez, ao abrir).</summary>
    public void IniciarFundo()
    {
        if (_timerFundo is not null) return;
        _timerFundo = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _timerFundo.Tick += async (_, _) =>
        {
            if (_fundoOcupado) return;
            _fundoOcupado = true;
            try { await EconomiaAutomaticaAsync(); await AvisosDiscordAsync(); await MelhorHuntAutomaticaAsync(); await PasseAutomaticoAsync(); }
            catch (Exception ex) { LoggingService.Log.Info($"Fundo: {ex.Message}"); }
            finally { _fundoOcupado = false; }
        };
        _timerFundo.Start();
    }

    private bool ForaDaTela(AccountViewModel a) => Escondida || _minimized || IsSummaryMode || a.Role == PanelRole.Hidden;

    /// <summary>
    /// Ultra economia: a conta que fica 2 min fora da tela vai para o modo econômico (sem a página do jogo, poucos MB) e
    /// segue farmando; quando volta a aparecer, a página do jogo reabre. Só para contas que já têm a sessão do modo econômico.
    /// </summary>
    private async Task EconomiaAutomaticaAsync()
    {
        var agora = DateTime.UtcNow;
        foreach (var a in Accounts)
        {
            var sess = a.Session;
            if (!sess.IsRunning) { _foraDaTelaDesde.Remove(a.Slot); _ecoAutomatico.Remove(a.Slot); continue; }
            if (ForaDaTela(a))
            {
                if (!_settings.UltraEconomy || sess.IsEconomy || !sess.HasEconomySession) continue;
                if (!_foraDaTelaDesde.TryGetValue(a.Slot, out var desde)) { _foraDaTelaDesde[a.Slot] = agora; continue; }
                if (agora - desde < TimeSpan.FromMinutes(agora - _abertoEm < TimeSpan.FromMinutes(5) ? 0 : 2)) continue;
                if (await sess.EnterEconomyAsync() is null)
                {
                    _ecoAutomatico.Add(a.Slot);
                    LoggingService.Log.Info($"[conta{a.Slot}] Ultra economia: fora da tela há 2 min, foi para o modo econômico.");
                }
            }
            else
            {
                _foraDaTelaDesde.Remove(a.Slot);
                if (_ecoAutomatico.Remove(a.Slot) && sess.IsEconomy)
                {
                    LoggingService.Log.Info($"[conta{a.Slot}] Ultra economia: voltou para a tela, reabrindo o jogo.");
                    await sess.ExitEconomyAsync();
                }
            }
        }
    }

    private readonly DateTime _abertoEm = DateTime.UtcNow;
    private readonly Dictionary<int, DateTime> _huntTentativa = new();

    /// <summary>
    /// Melhor hunt automática: quando o ranking (o mesmo da aba Caçar) aponta uma hunt melhor que a atual, a conta vai
    /// para ela, tentando de novo a cada minuto até chegar.
    /// </summary>
    private readonly Dictionary<int, DateTime> _passeEm = new();
    /// <summary>Pega o prêmio do dia do passe de cada conta aberta: ao conectar e de novo a cada 3 h (pega o dia novo).</summary>
    private async Task PasseAutomaticoAsync()
    {
        if (!_settings.AutoPasse) return;
        foreach (var a in Accounts)
        {
            var s = a.Session;
            if (!s.IsRunning || !s.Game.Recebeu) continue;
            if (_passeEm.TryGetValue(a.Slot, out var t) && DateTime.UtcNow - t < TimeSpan.FromHours(3)) continue;
            try
            {
                if (await s.ResgatarPasseAsync())
                {
                    _passeEm[a.Slot] = DateTime.UtcNow;
                    LoggingService.Log.Info($"[conta{a.Slot}] Passe: pedi o prêmio do dia.");
                }
            }
            catch (Exception ex) { LoggingService.Log.Info($"[conta{a.Slot}] Passe falhou: {ex.Message}"); }
        }
    }

    private async Task MelhorHuntAutomaticaAsync()
    {
        if (!_settings.AutoMelhorHunt) return;
        foreach (var a in Accounts)
        {
            var s = a.Session; var g = s.Game;
            if (!s.IsRunning || !g.Recebeu || g.Ativo is null || g.NoSafari) continue;
            if (s.PrecisaDoRanking()) { _ = s.AtualizarRankingAsync(); continue; }
            if (s.MelhoresHunts.FirstOrDefault() is not { } top || top.Slug == g.HuntSlug) { _huntTentativa.Remove(a.Slot); continue; }
            if (_huntTentativa.TryGetValue(a.Slot, out var t) && DateTime.UtcNow - t < TimeSpan.FromMinutes(1)) continue;
            _huntTentativa[a.Slot] = DateTime.UtcNow;
            LoggingService.Log.Info($"[conta{a.Slot}] Melhor hunt automática: {g.HuntAtual?.Nome ?? g.HuntSlug ?? "sem hunt"} → {top.Nome} ({top.XpH} XP/h).");
            try { await s.IrCacarAsync(top.Slug); } catch (Exception ex) { LoggingService.Log.Info($"[conta{a.Slot}] Melhor hunt automática falhou: {ex.Message}"); }
        }
    }

    public bool AutoPasse { get => _settings.AutoPasse; set { _settings.AutoPasse = value; OnPropertyChanged(); SaveSettings(); } }
    public bool AutoMelhorHunt { get => _settings.AutoMelhorHunt; set { _settings.AutoMelhorHunt = value; OnPropertyChanged(); SaveSettings(); } }
    private DateTime _ultimoShinyAvisado = DateTime.Now;
    private readonly Dictionary<int, string> _alertasAvisados = new();
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Avisos no celular pelo Discord (webhook): shiny capturado/visto e conta com problema.</summary>
    private async Task AvisosDiscordAsync()
    {
        var hook = _settings.DiscordWebhook?.Trim() ?? "";
        if (!hook.StartsWith("https://discord.com/api/webhooks/", StringComparison.OrdinalIgnoreCase)
            && !hook.StartsWith("https://discordapp.com/api/webhooks/", StringComparison.OrdinalIgnoreCase)) return;
        var snap = SummaryBuilder.Build(Accounts.Select(a => a.Session), DailyTotals.Instance, VisibleAccounts);
        var msgs = new List<string>();
        foreach (var sh in snap.Shinies.Where(x => x.Em > _ultimoShinyAvisado).OrderBy(x => x.Em))
            msgs.Add(sh.Capturado ? $"✨ **Shiny capturado** · {sh.Nome} · conta {sh.Conta} · {sh.Hora}" : $"👀 Shiny visto (escapou) · {sh.Nome} · conta {sh.Conta} · {sh.Hora}");
        if (snap.Shinies.Count > 0) _ultimoShinyAvisado = snap.Shinies.Max(x => x.Em) is var m && m > _ultimoShinyAvisado ? m : _ultimoShinyAvisado;
        foreach (var grupo in snap.Alertas.GroupBy(x => x.Slot))
        {
            var texto = string.Join(" · ", grupo.Select(x => x.Texto));
            if (_alertasAvisados.GetValueOrDefault(grupo.Key) == texto) continue;
            _alertasAvisados[grupo.Key] = texto;
            msgs.Add($"⚠ **{grupo.First().Conta}**: {texto}");
        }
        foreach (var slot in _alertasAvisados.Keys.Where(k => snap.Alertas.All(x => x.Slot != k)).ToList()) _alertasAvisados.Remove(slot);
        if (msgs.Count == 0) return;
        var corpo = System.Text.Json.JsonSerializer.Serialize(new { username = "ThoseIdles", content = string.Join("\n", msgs).Replace("\\n", "\n") });
        try
        {
            using var r = await Http.PostAsync(hook, new System.Net.Http.StringContent(corpo, Encoding.UTF8, "application/json"));
            if (!r.IsSuccessStatusCode) LoggingService.Log.Info($"Discord recusou o aviso: {(int)r.StatusCode}.");
        }
        catch (Exception ex) { LoggingService.Log.Info($"Aviso no Discord falhou: {ex.Message}"); }
    }

    public bool MinimizeToTray { get => _settings.MinimizeToTray; set { _settings.MinimizeToTray = value; OnPropertyChanged(); SaveSettings(); } }
    internal AppSettings Settings => _settings;
    internal void SalvarConfig() => SaveSettings();

    /// <summary>Página aberta por cima das contas: null, "canais" ou "objetivos".</summary>
    public event Action<string?>? AbrirPagina;
    public ICommand AbrirLivesCommand => _abrirLives ??= new RelayCommand(_ => AbrirPagina?.Invoke("lives"));
    private ICommand? _abrirLives;
    public ICommand AbrirCanaisCommand => _abrirCanais ??= new RelayCommand(_ => AbrirPagina?.Invoke("canais"));
    public ICommand AbrirObjetivosCommand => _abrirObj ??= new RelayCommand(_ => AbrirPagina?.Invoke("objetivos"));
    public ICommand AbrirPvpCommand => _abrirPvp ??= new RelayCommand(_ => AbrirPagina?.Invoke("pvp"));
    public ICommand AbrirOvoCommand => _abrirOvo ??= new RelayCommand(_ => AbrirPagina?.Invoke("ovo"));
    public ICommand AbrirMercadoCommand => _abrirMercado ??= new RelayCommand(_ => AbrirPagina?.Invoke("mercado"));
    private ICommand? _abrirCanais, _abrirObj, _abrirPvp, _abrirOvo, _abrirMercado;
    public bool RunInBackground { get => _settings.RunInBackground; set { _settings.RunInBackground = value; OnPropertyChanged(); SaveSettings(); } }
    public bool UltraEconomy { get => _settings.UltraEconomy; set { _settings.UltraEconomy = value; OnPropertyChanged(); SaveSettings(); } }
    public int[] FpsOptions { get; } = { 15, 30, 60, 0 };
    public int GameFps
    {
        get => _settings.GameFps;
        set { _settings.GameFps = value; OnPropertyChanged(); SaveSettings(); Notice = "O limite de quadros vale para as contas a partir de agora (“↻ Reiniciar esta conta” aplica já)."; }
    }
    public string DiscordWebhook
    {
        get => _settings.DiscordWebhook;
        set { _settings.DiscordWebhook = value?.Trim() ?? ""; OnPropertyChanged(); SaveSettings(); }
    }
    public ICommand TestDiscordCommand => _testDiscord ??= new AsyncCommand(async () =>
    {
        var hook = _settings.DiscordWebhook;
        if (!hook.StartsWith("https://discord.com/api/webhooks/", StringComparison.OrdinalIgnoreCase) && !hook.StartsWith("https://discordapp.com/api/webhooks/", StringComparison.OrdinalIgnoreCase))
        { Notice = "Cole o endereço do webhook do Discord (começa com https://discord.com/api/webhooks/)."; return; }
        try
        {
            var corpo = System.Text.Json.JsonSerializer.Serialize(new { username = "ThoseIdles", content = "✅ Avisos do ThoseIdles ligados neste canal." });
            using var r = await Http.PostAsync(hook, new System.Net.Http.StringContent(corpo, Encoding.UTF8, "application/json"));
            Notice = r.IsSuccessStatusCode ? "Mensagem de teste enviada ao Discord." : $"O Discord recusou ({(int)r.StatusCode}). Confira o endereço do webhook.";
        }
        catch (Exception ex) { Notice = $"Não deu para falar com o Discord: {ex.Message}"; }
    });
    private ICommand? _testDiscord;

    private ICommand? _floatingReport;
    public ICommand FloatingReportCommand => _floatingReport ??= new RelayCommand(_ => Views.FloatingReportWindow.Toggle(this));

    private void OnMemorySampled(object? sender, MemorySnapshot s)
    {
        var pws = s.Total.PrivateWorkingSet > 0 ? s.Total.PrivateWorkingSet : s.Total.WorkingSet;
        RegistrarMemoria(s, pws);
        MemoryText = $"RAM ≈ {MemoryMonitor.Format(pws)}";
        AtualizarBarraDeStatus(s, pws);

        var tip = new StringBuilder();
        tip.AppendLine($"Total do app + WebView2 ({s.Total.Processes} processos)");
        tip.AppendLine($"  Memória (privada em RAM, como no Gerenciador de Tarefas): {MemoryMonitor.Format(s.Total.PrivateWorkingSet)}");
        tip.AppendLine($"  Commit privado: {MemoryMonitor.Format(s.Total.PrivateBytes)}");
        tip.AppendLine($"  Working set (inclui DLLs compartilhadas): {MemoryMonitor.Format(s.Total.WorkingSet)}");
        tip.AppendLine();
        tip.AppendLine($"App WPF: {MemoryMonitor.Format(s.Host.PrivateWorkingSet)}");
        tip.AppendLine($"Compartilhado (navegador, GPU, rede, utilitários): {MemoryMonitor.Format(s.Shared.PrivateWorkingSet)} em {s.Shared.Processes} processos");
        for (var i = 0; i < s.Accounts.Length; i++)
        {
            tip.Append($"{Accounts[i].DisplayName}: {MemoryMonitor.Format(s.Accounts[i].PrivateWorkingSet)} em {s.Accounts[i].Processes} renderer(s)");
            if (s.Lives[i].Processes > 0) tip.Append($" + live {MemoryMonitor.Format(s.Lives[i].PrivateWorkingSet)}");
            tip.AppendLine();
        }
        tip.AppendLine("(A GPU decodifica o vídeo das lives: esse custo aparece em \"Compartilhado\".)");
        MemoryTooltip = tip.ToString().TrimEnd();

        for (var i = 0; i < Accounts.Count; i++)
        {
            var g = s.Accounts[i];
            Accounts[i].MemoryText = Accounts[i].IsRunning && g.Processes > 0
                ? MemoryMonitor.Format(g.PrivateWorkingSet > 0 ? g.PrivateWorkingSet : g.PrivateBytes)
                : "";
            var l = s.Lives[i];
            Accounts[i].LiveMemoryText = Accounts[i].IsLiveOpen && l.Processes > 0
                ? MemoryMonitor.Format(l.PrivateWorkingSet > 0 ? l.PrivateWorkingSet : l.PrivateBytes)
                : "";
        }
        _benchmark.OnMemorySample(s);
    }

    // ------------------------------------------------------------------ configurações

    public bool ShowSettings
    {
        get => _showSettings;
        set => Set(ref _showSettings, value);
    }

    /// <summary>Configurações avançadas à mostra (as básicas aparecem sempre).</summary>
    public bool ShowAdvanced
    {
        get => _showAdvanced;
        set => Set(ref _showAdvanced, value);
    }
    private bool _showAdvanced;

    /// <summary>Faixa "como usar" (até o usuário clicar em "Entendi").</summary>
    public bool ShowWelcome => !_settings.WelcomeDismissed;

    public ICommand DismissWelcomeCommand => new RelayCommand(() =>
    {
        _settings.WelcomeDismissed = true;
        SaveSettings();
        OnPropertyChanged(nameof(ShowWelcome));
    });

    public ICommand ShowWelcomeCommand => new RelayCommand(() =>
    {
        _settings.WelcomeDismissed = false;
        SaveSettings();
        OnPropertyChanged(nameof(ShowWelcome));
        ShowSettings = false;
    });

    public bool StartAllOnLaunch
    {
        get => _settings.StartAllOnLaunch;
        set { _settings.StartAllOnLaunch = value; OnPropertyChanged(); SaveSettings(); }
    }

    public bool DeveloperMode
    {
        get => _settings.DeveloperMode;
        set
        {
            _settings.DeveloperMode = value;
            OnPropertyChanged();
            foreach (var a in Accounts) a.Session.ApplyDeveloperMode();
            CommandManager.InvalidateRequerySuggested();
            SaveSettings();
        }
    }

    public bool MonitorGameConnection
    {
        get => _settings.MonitorGameConnection;
        set
        {
            _settings.MonitorGameConnection = value;
            OnPropertyChanged();
            SaveSettings();
            Notice = "O monitor de conexão vale para contas abertas/reiniciadas a partir de agora.";
        }
    }

    public bool ScaleThumbnails
    {
        get => _settings.ScaleThumbnails;
        set { _settings.ScaleThumbnails = value; OnPropertyChanged(); ApplyAllViews(); SaveSettings(); }
    }

    public bool LowMemoryTargetForThumbnails
    {
        get => _settings.LowMemoryTargetForThumbnails;
        set { _settings.LowMemoryTargetForThumbnails = value; OnPropertyChanged(); ApplyAllViews(); SaveSettings(); }
    }

    public bool SoftwareRenderingForUi
    {
        get => _settings.SoftwareRenderingForUi;
        set
        {
            _settings.SoftwareRenderingForUi = value;
            OnPropertyChanged();
            SaveSettings();
            Notice = "A renderização da interface muda na próxima vez que o app abrir.";
        }
    }

    public bool LiveMutedByDefault
    {
        get => _settings.LiveMutedByDefault;
        set { _settings.LiveMutedByDefault = value; OnPropertyChanged(); SaveSettings(); }
    }

    public bool LiveLowestQuality
    {
        get => _settings.LiveLowestQuality;
        set { _settings.LiveLowestQuality = value; OnPropertyChanged(); SaveSettings(); }
    }


    public bool ReopenLives
    {
        get => _settings.ReopenLives;
        set { _settings.ReopenLives = value; OnPropertyChanged(); SaveSettings(); }
    }

    public bool LiveHiddenLowMemory
    {
        get => _settings.LiveHiddenLowMemory;
        set { _settings.LiveHiddenLowMemory = value; OnPropertyChanged(); SaveSettings(); }
    }

    public int[] LiveReloadOptions { get; } = { 0, 5, 10, 30, 60 };

    /// <summary>Recarregar as lives a cada N minutos (0 = nunca).</summary>
    public int LiveReloadMinutes
    {
        get => _settings.LiveReloadMinutes;
        set { _settings.LiveReloadMinutes = value; OnPropertyChanged(); SaveSettings(); }
    }

    public ICommand ReloadLivesNowCommand => _reloadLivesNow ??= new AsyncCommand(async () =>
    {
        var n = await _manager.ReloadAllLivesAsync(TimeSpan.FromSeconds(3));
        Notice = n == 0 ? "Nenhuma live aberta." : $"{n} live(s) recarregada(s); a memória que o chat acumulou foi liberada.";
    });
    private ICommand? _reloadLivesNow;

    public bool LiveLightMode
    {
        get => _settings.LiveLightMode;
        set
        {
            _settings.LiveLightMode = value;
            OnPropertyChanged();
            SaveSettings();
            Notice = "O modo das lives vale para as lives abertas a partir de agora. Para trocar as que já estão abertas, reinicie a conta (↻): elas reabrem no modo novo.";
        }
    }

    public bool EnableShinyExport
    {
        get => _settings.EnableShinyExport;
        set
        {
            _settings.EnableShinyExport = value;
            OnPropertyChanged();
            SaveSettings();
            Notice = "O botão \"Exportar TXT\" da página Shinies muda nas contas abertas a partir de agora (reinicie a conta ↻ para aplicar já).";
        }
    }

    public bool ReduzirAnimacoes
    {
        get => _settings.ReduzirAnimacoes;
        set
        {
            if (_settings.ReduzirAnimacoes == value) return;
            _settings.ReduzirAnimacoes = value;
            ThoseIdles.Views.SessionLayoutPanel.Animar = !value;
            OnPropertyChanged();
            SaveSettings();
        }
    }

    public bool EnableResumo
    {
        get => _settings.EnableResumo;
        set
        {
            _settings.EnableResumo = value;
            OnPropertyChanged();
            SaveSettings();
            Notice = "O resumo das contas muda nas contas a partir de agora (“↻ Reiniciar esta conta”, na faixa do topo dela, aplica já).";
        }
    }

    public bool EnablePokeIdleHub
    {
        get => _settings.EnablePokeIdleHub;
        set
        {
            _settings.EnablePokeIdleHub = value;
            OnPropertyChanged();
            SaveSettings();
            Notice = "Os botões do PokéIdle Hub mudam nas contas a partir de agora (“↻ Reiniciar esta conta”, na faixa do topo dela, aplica já).";
        }
    }

    public bool EnableSniper
    {
        get => _settings.EnableSniper;
        set
        {
            if (_settings.EnableSniper == value) return;
            _settings.EnableSniper = value;
            OnPropertyChanged();
            SaveSettings();
            _ = AplicarRotomAsync(baixar: value);
        }
    }

    /// <summary>
    /// Rotom Sniper (a extensão oficial do sniper do Mercado): ao ligar, baixa a versão mais nova da loja do Google
    /// (validada: só o jogo, só "storage"/"tabs") e aplica às contas; ao desligar, tira dos perfis.
    /// </summary>
    public async Task AplicarRotomAsync(bool baixar)
    {
        if (_rotom is null) return;
        try
        {
            if (baixar)
            {
                Notice = "Baixando a Rotom Sniper da loja do Google…";
                var (ok, msg) = await _rotom.DownloadLatestAsync(RuntimeVersion);
                if (!ok && _rotom.InstalledFolder is null) { Notice = $"Rotom Sniper: {msg}"; return; }
                _rotom.CleanupOldVersions();
            }
            await _manager.ApplyHuntExtensionAsync();
            Notice = _settings.EnableSniper
                ? $"Rotom Sniper v{_rotom.InstalledVersion} nas contas abertas. Abra o painel dela no botão \"🎯 Rotom\" da conta. Use por sua conta e risco: ela compra sozinha no Mercado."
                : "Rotom Sniper desligada: saiu das contas abertas.";
        }
        catch (Exception ex)
        {
            LoggingService.Log.Error("Falha ao aplicar a Rotom Sniper", ex);
            Notice = $"Falha ao aplicar a Rotom Sniper: {ex.Message}";
        }
    }

    /// <summary>Atualização automática da Rotom: ao abrir o app e a cada 12 h (junto com a /hunt). Versão nova é baixada, validada e aplicada sozinha nas contas abertas.</summary>
    private async Task CheckRotomUpdateAsync(TimeSpan timeout)
    {
        if (_rotom is null || !_settings.EnableSniper || _rotom.InstalledVersion is null) return;
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            if (await _rotom.CheckForUpdateAsync(RuntimeVersion, cts.Token) is not { } info) return;
            var (ok, message) = await _rotom.InstallUpdateAsync(info, cts.Token);
            if (!ok) { Notice = $"Atualização da Rotom Sniper falhou: {message}"; return; }
            // Atualiza sozinha: aplica a versão nova em todas as contas abertas (cada uma recarrega a página do jogo uma vez).
            await _manager.ApplyHuntExtensionAsync();
            _rotom.CleanupOldVersions();
            Notice = $"Rotom Sniper atualizada sozinha para a v{info.Version} nas contas abertas.";
            LoggingService.Log.Info($"Rotom Sniper atualizada automaticamente para v{info.Version}.");
        }
        catch (Exception ex) { LoggingService.Log.Warn($"Verificação da Rotom Sniper falhou: {ex.Message}"); }
    }

    // ------------------------------------------------------------------ atualização do app

    private AppUpdateService.Release? _appUpdate;
    private System.Windows.Threading.DispatcherTimer? _appUpdateTimer;

    /// <summary>Texto da faixa "versão nova disponível" (vazio = faixa escondida).</summary>
    public string AppUpdateText => _appUpdate is { } r
        ? _updateStatus ?? $"Nova versão do ThoseIdles disponível: {r.Tag} (você está na versão {AppUpdateService.Curta(AppUpdateService.CurrentVersion)})."
        : "";

    private string? _updateStatus;
    private bool _updating;

    private void SetUpdateStatus(string? text)
    {
        _updateStatus = text;
        OnPropertyChanged(nameof(AppUpdateText));
    }

    /// <summary>"Ver novidades": abre a página da Release.</summary>
    public ICommand OpenAppUpdateCommand => new RelayCommand(() =>
    {
        if (_appUpdate is { } r)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(r.Url) { UseShellExecute = true });
    });

    /// <summary>
    /// "Atualizar agora": baixa, confere (SHA-256 + versão), troca o .exe e reabre o app.
    /// As contas fecham e reabrem logadas (o login fica nos perfis, não no .exe).
    /// </summary>
    public ICommand UpdateNowCommand => _updateNow ??= new AsyncCommand(AtualizarAgoraAsync);

    private async Task AtualizarAgoraAsync()
    {
        if (_appUpdate is not { } r || _updating) return;
        // O próprio ThoseIdles baixa a versão nova, troca o .exe e reabre (sem Launcher).
        if (r.AssetUrl is null || !AppUpdateService.CanWriteNextToExe(out _))
        {
            Notice = "Não dá para atualizar sozinho aqui (a pasta do app não aceita gravação). Abrindo a página para baixar.";
            OpenAppUpdateCommand.Execute(null);
            return;
        }
        _updating = true;
        try
        {
            var dest = Environment.ProcessPath + ".new";
            var progress = new Progress<double>(p => SetUpdateStatus($"Baixando {r.Tag}… {p:P0}"));
            SetUpdateStatus($"Baixando {r.Tag}…");
            var (ok, why) = await AppUpdateService.DownloadAsync(r, dest, progress, CancellationToken.None);
            if (!ok)
            {
                SetUpdateStatus(null);
                Notice = $"A atualização não foi instalada: {why}. Nada foi trocado; você pode baixar pela página (Ver novidades).";
                return;
            }
            SetUpdateStatus($"Instalando {r.Tag}… o app vai fechar e abrir de novo, com as contas logadas.");
            await Task.Delay(800);
            if (!AppUpdateService.InstallAndRestart(dest, AppUpdateService.RestartArgs, out var msg))
            {
                try { File.Delete(dest); } catch { }
                SetUpdateStatus(null);
                Notice = $"Não deu para trocar o arquivo do app: {msg}. Nada foi trocado.";
                return;
            }
            MainWindow.ForceExit = true; System.Windows.Application.Current.MainWindow?.Close();
        }
        finally
        {
            _updating = false;
        }
    }
    private ICommand? _updateNow;

    public ICommand DismissAppUpdateCommand => new RelayCommand(() =>
    {
        if (_appUpdate is null) return;
        _settings.DismissedAppUpdate = _appUpdate.Tag;
        SaveSettings();
        _appUpdate = null;
        OnPropertyChanged(nameof(AppUpdateText));
    });

    public bool CheckAppUpdates
    {
        get => _settings.CheckAppUpdates;
        set
        {
            _settings.CheckAppUpdates = value;
            OnPropertyChanged();
            SaveSettings();
            if (value) _ = CheckAppUpdateAsync();
            else { _appUpdate = null; OnPropertyChanged(nameof(AppUpdateText)); }
        }
    }

    /// <summary>Consulta agora e depois a cada 6 h.</summary>
    public void StartAppUpdateChecks()
    {
        _appUpdateTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromHours(6),
            System.Windows.Threading.DispatcherPriority.Background, async (_, _) => await CheckAppUpdateAsync(),
            System.Windows.Threading.Dispatcher.CurrentDispatcher);
        _appUpdateTimer.Start();
        _ = CheckAppUpdateAsync();
    }

    // ------------------------------------------------------------------ atualizações do JOGO (PokeIdle)

    private System.Windows.Threading.DispatcherTimer? _gameUpdateTimer;
    private GameUpdateWatcher.Relatorio? _gameReport;

    /// <summary>A faixa "o PokeIdle atualizou" (vazia = escondida).</summary>
    public string GameNewsText => _gameReport is { MaisNova: { } n } r
        ? $"O PokeIdle atualizou para a v{n.Versao} ({n.Data})" + (r.Novidades.Count > 1 ? $" — {r.Novidades.Count} novidades" : "")
          + (r.Alertas > 0 ? $". Pode afetar o ThoseIdles: {r.Alertas} ponto(s) para conferir." : ". Nada do ThoseIdles parece afetado.")
        : _gameReport is { } r2 && r2.Conferencias.Count > 0 ? $"O PokeIdle mudou uma regra que o ThoseIdles copia: {r2.Conferencias.Count} ponto(s) para conferir." : "";

    /// <summary>Checa a versão do jogo agora (30 s depois de abrir) e a cada 6 h.</summary>
    public void StartGameUpdateChecks()
    {
        _gameUpdateTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromHours(6),
            System.Windows.Threading.DispatcherPriority.Background, async (_, _) => await CheckGameUpdateAsync(),
            System.Windows.Threading.Dispatcher.CurrentDispatcher);
        _gameUpdateTimer.Start();
        _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => System.Windows.Application.Current?.Dispatcher.InvokeAsync(CheckGameUpdateAsync));
    }

    public async Task CheckGameUpdateAsync()
    {
        var r = await Task.Run(() => GameUpdateWatcher.ChecarAsync());
        if (r is null || GameUpdateWatcher.Dispensado(r)) return;
        _gameReport = r;
        OnPropertyChanged(nameof(GameNewsText));
    }

    public ICommand OpenGameNewsCommand => new RelayCommand(() =>
    {
        if (_gameReport is { } r) ThoseIdles.Views.NovidadesJogoWindow.Mostrar(r, System.Windows.Application.Current?.MainWindow);
    });

    public ICommand CopyGameNewsCommand => new RelayCommand(() =>
    {
        if (_gameReport is not { } r) return;
        try { System.Windows.Clipboard.SetText(GameUpdateWatcher.TextoParaClaude(r)); Notice = "Novidades copiadas: cole na conversa com o Claude para ele adaptar o ThoseIdles."; }
        catch { Notice = "Não deu para copiar agora; tente de novo."; }
    });

    public ICommand DismissGameNewsCommand => new RelayCommand(() =>
    {
        if (_gameReport is { } r) GameUpdateWatcher.Dispensar(r);
        _gameReport = null;
        OnPropertyChanged(nameof(GameNewsText));
    });

    /// <summary>Só para o autoteste: mostra um relatório na faixa.</summary>
    public void MostrarNovidadesDoJogo(GameUpdateWatcher.Relatorio r) { _gameReport = r; OnPropertyChanged(nameof(GameNewsText)); }

    public string CurrentVersionText => $"Você está na versão {AppUpdateService.Curta(AppUpdateService.CurrentVersion)}";

    /// <summary>Botão "Procurar atualização": consulta agora e sempre responde algo.</summary>
    public ICommand CheckAppUpdateNowCommand => _checkNow ??= new AsyncCommand(async () =>
    {
        Notice = "Procurando atualização…";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var r = await AppUpdateService.CheckAsync(cts.Token);
        if (r is null)
        {
            Notice = $"Nenhuma atualização: a versão {AppUpdateService.Curta(AppUpdateService.CurrentVersion)} é a mais nova (ou não deu para consultar agora).";
            return;
        }
        _settings.DismissedAppUpdate = null; // pediu para procurar: mostra mesmo se tinha dispensado
        SaveSettings();
        _appUpdate = r;
        OnPropertyChanged(nameof(AppUpdateText));
        Notice = $"Tem versão nova: {r.Tag}. Clique em \"Atualizar agora\" na faixa verde.";
    });
    private ICommand? _checkNow;

    /// <summary>Barra lateral → "Atualizar app": um clique procura a versão nova e, se tiver, já baixa e instala.</summary>
    public ICommand AtualizarAppCommand => _atualizarApp ??= new AsyncCommand(async () =>
    {
        if (_updating) { Notice = "A atualização já está em andamento."; return; }
        if (_appUpdate is null)
        {
            Notice = "Procurando atualização…";
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var r = await AppUpdateService.CheckAsync(cts.Token);
            if (r is null)
            {
                Notice = $"O app já está atualizado (versão {AppUpdateService.Curta(AppUpdateService.CurrentVersion)}), ou não deu para consultar agora.";
                return;
            }
            _settings.DismissedAppUpdate = null;
            SaveSettings();
            _appUpdate = r;
            OnPropertyChanged(nameof(AppUpdateText));
        }
        Notice = $"Atualizando para {_appUpdate.Tag}…";
        await AtualizarAgoraAsync();
    });
    private ICommand? _atualizarApp;

    public async Task CheckAppUpdateAsync()
    {
        if (!_settings.CheckAppUpdates) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var r = await AppUpdateService.CheckAsync(cts.Token);
        if (r is null || string.Equals(r.Tag, _settings.DismissedAppUpdate, StringComparison.OrdinalIgnoreCase)) return;
        if (_appUpdate?.Tag != r.Tag) LoggingService.Log.Info($"Versão nova do app disponível: {r.Tag} ({r.Url})");
        _appUpdate = r;
        OnPropertyChanged(nameof(AppUpdateText));
    }

    public bool RecordBenchmarkCsv
    {
        get => _settings.RecordBenchmarkCsv;
        set { _settings.RecordBenchmarkCsv = value; OnPropertyChanged(); SaveSettings(); }
    }

    /// <summary>
    /// Zoom aplicado a TODAS as contas de uma vez (25–200%). Cada conta continua podendo ter o seu
    /// próprio zoom com Ctrl + roda do mouse na página.
    /// </summary>
    public double GridZoomPercent
    {
        get => Math.Round(_settings.GridZoom * 100);
        set
        {
            _settings.GridZoom = Math.Clamp(Math.Round(value / 5) * 5 / 100.0, 0.25, 2.0);
            foreach (var a in Accounts) a.Session.Account.Zoom = _settings.GridZoom;
            OnPropertyChanged();
            ApplyAllViews();
            SaveSettingsSoon();
        }
    }

    // ------------------------------------------------------------------ divisórias

    public double RowSplit { get => _settings.Splits.Row; set { _settings.Splits.Row = value; OnPropertyChanged(); } }
    public double TopSplit { get => _settings.Splits.Top; set { _settings.Splits.Top = value; OnPropertyChanged(); } }
    public double BottomSplit { get => _settings.Splits.Bottom; set { _settings.Splits.Bottom = value; OnPropertyChanged(); } }
    public double FocusSplit { get => _settings.Splits.Focus; set { _settings.Splits.Focus = value; OnPropertyChanged(); } }

    private System.Windows.Threading.DispatcherTimer? _saveTimer;

    /// <summary>Salva 1 s depois da última mudança (zoom com a roda do mouse gera muitos eventos).</summary>
    public void SaveSettingsSoon()
    {
        _saveTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(1),
            System.Windows.Threading.DispatcherPriority.Background, (s, _) =>
            {
                ((System.Windows.Threading.DispatcherTimer)s!).Stop();
                SaveSettings();
            }, System.Windows.Threading.Dispatcher.CurrentDispatcher);
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public int[] PollIntervals { get; } = { 2, 5, 10, 30, 60 };

    public int MemoryPollSeconds
    {
        get => _settings.MemoryPollSeconds;
        set
        {
            _settings.MemoryPollSeconds = Math.Clamp(value, 2, 60);
            _memory.SetInterval(_settings.MemoryPollSeconds);
            OnPropertyChanged();
            SaveSettings();
        }
    }

    // ------------------------------------------------------------------ extensão /hunt

    public ICommand DownloadHuntCommand { get; }

    /// <summary>Extensão baixada e ligada: mostra o botão liga/desliga em cada conta.</summary>
    public bool HuntAvailable => _settings.EnableHuntExtension && _hunt?.InstalledFolder is not null;

    public bool EnableHuntExtension
    {
        get => _settings.EnableHuntExtension;
        set
        {
            if (value && _hunt?.InstalledFolder is null)
            {
                Notice = "Baixe a extensão primeiro (botão \"Baixar / atualizar\").";
                OnPropertyChanged();
                return;
            }
            _settings.EnableHuntExtension = value;
            SaveSettings();
            OnHuntChanged();
            _ = ApplyHuntAsync(value
                ? "Extensão /hunt ligada. As contas abertas foram reabertas com ela."
                : "Extensão /hunt desligada. As contas abertas foram reabertas sem ela.");
        }
    }

    public string HuntStatusText
    {
        get
        {
            if (_hunt is null) return "";
            if (_huntBusy) return "aplicando…";
            if (_hunt.InstalledVersion is not { } v) return "não baixada";
            if (!_settings.EnableHuntExtension) return $"v{v} baixada · desligada";
            var on = Accounts.Count(a => a.Session.HuntActive);
            return $"v{v} · ativa em {on}/4 contas abertas";
        }
    }

    private async Task DownloadHuntAsync()
    {
        if (_hunt is null) return;
        SetHuntBusy(true);
        try
        {
            var (ok, message) = await _hunt.DownloadLatestAsync(RuntimeVersion);
            Notice = message;
            if (!ok) return;
            _settings.EnableHuntExtension = true;
            SaveSettings();
            OnHuntChanged();
            await ApplyHuntAsync($"{message} Aplicada às contas abertas.");
            _hunt.CleanupOldVersions();
        }
        finally
        {
            SetHuntBusy(false);
        }
    }

    /// <summary>Na abertura do app: baixa a /hunt se ela está ligada e ainda não existe (sem reabrir contas, que ainda não abriram).</summary>
    public async Task BaixarHuntSozinhaAsync()
    {
        if (_hunt is null || _hunt.InstalledFolder is not null) return;
        SetHuntBusy(true);
        try
        {
            Notice = "Baixando a extensão /hunt da loja do Google…";
            var (ok, message) = await _hunt.DownloadLatestAsync(RuntimeVersion);
            Notice = ok ? message : $"/hunt: {message} (tento de novo na próxima abertura).";
            if (ok) _hunt.CleanupOldVersions();
            OnHuntChanged();
        }
        catch (Exception ex) { LoggingService.Log.Warn($"Download automático da /hunt falhou: {ex.Message}"); }
        finally { SetHuntBusy(false); }
    }

    public bool AutoUpdateHuntExtension
    {
        get => _settings.AutoUpdateHuntExtension;
        set { _settings.AutoUpdateHuntExtension = value; OnPropertyChanged(); SaveSettings(); }
    }

    private System.Windows.Threading.DispatcherTimer? _huntUpdateTimer;

    /// <summary>Liga a verificação periódica (a cada 12 h) da extensão.</summary>
    public void StartHuntUpdateTimer()
    {
        _huntUpdateTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromHours(12),
            System.Windows.Threading.DispatcherPriority.Background, async (_, _) => await CheckHuntUpdateAsync(TimeSpan.FromSeconds(60)),
            System.Windows.Threading.Dispatcher.CurrentDispatcher);
        _huntUpdateTimer.Start();
    }

    /// <summary>
    /// Atualização automática: consulta a loja e, havendo versão nova, baixa e valida (hash SHA-256 +
    /// manifesto). Contas que abrirem depois já usam a nova; contas abertas NÃO são recarregadas
    /// sozinhas — pegam a nova versão na próxima recarga/reabertura.
    /// </summary>
    public async Task CheckHuntUpdateAsync(TimeSpan timeout)
    {
        await CheckRotomUpdateAsync(timeout);
        if (_hunt is null || _huntBusy || !_settings.EnableHuntExtension || !_settings.AutoUpdateHuntExtension || _hunt.InstalledVersion is null)
            return;
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            var info = await _hunt.CheckForUpdateAsync(RuntimeVersion, cts.Token);
            if (info is null)
            {
                LoggingService.Log.Info($"Extensão /hunt v{_hunt.InstalledVersion} já é a mais recente.");
                return;
            }
            var (ok, message) = await _hunt.InstallUpdateAsync(info, cts.Token);
            if (!ok)
            {
                Notice = $"Atualização automática da extensão /hunt falhou: {message}";
                return;
            }
            OnHuntChanged();
            var open = Accounts.Count(a => a.Session.IsRunning);
            Notice = open == 0
                ? $"Extensão /hunt atualizada para v{info.Version}."
                : $"Extensão /hunt v{info.Version} baixada. Ela entra em cada conta quando você recarregar ou reabrir a conta (ou clique em \"Baixar / atualizar\" para aplicar já).";
        }
        catch (Exception ex)
        {
            // Sem rede, loja fora do ar ou tempo esgotado: tenta de novo na próxima rodada.
            LoggingService.Log.Warn($"Verificação de atualização da extensão falhou: {ex.Message}");
        }
    }

    private async Task ApplyHuntAsync(string doneMessage)
    {
        SetHuntBusy(true);
        try
        {
            await _manager.ApplyHuntExtensionAsync();
            Notice = doneMessage;
        }
        catch (Exception ex)
        {
            LoggingService.Log.Error("Falha ao aplicar a extensão", ex);
            Notice = $"Falha ao aplicar a extensão: {ex.Message}";
        }
        finally
        {
            SetHuntBusy(false);
        }
    }

    private void SetHuntBusy(bool busy)
    {
        _huntBusy = busy;
        OnPropertyChanged(nameof(HuntStatusText));
        CommandManager.InvalidateRequerySuggested();
    }

    public void OnHuntChanged()
    {
        OnPropertyChanged(nameof(EnableHuntExtension));
        OnPropertyChanged(nameof(HuntAvailable));
        OnPropertyChanged(nameof(HuntStatusText));
        foreach (var a in Accounts) a.OnHuntAvailabilityChanged();
    }

    private void ApplyAllViews()
    {
        foreach (var a in Accounts) a.ApplyView();
    }

    public void SaveSettings() => _settingsService.Save();

    private async Task ExportSnapshotAsync()
    {
        var snap = await _memory.SampleAsync();
        var path = _benchmark.ExportSnapshot(snap);
        Notice = $"Snapshot salvo em {path}";
        LoggingService.Log.Info($"Snapshot de memória exportado: {path}");
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false });
    }

    public void Dispose()
    {
        _memory.Sampled -= OnMemorySampled;
    }
}
