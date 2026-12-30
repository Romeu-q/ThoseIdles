using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using ThoseIdles.Mvvm;
using ThoseIdles.Services;

namespace ThoseIdles.ViewModels;

public sealed class AccountViewModel : ObservableObject
{
    private static readonly Brush Gray = Freeze(0x6B, 0x6E, 0x78);
    private static readonly Brush Blue = Freeze(0x4C, 0x9A, 0xFF);
    private static readonly Brush Amber = Freeze(0xE0, 0xA8, 0x2E);
    private static readonly Brush Green = Freeze(0x3F, 0xC4, 0x6E);
    private static readonly Brush Orange = Freeze(0xF0, 0x7A, 0x2A);
    private static readonly Brush Red = Freeze(0xE5, 0x48, 0x4D);

    private readonly MainViewModel _main;
    private readonly AppSettings _settings;
    private PanelRole _role = PanelRole.Grid;
    private bool _isEditingName;
    private string _editName = "";
    private bool _isConfirmingClear;
    private string _memoryText = "";
    private double _panelWidth;

    public AccountViewModel(BrowserSession session, MainViewModel main, AppSettings settings)
    {
        Session = session;
        _main = main;
        _settings = settings;
        session.PropertyChanged += OnSessionChanged;
        // Pontos das lives no cabeçalho: acompanha cada aba (entra/sai e saldo novo).
        session.Lives.CollectionChanged += (_, e) =>
        {
            foreach (var t in e.NewItems?.OfType<LiveTab>() ?? Enumerable.Empty<LiveTab>()) t.PropertyChanged += OnLiveTabChanged;
            foreach (var t in e.OldItems?.OfType<LiveTab>() ?? Enumerable.Empty<LiveTab>()) t.PropertyChanged -= OnLiveTabChanged;
            OnPropertyChanged(nameof(PontosText));
            OnPropertyChanged(nameof(PontosTooltip));
        };
        session.SettingsChanged += (_, _) => _main.SaveSettings();
        session.UserZoomChanged += (_, z) =>
        {
            Session.Account.Zoom = z;
            OnPropertyChanged(nameof(ZoomText));
            _main.SaveSettingsSoon();
        };
        ResetZoomCommand = new RelayCommand(() => SetZoom(1.0));
        // 📺 do cabeçalho: com lives abertas, mostra/esconde o painel (elas seguem rodando escondidas);
        // sem lives abertas mas com canais guardados, reabre todos.
        ToggleLiveCommand = new AsyncCommand(async () =>
        {
            if (Session.IsLiveOpen) Session.SetLiveVisible(!Session.IsLiveVisible);
            else await Session.OpenSavedLivesAsync();
        }, () => Session.IsRunning && (Session.IsLiveOpen || Session.SavedLiveChannels.Count > 0));
        HideLiveCommand = new RelayCommand(() => Session.SetLiveVisible(false));
        CloseLiveCommand = new RelayCommand(() => Session.CloseLive(forget: true));
        SelectLiveCommand = new RelayCommand(p => { if (p is LiveTab t) Session.SelectLive(t); });
        CloseLiveTabCommand = new RelayCommand(p => { if (p is LiveTab t) Session.CloseLive(t, forget: true); });
        ToggleLiveMuteCommand = new RelayCommand(() => Session.SetLiveMuted(!Session.LiveMuted));
        OpenLiveExternallyCommand = new RelayCommand(() =>
        {
            if (Session.SelectedLive?.Channel is { } ch)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(BrowserSession.LiveUrlForChannel(ch)) { UseShellExecute = true });
        });
        ToggleEconomyCommand = new AsyncCommand(async () =>
        {
            if (Session.IsEconomy || Session.Account.EconomyMode)
            {
                await Session.ExitEconomyAsync();
                return;
            }
            var problem = await Session.EnterEconomyAsync();
            if (problem is not null) _main.Notice = $"{DisplayName}: {problem}";
        }, () => Session.IsRunning);
        session.FileExported += (_, path) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                _main.Notice = $"{DisplayName}: shinies exportados para {path}");
        session.LiveLimitReached += (_, ch) =>
            _main.Notice = $"{DisplayName}: limite de {BrowserSession.MaxLivesPerAccount} lives por conta — {ch} não foi aberta.";
        ZoomInCommand = new RelayCommand(() => SetZoom(Math.Round((Session.Account.Zoom + 0.1) * 10) / 10));
        ZoomOutCommand = new RelayCommand(() => SetZoom(Math.Round((Session.Account.Zoom - 0.1) * 10) / 10));
        ToggleHuntCommand = new AsyncCommand(async () =>
        {
            await Session.SetHuntEnabledAsync(!Session.Account.HuntEnabled);
            OnHuntAvailabilityChanged();
            _main.OnHuntChanged();
        });

        ToggleTopCatchCommand = new RelayCommand(() => Session.AlternarTopCatch());
        FocusCommand = new RelayCommand(() => _main.ToggleFocus(Slot));
        ReloadCommand = new AsyncCommand(() => Session.ReloadAsync());
        RestartCommand = new AsyncCommand(() => Session.RestartAsync());
        ToggleOpenCommand = new AsyncCommand(async () =>
        {
            if (Session.IsRunning) Session.Close();
            else await Session.StartAsync();
        });
        DevToolsCommand = new RelayCommand(() => Session.OpenDevTools(), () => _settings.DeveloperMode && Session.Core is not null);
        BeginRenameCommand = new RelayCommand(() => { EditName = DisplayName; IsEditingName = true; });
        CommitRenameCommand = new RelayCommand(CommitRename);
        CancelRenameCommand = new RelayCommand(() => IsEditingName = false);
        RequestClearCommand = new RelayCommand(() => IsConfirmingClear = true);
        CancelClearCommand = new RelayCommand(() => IsConfirmingClear = false);
        ConfirmClearCommand = new AsyncCommand(async () =>
        {
            IsConfirmingClear = false;
            await Session.ClearDataAsync();
        });
        OpenHubCommand = new AsyncCommand(() => Session.OpenHubAsync("pokedex"));
        OpenTrackerCommand = new AsyncCommand(() => Session.OpenTrackerAsync());
        OpenToolsCommand = new AsyncCommand(() => Session.OpenToolsAsync());
    }

    public BrowserSession Session { get; }
    public int Slot => Session.Slot;
    public string ProfileName => Session.ProfileName;

    public string DisplayName => Session.Account.DisplayName;
    /// <summary>Iniciais para o avatar da barra lateral ("romask" → "RO").</summary>
    public string Initials => string.IsNullOrWhiteSpace(DisplayName) ? Slot.ToString() : DisplayName.Trim()[..Math.Min(2, DisplayName.Trim().Length)].ToUpperInvariant();
    /// <summary>A conta está entre as que o usuário escolheu usar (1 a 4).</summary>
    public bool IsVisibleInGrid => Slot <= _main.VisibleAccounts;

    public PanelRole Role
    {
        get => _role;
        set
        {
            if (!Set(ref _role, value)) return;
            OnPropertyChanged(nameof(IsCompact));
            OnPropertyChanged(nameof(IsFocused));
            OnPropertyChanged(nameof(ZoomText));
            ApplyView();
        }
    }

    public bool IsCompact => _role == PanelRole.Thumbnail;
    public bool IsFocused => _role == PanelRole.Focused;
    public bool IsRunning => Session.IsRunning;
    public string StatusDetail => Session.StatusDetail;

    public string StatusText => Session.Status switch
    {
        SessionStatus.Closed => "Fechada",
        SessionStatus.Loading => "Carregando…",
        SessionStatus.AwaitingConnection => "Aguardando login",
        SessionStatus.Loaded => "Aberta",
        SessionStatus.Connected => "Conectada",
        SessionStatus.Disconnected => "Reconectando…",
        SessionStatus.Offline => "Offline",
        SessionStatus.Error => "Erro",
        _ => "",
    };

    public Brush StatusBrush => Session.Status switch
    {
        SessionStatus.Connected => Green,
        SessionStatus.Loading => Blue,
        SessionStatus.AwaitingConnection or SessionStatus.Loaded => Amber,
        SessionStatus.Disconnected => Orange,
        SessionStatus.Error => Red,
        _ => Gray,
    };

    /// <summary>Faixa de aviso acima da página (não pode ser sobreposição: o WebView2 é um HWND).</summary>
    // Conta fechada já mostra o botão grande "Abrir esta conta"; a faixa fica só para erro/sem internet.
    public bool ShowBanner => Session.IsRunning && Session.Status is SessionStatus.Error or SessionStatus.Offline;

    public string MemoryText
    {
        get => _memoryText;
        set { if (Set(ref _memoryText, value)) OnPropertyChanged(nameof(RamRodape)); }
    }

    /// <summary>" · 312 MB" no rodapé do cartão; vazio quando ainda não há medida (sem o "·" sobrando).</summary>
    public string RamRodape => string.IsNullOrEmpty(_memoryText) ? "" : " · " + _memoryText;

    /// <summary>
    /// Cor fixa da conta nos gráficos do painel (segue a conta, nunca a posição). Paleta validada para daltonismo
    /// no fundo escuro: azul, laranja, verde-água, âmbar.
    /// </summary>
    public static readonly string[] CoresContas = { "#338CED", "#E76624", "#00A888", "#D28E05" };
    public string CorContaHex => CoresContas[(Slot - 1) % CoresContas.Length];
    public Brush CorConta => _corConta ??= Congelar((Color)ColorConverter.ConvertFromString(CorContaHex));
    private Brush? _corConta;
    private static Brush Congelar(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    /// <summary>Números crus para o painel (somas e gráficos).</summary>
    public double XpHora { get; private set; }
    public double OuroHora { get; private set; }
    public double AbatesHora { get; private set; }

    public bool IsEditingName
    {
        get => _isEditingName;
        set => Set(ref _isEditingName, value);
    }

    public string EditName
    {
        get => _editName;
        set => Set(ref _editName, value);
    }

    public bool IsConfirmingClear
    {
        get => _isConfirmingClear;
        set => Set(ref _isConfirmingClear, value);
    }

    // ------------------------------------------------------------------ bot do Top Catch

    public ICommand ToggleTopCatchCommand { get; }
    public bool TopCatchLigado => Session.TopCatchLigado;
    public string TopCatchStatus => Session.TopCatchStatus;
    public string TopCatchTooltip => (Session.TopCatchLigado ? "Bot do Top Catch ligado. Clique para desligar.\n" : "Liga o bot do Top Catch: leva esta conta às hunts com espécies que ainda faltam na semana e joga a bola nos caídos delas. Quando não falta mais nada ao alcance, volta para a hunt de antes.\n")
        + (string.IsNullOrEmpty(Session.TopCatchStatus) ? "" : "\n" + Session.TopCatchStatus);

    // ------------------------------------------------------------------ extensão /hunt

    public ICommand ToggleHuntCommand { get; }

    /// <summary>Mostra o botão da extensão no cabeçalho quando ela está baixada e ligada no app.</summary>
    public bool ShowHuntToggle => _main.HuntAvailable;

    public bool HuntEnabled => Session.Account.HuntEnabled;
    public bool HuntActive => Session.HuntActive;

    public string HuntTooltip => Session.Account.HuntEnabled
        ? "Extensão /hunt LIGADA nesta conta (clique para desligar; recarrega só esta conta)"
        : "Extensão /hunt desligada nesta conta (clique para ligar; recarrega só esta conta)";

    public void OnHuntAvailabilityChanged()
    {
        OnPropertyChanged(nameof(ShowHuntToggle));
        OnPropertyChanged(nameof(HuntEnabled));
        OnPropertyChanged(nameof(HuntTooltip));
    }

    public ICommand FocusCommand { get; }

    public ICommand ReloadCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand ToggleOpenCommand { get; }
    public ICommand DevToolsCommand { get; }
    public ICommand BeginRenameCommand { get; }
    public ICommand CommitRenameCommand { get; }
    public ICommand CancelRenameCommand { get; }
    public ICommand RequestClearCommand { get; }
    public ICommand CancelClearCommand { get; }
    public ICommand ConfirmClearCommand { get; }

    /// <summary>Chamado pela view quando o painel muda de tamanho (zoom das miniaturas depende disso).</summary>
    public void OnPanelResized(double width)
    {
        if (Math.Abs(width - _panelWidth) < 1) return;
        _panelWidth = width;
        if (_role == PanelRole.Thumbnail) ApplyView();
    }

    public void ApplyView()
    {
        var zoom = _role switch
        {
            // Miniatura: reduz por zoom para manter o layout "desktop" da página (~1280 px CSS)
            // em vez de forçar o layout mobile. A página continua visível e executando.
            PanelRole.Thumbnail when _settings.ScaleThumbnails && _panelWidth > 0 => Math.Clamp(_panelWidth / 1280.0, 0.25, 1.0),
            // Grade e foco: o zoom próprio desta conta.
            _ => Session.Account.Zoom,
        };
        Session.ApplyView(_role, zoom);
        OnPropertyChanged(nameof(ZoomText));
    }

    // ------------------------------------------------------------------ modo econômico

    public ICommand ToggleEconomyCommand { get; }

    public bool IsEconomy => Session.IsEconomy;

    /// <summary>Modo leve com a "tela mínima" do jogo (caçar, time, Depot…). Falso = só o cartão pequeno com os números.</summary>
    public bool JogarLeve
    {
        get => _jogarLeve;
        set { if (Set(ref _jogarLeve, value)) { OnPropertyChanged(nameof(ShowEconomyNotice)); OnPropertyChanged(nameof(MostrarCartaoLeve)); } }
    }
    private bool _jogarLeve;
    public ICommand AlternarJogarLeveCommand => _alternarJogarLeve ??= new RelayCommand(() => JogarLeve = !JogarLeve);
    private ICommand? _alternarJogarLeve;

    /// <summary>Modo leve: a tela mínima do jogo, quando o usuário pediu para jogar por ela.</summary>
    public bool ShowEconomyNotice => Session.IsEconomy && _jogarLeve;
    /// <summary>Modo leve: o cartão pequeno com os números (padrão).</summary>
    public bool MostrarCartaoLeve => Session.IsEconomy && !_jogarLeve;

    public string EconomyTooltip => Session.IsEconomy
        ? "Modo econômico LIGADO: a conta segue conectada e caçando sem a página do jogo. Clique para abrir o jogo."
        : "Modo econômico: fecha a página do jogo e mantém a conta conectada com um cliente leve (poucos MB). As lives continuam.";

    // ------------------------------------------------------------------ live da Twitch

    public ICommand ToggleLiveCommand { get; }
    public ICommand HideLiveCommand { get; }
    public ICommand CloseLiveCommand { get; }
    public ICommand SelectLiveCommand { get; }
    public ICommand CloseLiveTabCommand { get; }
    public ICommand ToggleLiveMuteCommand { get; }
    public ICommand OpenLiveExternallyCommand { get; }

    // ---------- Gerenciador de lives (janela "Lives") ----------
    /// <summary>Mostra esta live: escolhe a aba, abre o painel e mostra a conta grande.</summary>
    public ICommand VerLiveCommand => _verLive ??= new RelayCommand(p =>
    {
        if (p is not LiveTab t) return;
        Session.SelectLive(t);
        Session.SetLiveVisible(true);
        _main.MostrarConta(Slot);
    });
    private ICommand? _verLive;
    /// <summary>Liga/desliga o som de UMA live (sem precisar escolher a aba).</summary>
    public ICommand MutarLiveCommand => _mutarLive ??= new RelayCommand(p =>
    {
        if (p is not LiveTab { Core: { } core } t) return;
        core.IsMuted = !t.Muted;
        t.Muted = core.IsMuted;
        OnPropertyChanged(nameof(LiveMuted));
    });
    private ICommand? _mutarLive;
    /// <summary>Mostra/esconde o painel das lives desta conta (escondidas, seguem rodando e juntando pontos).</summary>
    public ICommand AlternarPainelLivesCommand => _altPainelLives ??= new RelayCommand(() => Session.SetLiveVisible(!Session.IsLiveVisible), () => Session.IsLiveOpen);
    private ICommand? _altPainelLives;
    /// <summary>Fecha todas as lives desta conta; os canais continuam guardados (reabrem com "Reabrir").</summary>
    public ICommand FecharTodasLivesCommand => _fecharTodas ??= new RelayCommand(() => Session.CloseLive(forget: false), () => Session.IsLiveOpen);
    private ICommand? _fecharTodas;
    public ICommand ReabrirLivesCommand => _reabrirLives ??= new AsyncCommand(() => Session.OpenSavedLivesAsync(), () => Session.IsRunning && Session.SavedLiveChannels.Count > 0);
    private ICommand? _reabrirLives;
    public string LivesResumoTexto => Session.IsLiveOpen
        ? $"{Session.LiveCount} aberta(s){(LiveMemoryText.Length > 0 ? " · " + LiveMemoryText : "")}{(Session.IsLiveVisible ? " · painel na tela" : " · em segundo plano")}"
        : Session.SavedLiveChannels.Count > 0 ? $"nenhuma aberta · {Session.SavedLiveChannels.Count} canal(is) guardado(s)" : "nenhuma live";
    public string PainelLivesTexto => Session.IsLiveVisible ? "Esconder painel" : "Mostrar painel";

    private string _liveMemoryText = "";

    public bool IsLiveOpen => Session.IsLiveOpen;
    public int LiveCount => Session.LiveCount;
    /// <summary>Painel das lives na tela (aberto E visível). Escondido, as lives seguem rodando.</summary>
    public bool ShowLive => Session.IsLiveOpen && (Session.IsLiveVisible || Session.IsLiveBooting);

    /// <summary>Divisória só com o painel visível de verdade (não durante a faixa de inicialização).</summary>
    public bool ShowLiveSplitter => Session.IsLiveOpen && Session.IsLiveVisible;
    public bool LiveMuted => Session.LiveMuted;
    public bool HasLiveChannel => Session.IsLiveOpen || Session.SavedLiveChannels.Count > 0;

    /// <summary>"3 lives" ao lado do 📺 (vazio sem lives).</summary>
    public string LiveCountText => Session.LiveCount > 0 ? Session.LiveCount.ToString() : "";

    private void OnLiveTabChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LiveTab.Pontos) or nameof(LiveTab.PodeResgatar))
        {
            OnPropertyChanged(nameof(PontosText));
            OnPropertyChanged(nameof(PontosTooltip));
        }
    }

    /// <summary>Pontos das lives no cabeçalho: "1.234 pts · 2 ✓" (✓ = canais onde já dá para resgatar 1 h de XP).</summary>
    public string PontosText
    {
        get
        {
            var com = Session.Lives.Where(l => l.Pontos is not null).ToList();
            if (com.Count == 0) return "";
            var pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
            // Cada live com o saldo dela: "rodil 160 · kennzy 588 ✓ · yoda 340 ✓" (✓ = já dá para resgatar 1 h de XP).
            return string.Join(" · ", com.Select(l => $"{(l.IsKick ? l.Channel[BrowserSession.KickPrefix.Length..] : l.Channel)} {l.Pontos!.Value.ToString("N0", pt)}{(l.PodeResgatar ? " ✓" : "")}"));
        }
    }

    public string PontosTooltip => string.Join(Environment.NewLine, Session.Lives.Where(l => l.Pontos is not null)
        .Select(l => $"{l.DisplayName}: {l.Pontos!.Value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}{(l.PodeResgatar ? " ✓ já dá para resgatar" : "")}"));

    private string ChannelList => string.Join(", ", Session.Lives.Select(l => l.DisplayName));

    public string LiveToggleTooltip => Session.IsLiveOpen
        ? Session.IsLiveVisible
            ? $"Esconder o painel de lives (as {Session.LiveCount} continuam abertas em segundo plano)"
            : $"{Session.LiveCount} live(s) em segundo plano: {ChannelList}{(LiveMemoryText.Length > 0 ? $" — {LiveMemoryText}" : "")}. Clique para ver."
        : Session.SavedLiveChannels.Count > 0
            ? $"Reabrir as lives guardadas: {string.Join(", ", Session.SavedLiveChannels)}"
            : "Abra canais pela tela \"Twitch\" do jogo";

    public string LiveMemoryText
    {
        get => _liveMemoryText;
        set
        {
            if (Set(ref _liveMemoryText, value)) { OnPropertyChanged(nameof(LiveToggleTooltip)); OnPropertyChanged(nameof(LivesResumoTexto)); }
        }
    }

    /// <summary>Proporção game/live dentro do painel, salva por conta (a divisória arrasta).</summary>
    public System.Windows.GridLength GameRowHeight
    {
        get => new(1 - Session.Account.LiveSplit, System.Windows.GridUnitType.Star);
        set { if (value.IsStar) UpdateLiveSplit(gameStar: value.Value, liveStar: null); }
    }

    public System.Windows.GridLength LiveRowHeight
    {
        get => ShowLiveSplitter ? new(Session.Account.LiveSplit, System.Windows.GridUnitType.Star)
             : ShowLive ? new(2) // faixa mínima enquanto a live escondida inicializa
             : new(0);
        set { if (value.IsStar && ShowLiveSplitter) UpdateLiveSplit(gameStar: null, liveStar: value.Value); }
    }

    private double? _pendingGameStar, _pendingLiveStar;

    // O GridSplitter ajusta as duas linhas em sequência; só com os dois valores dá para saber a proporção.
    private void UpdateLiveSplit(double? gameStar, double? liveStar)
    {
        if (gameStar is not null) _pendingGameStar = gameStar;
        if (liveStar is not null) _pendingLiveStar = liveStar;
        if (_pendingGameStar is not { } g || _pendingLiveStar is not { } l || g + l <= 0) return;
        Session.Account.LiveSplit = Math.Clamp(l / (g + l), 0.15, 0.85);
        _pendingGameStar = _pendingLiveStar = null;
        _main.SaveSettingsSoon();
    }

    /// <summary>Chamado pela view quando a área da live muda de largura: zoom para manter vídeo + chat.</summary>
    public void OnLiveResized(double width)
    {
        // Site completo: abaixo de ~1300 px CSS a Twitch esconde o chat, e o bônus depende do chat
        // conectado. Modo leve: a página do app já põe o chat ao lado do player, sem precisar de zoom.
        if (width > 0) Session.SetLiveZoom(_settings.LiveLightMode ? 1.0 : Math.Clamp(width / 1300.0, 0.3, 1.0));
    }

    private void OnLiveChanged()
    {
        OnPropertyChanged(nameof(IsLiveOpen));
        OnPropertyChanged(nameof(ShowLive));
        OnPropertyChanged(nameof(ShowLiveSplitter));
        OnPropertyChanged(nameof(LiveCount));
        OnPropertyChanged(nameof(LiveCountText));
        OnPropertyChanged(nameof(LiveMuted));
        OnPropertyChanged(nameof(HasLiveChannel));
        OnPropertyChanged(nameof(LiveToggleTooltip));
        OnPropertyChanged(nameof(GameRowHeight));
        OnPropertyChanged(nameof(LiveRowHeight));
        if (!Session.IsLiveOpen) LiveMemoryText = "";
        OnPropertyChanged(nameof(LivesResumoTexto));
        OnPropertyChanged(nameof(PainelLivesTexto));
        CommandManager.InvalidateRequerySuggested();
    }

    // ------------------------------------------------------------------ zoom por conta

    public ICommand ResetZoomCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand OpenHubCommand { get; }
    public ICommand OpenTrackerCommand { get; }
    public ICommand OpenToolsCommand { get; }

    /// <summary>"110%"; vazio em 100% e nas miniaturas.</summary>
    public string ZoomText => _role == PanelRole.Thumbnail || Math.Abs(Session.Account.Zoom - 1.0) < 0.005
        ? ""
        : $"{Session.Account.Zoom * 100:0}%";

    public void SetZoom(double zoom)
    {
        Session.Account.Zoom = Math.Clamp(zoom, 0.25, 3.0);
        ApplyView();
        _main.SaveSettingsSoon();
    }

    /// <summary>
    /// Sem nome escolhido à mão, a conta se chama pelo nick do jogador (lido do jogo). Chamado pelo relógio da janela.
    /// Para voltar ao nick depois de renomear: renomear deixando o campo vazio.
    /// </summary>
    public void AtualizarNick()
    {
        if (Session.Account.NomeManual) return;
        var nick = Session.Game.Nick?.Trim();
        if (string.IsNullOrEmpty(nick) || nick == Session.Account.DisplayName) return;
        Session.Account.DisplayName = nick.Length > 40 ? nick[..40] : nick;
        Session.Account.NomeAutomatico = true;
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Initials));
        _main.SaveSettingsSoon();
        LoggingService.Log.Info($"[conta{Slot}] Nome automático pelo nick: {Session.Account.DisplayName}.");
    }

    private void CommitRename()
    {
        var name = (EditName ?? "").Trim();
        if (name.Length == 0 && Session.Account.NomeManual)
        {
            // Campo vazio: volta a usar o nick do jogo.
            Session.Account.NomeManual = false;
            Session.Account.DisplayName = Session.Game.Nick?.Trim() is { Length: > 0 } n ? n : $"Conta {Slot}";
            Session.Account.NomeAutomatico = true;
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Initials));
            _main.SaveSettings();
        }
        else if (name.Length > 0)
        {
            Session.Account.DisplayName = name.Length > 40 ? name[..40] : name;
            Session.Account.NomeManual = true;
            Session.Account.NomeAutomatico = false;
            OnPropertyChanged(nameof(DisplayName));
            _main.SaveSettings();
            LoggingService.Log.Info($"[conta{Slot}] Renomeada (perfil {ProfileName} inalterado).");
        }
        IsEditingName = false;
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(BrowserSession.Status):
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusBrush));
                OnPropertyChanged(nameof(ShowBanner));
                OnPropertyChanged(nameof(Estado));
                OnPropertyChanged(nameof(LinhaCurta));
                _main.OnSessionStatusChanged();
                break;
            case nameof(BrowserSession.TopCatchLigado):
            case nameof(BrowserSession.TopCatchStatus):
                OnPropertyChanged(nameof(TopCatchLigado));
                OnPropertyChanged(nameof(TopCatchStatus));
                OnPropertyChanged(nameof(TopCatchTooltip));
                if (e.PropertyName == nameof(BrowserSession.TopCatchStatus) && Session.TopCatchStatus.Length > 0 && !Session.TopCatchLigado) _main.Notice = $"{DisplayName} · Top Catch: {Session.TopCatchStatus}";
                break;
            case nameof(BrowserSession.StatusDetail):
                OnPropertyChanged(nameof(StatusDetail));
                break;
            case nameof(BrowserSession.IsEconomy):
                OnPropertyChanged(nameof(IsEconomy));
                OnPropertyChanged(nameof(ShowEconomyNotice));
                OnPropertyChanged(nameof(MostrarCartaoLeve));
                OnPropertyChanged(nameof(EconomyTooltip));
                OnPropertyChanged(nameof(Estado));
                CommandManager.InvalidateRequerySuggested();
                break;
            case nameof(BrowserSession.IsRunning):
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(ShowBanner));
                if (!Session.IsRunning) MemoryText = "";
                OnPropertyChanged(nameof(Estado));
                OnPropertyChanged(nameof(LinhaCurta));
                CommandManager.InvalidateRequerySuggested();
                break;
            case nameof(BrowserSession.IsLiveOpen):
            case nameof(BrowserSession.IsLiveVisible):
            case nameof(BrowserSession.IsLiveBooting):
            case nameof(BrowserSession.LiveCount):
            case nameof(BrowserSession.LiveChannel):
            case nameof(BrowserSession.SelectedLive):
                OnLiveChanged();
                break;
            case nameof(BrowserSession.LiveMuted):
                OnPropertyChanged(nameof(LiveMuted));
                break;
            case nameof(BrowserSession.HuntActive):
                OnPropertyChanged(nameof(HuntActive));
                OnPropertyChanged(nameof(HuntEnabled));
                OnPropertyChanged(nameof(HuntTooltip));
                _main.OnHuntChanged();
                break;
            case nameof(BrowserSession.WebView):
                // Novo controle (reinício): reaplica zoom/meta de memória.
                if (Session.WebView is not null) ApplyView();
                break;
        }
    }

    // ------------------------------------------------------------------ ilha, pílulas e cartão mini

    private const int HistoricoMax = 40; // 40 amostras de 30 s = os últimos 20 min no mini-gráfico
    private readonly List<double> _histXp = new(), _histOuro = new();
    private DateTime _ultimaAmostra = DateTime.MinValue;
    private int _shiniesVistos = -1, _shiniesCapturados = -1;

    /// <summary>Mini-gráfico de XP/h (amostras a cada 30 s). Uma lista nova a cada amostra, para o binding redesenhar.</summary>
    public IReadOnlyList<double> HistoricoXp { get; private set; } = Array.Empty<double>();
    public IReadOnlyList<double> HistoricoOuro { get; private set; } = Array.Empty<double>();

    public string NivelTexto => Session.Game.Level > 0 ? $"Nv {Session.Game.Level}" : "";
    public string NivelNumero => Session.Game.Level > 0 ? Session.Game.Level.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) : "—";
    public string XpHoraTexto { get; private set; } = "—";
    public string OuroHoraTexto { get; private set; } = "—";
    public string AbatesHoraTexto { get; private set; } = "—";
    public string HuntTexto => Session.Game.HuntAtual?.Nome ?? (Session.IsRunning ? "sem hunt" : "");
    public string AtivoTexto => Session.Game.Ativo is { } p ? $"{p.Nome} Nv {p.Level}" : "";
    public string OuroTexto => Session.Game.Gold > 0 ? SummaryBuilder.Curto(Session.Game.Gold) : "";
    public bool Vip => Session.Game.Vip;
    public string ShiniesTexto
    {
        get
        {
            return $"{ShiniesVistosTexto} · {ShiniesCapturadosTexto}";
        }
    }
    /// <summary>Os shinies que a conta VIU na sessão (a bola revela), capturados ou não.</summary>
    public string ShiniesVistosTexto => Session.Stats.ShiniesVistos is var n && n == 1 ? "1 shiny visto" : $"{n} shiny vistos";
    // ---- PvP: pontos da temporada (Tracker) e o ranking do mês, que premia do 1º ao 2000º
    private static string Milhar(long n) => n.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
    public string PvpPontosTexto => PvpRankService.Obter(Session.Game.Nick) is var (r, sem) && r is not null ? Milhar(r.Pontos) : sem ? "0" : "—";
    public string PvpPontosDica => PvpRankService.Obter(Session.Game.Nick).Rank is { } r
        ? $"Pontos da temporada atual do PvP: {r.Nome}{(r.Posicao is { } p ? $", {Milhar(p)}º no ranking da temporada" : "")}"
        : "Pontos da temporada atual do PvP";
    public string PvpMesPontosTexto => Session.PvpMes is { } p ? Milhar(p.Pontos) : "—";
    public string PvpMesVagaTexto => Session.PvpMes is not { } p ? "—" : p.Vaga is { } v ? $"{Milhar(v)}º" : "fora";
    public bool PvpMesPremiado => Session.PvpMes?.Vaga is not null;
    /// <summary>Embaixo dos números: o prêmio de agora, ou o que falta para entrar.</summary>
    public string PvpMesDetalhe => Session.PvpMes switch
    {
        null => "Esperando o jogo mandar a colocação do mês…",
        { Vaga: not null, Premio: > 0 } p => $"Prêmio nesta posição, por enquanto: {Milhar(p.Premio)} gemas",
        { Vaga: not null } => "Dentro da premiação (1º ao 2.000º)",
        { Motivo: "equipe" } => "A equipe do jogo não entra na premiação",
        { Motivo: "banido" } => "Conta fora do ranking do mês",
        { Motivo: "conta" } => "Conta nova demais para a premiação deste mês",
        { } p when p.Validas < p.PartidasMin => $"Faltam {p.PartidasMin - p.Validas} partidas válidas para entrar na premiação ({p.Validas}/{p.PartidasMin})",
        { Pontos: <= 0 } => "Sem pontos neste mês",
        _ => "Fora das 2.000 posições premiadas",
    };

    public string ShiniesVistosNumero => Session.Stats.ShiniesVistos.ToString();
    public string ShiniesCapturadosNumero => Session.Stats.ShiniesCapturados.ToString();
    public string ShiniesCapturadosTexto => Session.Stats.ShiniesCapturados is var n && n == 1 ? "1 capturado" : $"{n} capturados";
    public string CapturasTexto => $"{Session.Stats.Capturas} capt.";
    public string SessaoTexto => Session.IsRunning ? SummaryBuilder.Duracao(DateTime.UtcNow - Session.Stats.Inicio) : "";
    /// <summary>Uma linha para a pílula e a ilha: "Nv 245 · 1,2M XP/h".</summary>
    public string LinhaCurta => !Session.IsRunning ? "fechada"
        : NivelTexto.Length == 0 ? StatusText
        : $"{NivelTexto} · {XpHoraTexto} XP/h";
    /// <summary>Estado em uma palavra para o ponto colorido das pílulas: jogando, leve (-RAM), fechada, atenção.</summary>
    public string Estado => !Session.IsRunning ? "fechada"
        : Session.IsEconomy ? "leve"
        : Session.Status is SessionStatus.Error or SessionStatus.Offline or SessionStatus.Disconnected ? "atencao"
        : Session.Status == SessionStatus.Connected ? "jogando" : "abrindo";
    public bool EhAtiva => _main.FocusedAccount == this;

    // ---------- Cartão do Modo -RAM (tudo da sessão; atualiza a cada 1 s enquanto aparece) ----------
    public sealed record ChipDrop(string Texto, bool Raro, string? Icone)
    {
        public bool TemIcone => Icone is not null;
    }
    public sealed record Aviso(string Texto, string Cor);

    public string OuroSessaoTexto { get; private set; } = "—";
    public string OuroAutovendaTexto { get; private set; } = "—";
    public string XpSessaoTexto { get; private set; } = "—";
    public string AbatesSessaoTexto { get; private set; } = "—";
    public IReadOnlyList<ChipDrop> DropsSessao { get; private set; } = Array.Empty<ChipDrop>();
    public IReadOnlyList<ChipDrop> DropsOutland { get; private set; } = Array.Empty<ChipDrop>();
    public string DropsOutlandTitulo { get; private set; } = "Drops da Outland";
    public bool SemDropsSessao => DropsSessao.Count == 0;
    public bool SemDropsOutland => DropsOutland.Count == 0;
    public IReadOnlyList<Services.CartaoLinha> LinhasCartao { get; private set; } = Array.Empty<Services.CartaoLinha>();
    public IReadOnlyList<Aviso> AvisosConta { get; private set; } = Array.Empty<Aviso>();
    /// <summary>"Nv 2.122 em ~6h35": previsão do próximo nível do POKÉMON (começo da linha "Próx. nível"); vazio sem previsão.</summary>
    public string ProximoNivelCurto { get; private set; } = "";
    /// <summary>"Ultra Ball 784 · ~45 min" (pokébolas, sem o resto).</summary>
    public string BolasCurto { get; private set; } = "";
    public string? BolaIcone { get; private set; }
    public bool TemBolas => BolasCurto.Length > 0;
    /// <summary>"+45% XP": o bônus total do treinador agora (do servidor); vazio sem dados.</summary>
    public string BonusXpTexto { get; private set; } = "";
    public string BonusXpDica { get; private set; } = "";
    public bool TemBonusXp => BonusXpTexto.Length > 0;
    /// <summary>"Evento +20% · 10h26" quando há evento de XP ligado.</summary>
    public string EventoTexto { get; private set; } = "";
    public bool TemEvento => EventoTexto.Length > 0;
    public sealed record ParteBonus(string Texto, bool Evento);
    /// <summary>Cada parte do bônus (VIP +50%, Evento +20% · 10h21, Guild 2º +5%…).</summary>
    public IReadOnlyList<ParteBonus> BonusPartes { get; private set; } = Array.Empty<ParteBonus>();
    /// <summary>"Treinador +108% · Pokémon +90%" (ou só o total quando é igual).</summary>
    public string BonusTotalTexto { get; private set; } = "";

    private static string NomeBonus(string id) => id switch
    {
        "vip" => "VIP", "boostXp" => "XP Boost", "boostPokexp" => "Boost Pokémon", "guildBoost" => "Boost Guild", "guild" => "Guild",
        "twitch" => "Twitch", "kick" => "Kick", "atrasados" => "Atrasados", "sacrificio" => "Sacrifício", "evento" => "Evento",
        "raid" => "Raid", "outros" => "Outros", _ => id,
    };

    private string _sigBonus = "";

    /// <summary>"Juice": shiny, drop raro ou nível novo — o cartão solta confete. O texto é o motivo.</summary>
    public event Action<string>? Celebrar;
    private long _ultimoNivel = -1, _ultimoNivelPkm = -1, _ultimosRaros = -1;

    private void VerCelebracoes(string? eventoShiny)
    {
        var g = Session.Game; var st = Session.Stats;
        if (eventoShiny is not null) Celebrar?.Invoke("shiny");
        if (g.Level > 0) { if (_ultimoNivel > 0 && g.Level > _ultimoNivel) Celebrar?.Invoke("nivel"); _ultimoNivel = g.Level; }
        if (g.Ativo is { } p) { if (_ultimoNivelPkm > 0 && p.Level > _ultimoNivelPkm) Celebrar?.Invoke("nivelPkm"); _ultimoNivelPkm = p.Level; }
        var raros = st.Drops(false).Where(d => d.Raro).Sum(d => d.Qtd);
        if (_ultimosRaros >= 0 && raros > _ultimosRaros) Celebrar?.Invoke("raro");
        _ultimosRaros = raros;
    }
    private void AtualizarBonus()
    {
        string bonus = "", dica = "", evento = "";
        if (Session.IsRunning && Session.Game.BonusXp() is { } bx)
        {
            static string P(double m) => $"+{Math.Round((m - 1) * 100):0}%";
            bonus = $"{P(bx.Treinador)} XP";
            dica = Math.Abs(bx.Treinador - bx.Pokemon) < 1e-6 ? $"Bônus de XP agora: {P(bx.Treinador)}" : $"Bônus de XP agora: {P(bx.Treinador)} treinador · {P(bx.Pokemon)} Pokémon";
            if (bx.Partes.FirstOrDefault(pt => pt.Id == "evento") is { } ev)
            {
                var resta = ev.Resta is { } r ? (r.TotalHours >= 24 ? $"{r.TotalDays:0.#}d" : r.TotalHours >= 1 ? $"{(int)r.TotalHours}h{r.Minutes:00}" : $"{Math.Max(1, r.Minutes)} min") : "";
                evento = $"Evento {P(Math.Max(ev.Treinador, ev.Pokemon))}{(resta.Length > 0 ? " · " + resta : "")}";
            }
        }
        var partes = new List<ParteBonus>(); var total = "";
        if (Session.IsRunning && Session.Game.BonusXp() is { } bx2)
        {
            static string P2(double m) => $"+{Math.Round((m - 1) * 100):0}%";
            total = Math.Abs(bx2.Treinador - bx2.Pokemon) < 1e-6 ? $"Bônus de XP {P2(bx2.Treinador)}" : $"Treinador {P2(bx2.Treinador)} · Pokémon {P2(bx2.Pokemon)}";
            foreach (var pt in bx2.Partes)
            {
                var val = Math.Abs(pt.Treinador - pt.Pokemon) < 1e-6 ? P2(pt.Treinador) : pt.Pokemon == 1 ? $"{P2(pt.Treinador)} trein." : pt.Treinador == 1 ? $"{P2(pt.Pokemon)} Pkm" : $"{P2(pt.Treinador)}/{P2(pt.Pokemon)}";
                var resta = pt.Resta is { } r ? (r.TotalHours >= 24 ? $" · {r.TotalDays:0.#}d" : r.TotalHours >= 1 ? $" · {(int)r.TotalHours}h{r.Minutes:00}" : $" · {Math.Max(1, r.Minutes)} min") : "";
                partes.Add(new ParteBonus($"{NomeBonus(pt.Id)} {val}{resta}", pt.Id == "evento"));
            }
        }
        var sigB = total + string.Join("|", partes.Select(x => x.Texto));
        if (bonus == BonusXpTexto && evento == EventoTexto && dica == BonusXpDica && sigB == _sigBonus) return;
        _sigBonus = sigB;
        BonusXpTexto = bonus; BonusXpDica = dica; EventoTexto = evento; BonusPartes = partes; BonusTotalTexto = total;
        foreach (var n in new[] { nameof(BonusXpTexto), nameof(BonusXpDica), nameof(TemBonusXp), nameof(EventoTexto), nameof(TemEvento), nameof(BonusPartes), nameof(BonusTotalTexto) }) OnPropertyChanged(n);
    }
    private bool _verDetalhes;
    public bool VerDetalhes { get => _verDetalhes; set => Set(ref _verDetalhes, value); }
    public ICommand AlternarDetalhesCommand => _altDet ??= new RelayCommand(() => VerDetalhes = !VerDetalhes);
    private ICommand? _altDet;
    public IReadOnlyList<string> UltimosEventos { get; private set; } = Array.Empty<string>();
    public bool SemEventos => UltimosEventos.Count == 0;
    private string _sigDetalhes = "";

    public ICommand ZerarDropsOutlandCommand => _zerarDrops ??= new RelayCommand(() =>
    {
        Services.DropsOutlandSalvos.Instance.Zerar(Slot);
        _sigDetalhes = "";
        AtualizarDetalhes(null, Array.Empty<Services.Alerta>());
    });
    private ICommand? _zerarDrops;

    /// <summary>Atualiza o cartão grande do -RAM. Só avisa a tela do que mudou (as listas não são recriadas à toa).</summary>
    public void AtualizarDetalhes(Services.ContaCartao? cartao, IEnumerable<Services.Alerta> alertas)
    {
        Session.Game.FecharVendas();
        var st = Session.Stats;
        static string N(long v) => v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        // Ouro ganho = abates/boss + o que entrou de verdade com as vendas (não a estimativa das capturas).
        var ouroReal = st.Ouro - st.OuroCapturas + st.OuroVendas;
        OuroSessaoTexto = ouroReal == 0 && st.Abates == 0 ? "—" : Services.SummaryBuilder.Curto(ouroReal, true);
        OuroAutovendaTexto = st.OuroVendas > 0 ? "+" + Services.SummaryBuilder.Curto(st.OuroVendas, true) : "—";
        XpSessaoTexto = st.XpTreinador > 0 ? "+" + Services.SummaryBuilder.Curto(st.XpTreinador) : "—";
        AbatesSessaoTexto = st.Abates > 0 ? N(st.Abates) : "—";
        foreach (var n in new[] { nameof(OuroSessaoTexto), nameof(OuroAutovendaTexto), nameof(XpSessaoTexto), nameof(AbatesSessaoTexto) }) OnPropertyChanged(n);

        static string? Icone(string nome) => Services.ItemIcones.Url(nome, Services.EconomySessionStats.IdDoEspecial(nome));
        var drops = st.Drops(false).Select(d => new ChipDrop($"{d.Nome} ×{N(d.Qtd)}", d.Raro, Icone(d.Nome))).ToList();
        var outl = Services.DropsOutlandSalvos.Instance.Da(Slot).Select(d => new ChipDrop($"{d.Nome} ×{N(d.Qtd)}", d.Raro, Icone(d.Nome))).ToList();
        var linhas = cartao?.Linhas.Where(l => l.Rotulo != "Sessão").ToList() ?? (IReadOnlyList<Services.CartaoLinha>)LinhasCartao;
        var avisos = alertas.Where(a => a.Slot == Slot).Select(a => new Aviso(a.Texto, a.TextoCor)).ToList();
        var eventos = new List<string>(); // o registro não aparece no cartão (pedido do usuário)
        var sig = string.Join("|", drops.Select(d => d.Texto + d.Icone)) + "#" + string.Join("|", outl.Select(d => d.Texto + d.Icone)) + "#"
                  + string.Join("|", linhas.Select(l => l.Rotulo + l.Valor + l.Cor)) + "#" + string.Join("|", avisos.Select(a => a.Texto)) + "#" + string.Join("|", eventos);
        static string Curta(string v, int partes) => string.Join(" · ", v.Split(" · ").Take(partes)
            .Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"\s*\(.*?\)", "").Replace(" no ritmo atual", "").Trim()));
        var prox = linhas.FirstOrDefault(l => l.Rotulo.Contains("nível", StringComparison.OrdinalIgnoreCase) && l.Rotulo.Contains("Próx", StringComparison.OrdinalIgnoreCase));
        ProximoNivelCurto = prox is null ? "" : Curta(prox.Valor, 1);
        var bolas = linhas.FirstOrDefault(l => l.Rotulo == "Pokébolas");
        BolasCurto = bolas is null ? "" : Curta(bolas.Valor.Replace(" — acabaram", " · acabaram"), 2);
        var nomeBola = BolasCurto.Split(" · ")[0];
        nomeBola = System.Text.RegularExpressions.Regex.Replace(nomeBola, @"\s+[\d.,]+$", "");
        BolaIcone = nomeBola.Length > 0 ? Services.ItemIcones.Url(nomeBola) : null;
        foreach (var n in new[] { nameof(ProximoNivelCurto), nameof(BolasCurto), nameof(BolaIcone), nameof(TemBolas) }) OnPropertyChanged(n);
        if (sig == _sigDetalhes) return;
        _sigDetalhes = sig;
        DropsSessao = drops; DropsOutland = outl; LinhasCartao = linhas; AvisosConta = avisos; UltimosEventos = eventos;
        DropsOutlandTitulo = $"Drops da Outland · desde {Services.DropsOutlandSalvos.Instance.Desde:dd/MM}";
        foreach (var n in new[] { nameof(DropsSessao), nameof(DropsOutland), nameof(DropsOutlandTitulo), nameof(SemDropsSessao), nameof(SemDropsOutland),
                     nameof(LinhasCartao), nameof(AvisosConta), nameof(UltimosEventos), nameof(SemEventos) })
            OnPropertyChanged(n);
    }


    /// <summary>Progresso do treinador no nível (0–1), só quando o jogo mandou os números de XP; senão null (sem barra inventada).</summary>
    public double? ProgressoNivel
    {
        get
        {
            var g = Session.Game;
            if (!Session.IsRunning || g.XpProximo <= g.XpNivel || g.XpProximo <= 0) return null;
            return Math.Clamp((double)(g.Xp - g.XpNivel) / (g.XpProximo - g.XpNivel), 0, 1);
        }
    }
    public bool TemProgresso => ProgressoNivel.HasValue;
    public string ProgressoPct => ProgressoNivel is { } pp ? $"{pp:P0}" : "";

    /// <summary>Pokémon em campo: progresso no nível (0–1) só quando o jogo mandou o XP dele.</summary>
    public double? PokemonProgresso
    {
        get
        {
            if (!Session.IsRunning || Session.Game.Ativo is not { } p) return null;
            if (p.Xp is not { } x || p.XpNivel is not { } a || p.XpProximo is not { } b || b <= a) return null;
            return Math.Clamp((double)(x - a) / (b - a), 0, 1);
        }
    }
    public bool TemPokemonProgresso => PokemonProgresso.HasValue;
    public double PokemonProgressoValor => PokemonProgresso ?? 0;
    public string PokemonPct => PokemonProgresso is { } pp ? $"{pp:P0}" : "";
    public string PokemonNivelTexto => Session.Game.Ativo is { } p ? $"{p.Nome} · Nv {p.Level.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}" : "";
    public string PokemonProgressoTexto => PokemonProgresso is { } pp && Session.Game.Ativo is { } p2 ? $"{pp:P0} para o nível {p2.Level + 1:N0}" : "XP do Pokémon ainda não chegou";

    public double ProgressoNivelValor => ProgressoNivel ?? 0;
    public string ProgressoNivelTexto => ProgressoNivel is { } p ? $"{p:P0} para o nível {Session.Game.Level + 1}" : "XP do nível ainda não chegou";
    public void AvisarAtiva() => OnPropertyChanged(nameof(EhAtiva));

    /// <summary>
    /// O relógio da janela (a cada 5 s) chama: nick, números do cartão e da ilha; a cada 30 s guarda uma amostra no
    /// mini-gráfico. Devolve um evento curto para a ilha quando aparece um shiny novo (ou null).
    /// </summary>
    public string? AtualizarNumeros()
    {
        AtualizarNick();
        try { AtualizarBonus(); } catch { }
        string? evento = null;
        var st = Session.Stats;
        if (Session.IsRunning)
        {
            var (ouro, xp, abates) = st.PorHoraNaHunt();
            XpHora = xp; OuroHora = ouro; AbatesHora = abates;
            XpHoraTexto = SummaryBuilder.Curto(xp);
            OuroHoraTexto = SummaryBuilder.Curto(ouro);
            AbatesHoraTexto = SummaryBuilder.Curto(abates);
            if (DateTime.UtcNow - _ultimaAmostra >= TimeSpan.FromSeconds(30))
            {
                _ultimaAmostra = DateTime.UtcNow;
                Amostra(_histXp, xp); Amostra(_histOuro, ouro);
                HistoricoXp = _histXp.ToArray(); HistoricoOuro = _histOuro.ToArray();
                OnPropertyChanged(nameof(HistoricoXp)); OnPropertyChanged(nameof(HistoricoOuro));
            }
            if (_shiniesVistos >= 0 && st.ShiniesVistos > _shiniesVistos)
                evento = $"✨ Shiny em {DisplayName}!";
            if (_shiniesCapturados >= 0 && st.ShiniesCapturados > _shiniesCapturados)
                evento = $"✨ {DisplayName} capturou um shiny!";
            _shiniesVistos = st.ShiniesVistos;
            _shiniesCapturados = st.ShiniesCapturados;
        }
        else
        {
            XpHoraTexto = OuroHoraTexto = AbatesHoraTexto = "—";
            XpHora = OuroHora = AbatesHora = 0;
        }
        foreach (var n in new[] { nameof(XpHoraTexto), nameof(OuroHoraTexto), nameof(AbatesHoraTexto), nameof(NivelTexto), nameof(NivelNumero), nameof(HuntTexto),
                     nameof(AtivoTexto), nameof(OuroTexto), nameof(Vip), nameof(PvpPontosTexto), nameof(PvpPontosDica), nameof(PvpMesPontosTexto), nameof(PvpMesVagaTexto), nameof(PvpMesPremiado), nameof(PvpMesDetalhe), nameof(ShiniesTexto), nameof(ShiniesVistosTexto), nameof(ShiniesCapturadosTexto), nameof(ShiniesVistosNumero), nameof(ShiniesCapturadosNumero), nameof(CapturasTexto), nameof(SessaoTexto),
                     nameof(LinhaCurta), nameof(Estado), nameof(TemProgresso), nameof(ProgressoNivelValor), nameof(ProgressoNivelTexto), nameof(ProgressoPct),
                     nameof(TemPokemonProgresso), nameof(PokemonProgressoValor), nameof(PokemonPct), nameof(PokemonNivelTexto), nameof(PokemonProgressoTexto) })
            OnPropertyChanged(n);
        if (Session.IsRunning) try { VerCelebracoes(evento); } catch { }
        return evento;
    }

    private static void Amostra(List<double> h, double v)
    {
        h.Add(v);
        if (h.Count > HistoricoMax) h.RemoveAt(0);
    }

    private static Brush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
