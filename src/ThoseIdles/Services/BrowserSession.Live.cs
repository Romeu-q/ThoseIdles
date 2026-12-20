using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using ThoseIdles.Mvvm;

namespace ThoseIdles.Services;

/// <summary>Uma live (Twitch ou Kick) aberta numa conta (uma "aba"). Todas usam o perfil da conta.</summary>
public sealed class LiveTab : ObservableObject
{
    private WebView2? _view;
    private bool _booting, _selected, _panelVisible, _muted = true;
    private string _status = "";

    public LiveTab(string channel) => Channel = channel;

    /// <summary>Identificador: "canal" (Twitch) ou "kick:canal" (Kick).</summary>
    public string Channel { get; }

    public bool IsKick => BrowserSession.IsKickId(Channel);

    /// <summary>Nome para a tela: "canal" ou "canal (Kick)".</summary>
    public string DisplayName => IsKick ? $"{Channel[BrowserSession.KickPrefix.Length..]} (Kick)" : Channel;

    private long? _pontos;
    /// <summary>Saldo de pontos do canal (lido da página da live; null = ainda não deu para ler).</summary>
    public long? Pontos
    {
        get => _pontos;
        internal set { if (Set(ref _pontos, value)) { OnPropertyChanged(nameof(Rotulo)); OnPropertyChanged(nameof(PodeResgatar)); } }
    }

    /// <summary>Preço de 1 hora de +15% XP no canal: Twitch 300 pontos, Kick 200 (aviso 45 do jogo).</summary>
    public int CustoXp => IsKick ? 200 : 300;

    /// <summary>Já dá para resgatar pelo menos 1 hora de +15% XP.</summary>
    public bool PodeResgatar => _pontos >= CustoXp;

    /// <summary>Nome da aba com o saldo: "canal · 1.234".</summary>
    public string Rotulo => (_pontos is { } p ? $"{DisplayName} · {p.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}" : DisplayName)
        + (BonusMeta.Achar(_meta) is { } m ? $" → {m.Curto}" : "");

    /// <summary>Baús de bônus da Twitch pegos nesta aba desde que abriu.</summary>
    public int Baus { get; internal set; }

    internal bool DiagnosticoPontos;

    private string? _meta;
    /// <summary>O bônus que esta live resgata sozinha quando os pontos chegam no preço (chave de <see cref="BonusMeta"/>).</summary>
    /// <summary>Preço da recompensa da meta lido na página (Kick: cada canal tem o seu); 0 = ainda não sabe.</summary>
    public long CustoMeta { get; set; }

    public string? Meta
    {
        get => _meta;
        internal set { if (Set(ref _meta, value)) OnPropertyChanged(nameof(Rotulo)); }
    }
    internal DateTime ProximoResgate;
    internal DateTime ErroDeRedeEm;
    internal bool Resgatando;

    private IReadOnlyList<string>? _recompensas;
    /// <summary>As recompensas do PokeIdle que este canal tem (chaves de BonusMeta); null = ainda não leu.</summary>
    public IReadOnlyList<string>? Recompensas { get => _recompensas; internal set => Set(ref _recompensas, value); }
    internal DateTime RecompensasLidasEm;
    internal bool LendoRecompensas;

    /// <summary>Checagens seguidas em que o canal estava offline (o jogo não o lista ao vivo).</summary>
    internal int OfflineSeguidas;

    // Baú pego: a página escondida da Twitch demora a mostrar os +50; o app soma na hora até a página alcançar.
    internal long? BauBase;
    internal DateTime BauEm;

    public WebView2? View
    {
        get => _view;
        internal set => Set(ref _view, value);
    }

    public CoreWebView2? Core { get; internal set; }

    /// <summary>Iniciando: fica numa faixa mínima na tela para depois virar "hidden" de verdade.</summary>
    public bool IsBooting
    {
        get => _booting;
        internal set { if (Set(ref _booting, value)) OnPropertyChanged(nameof(IsShown)); }
    }

    /// <summary>A aba escolhida no painel (a que aparece quando o painel está visível).</summary>
    public bool IsSelected
    {
        get => _selected;
        internal set { if (Set(ref _selected, value)) OnPropertyChanged(nameof(IsShown)); }
    }

    internal bool PanelVisible
    {
        get => _panelVisible;
        set { if (Set(ref _panelVisible, value)) OnPropertyChanged(nameof(IsShown)); }
    }

    /// <summary>O controle aparece? Só a aba escolhida, com o painel aberto (ou durante a inicialização).</summary>
    public bool IsShown => _booting || (_selected && _panelVisible);

    public bool Muted
    {
        get => _muted;
        internal set => Set(ref _muted, value);
    }

    public string Status
    {
        get => _status;
        internal set => Set(ref _status, value);
    }

    private bool? _healthy;
    /// <summary>Resultado da última conferência (Twitch: logado e com chat). null = ainda não conferiu.</summary>
    public bool? Healthy
    {
        get => _healthy;
        internal set => Set(ref _healthy, value);
    }

    public uint MainFrameId { get; internal set; }

    /// <summary>iframes da live (usado só pelas verificações do autoteste).</summary>
    public List<CoreWebView2Frame> Frames { get; } = new();

    internal int Generation;
    internal string LastHealthLogged = "";
    internal DateTime? LastReloadUtc;
    internal string LastReloadText => LastReloadUtc is { } t ? $"{(DateTime.UtcNow - t).TotalMinutes:0} min atrás" : "nenhuma desde que abriu";
}

/// <summary>
/// Lives da Twitch desta conta. Cada live é um WebView2 no MESMO perfil da conta: o login da Twitch
/// é o da conta (o mesmo do "Vincular Twitch" do jogo), e outra conta nunca vê.
///
/// Desde o aviso 40 do jogo, Twitch e Kick dão bônus do mesmo jeito: o jogador junta os PONTOS DO CANAL
/// assistindo à live e troca por horas de +15% (XP, Capture Boost, Shiny Boost), que se somam mesmo em
/// canais diferentes. Os pontos só caem com o vídeo rodando na página real do canal, logado — por isso cada
/// live é essa página, aberta em segundo plano (escondida, como aba do Chrome), muda e em 160p, e cada live a
/// mais junta pontos em mais um canal ao mesmo tempo. O app lê o saldo de cada uma e pega o baú de bônus da
/// Twitch (o mesmo clique do jogador); o RESGATE fica com o jogador, porque gasta os pontos dele.
/// </summary>
public sealed partial class BrowserSession
{
    /// <summary>Limite de lives por conta (cada uma custa ~0,5 GB de RAM).</summary>
    public const int MaxLivesPerAccount = 10;

    public const string KickPrefix = "kick:";
    public static bool IsKickId(string? id) => id is not null && id.StartsWith(KickPrefix, StringComparison.Ordinal);

    /// <summary>Endereço da live de um canal. Substituível no autoteste (página local).</summary>
    public static Func<string, string> LiveUrlForChannel { get; set; } = c => IsKickId(c)
        ? $"https://kick.com/{c[KickPrefix.Length..]}"
        : $"https://www.twitch.tv/{c}";

    /// <summary>Host virtual (só existe dentro do app) da página do modo leve.</summary>
    public const string LightHost = "live.thoseidles.example";

    /// <summary>
    /// Página do modo leve: player e chat OFICIAIS da Twitch incorporados (o mesmo embed que outros
    /// sites usam), lado a lado. Fica numa pasta do app, servida pelo host virtual acima — o "parent"
    /// exigido pela Twitch é esse host.
    /// </summary>
    private const string LightPage = """
        <!doctype html>
        <html><head><meta charset="utf-8"><title>live</title>
        <style>
          html, body { margin: 0; height: 100%; background: #0e0e10; }
          body { display: flex; }
          #player { flex: 1; border: 0; min-width: 0; }
          #chat { width: 340px; border: 0; border-left: 1px solid #26262c; }
        </style></head>
        <body>
        <iframe id="player" allow="autoplay; fullscreen; encrypted-media"></iframe>
        <iframe id="chat"></iframe>
        <script>
          const q = new URLSearchParams(location.search);
          const ch = encodeURIComponent(q.get('c') || '');
          const parent = location.hostname;
          const muted = q.get('m') === '1';
          document.getElementById('player').src =
            `https://player.twitch.tv/?channel=${ch}&parent=${parent}&autoplay=true&muted=${muted}`;
          document.getElementById('chat').src =
            `https://www.twitch.tv/embed/${ch}/chat?parent=${parent}&darkpopout`;
        </script>
        </body></html>
        """;

    /// <summary>
    /// Sempre a página real do canal: o player incorporado do modo leve não ganha pontos do canal (regra da Twitch desde
    /// o aviso 40 do jogo), então ele ficou só para o autoteste ligar à mão.
    /// </summary>
    private string LiveAddress(string channel) => _settings.LiveLightMode && LightModeAllowed && LiveUrlForChannel(channel).StartsWith("https://www.twitch.tv/", StringComparison.Ordinal)
        ? $"https://{LightHost}/live.html?c={Uri.EscapeDataString(channel)}&m={(_settings.LiveMutedByDefault ? 1 : 0)}"
        : LiveUrlForChannel(channel);

    /// <summary>O modo leve só roda quando o autoteste pede (não rende pontos do canal).</summary>
    public static bool LightModeAllowed { get; set; }

    private static string EnsureLightPageFolder()
    {
        var folder = Path.Combine(AppPaths.Root, "live-host");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "live.html");
        if (!File.Exists(file) || File.ReadAllText(file) != LightPage) File.WriteAllText(file, LightPage);
        return folder;
    }

    /// <summary>Hosts onde o script de qualidade padrão pode rodar. O autoteste acrescenta 127.0.0.1.</summary>
    public static string[] LiveQualityHosts { get; set; } = { "twitch.tv", "kick.com" };

    private static readonly HashSet<string> ReservedKickPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "browse", "categories", "category", "following", "search", "dashboard", "settings", "auth", "login", "signup",
        "video", "videos", "clips", "clip", "terms-of-service", "privacy-policy", "community-guidelines", "dmca-policy",
        "about", "careers", "brand", "help", "faq", "contact", "subscriptions", "messages", "notifications", "wallet",
        "kick-originals", "stream", "streams", "popout", "embed", "api", "oauth", "creator-dashboard", "verify",
    };

    [GeneratedRegex("^[A-Za-z0-9_-]{2,30}$")]
    private static partial Regex KickSlugPattern();

    /// <summary>Um item válido da lista de lives: canal da Twitch ou "kick:canal".</summary>
    public static bool IsValidLiveId(string? id) =>
        id is not null && (IsKickId(id) ? KickSlugPattern().IsMatch(id[KickPrefix.Length..]) : TwitchLoginPattern().IsMatch(id));

    /// <summary>"https://kick.com/canal" → "kick:canal". Ignora páginas que não são de canal.</summary>
    public static bool TryParseKickChannel(string? url, out string id)
    {
        id = "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return false;
        if (u.Host.ToLowerInvariant() is not ("kick.com" or "www.kick.com")) return false;
        var parts = u.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 1 || ReservedKickPaths.Contains(parts[0]) || !KickSlugPattern().IsMatch(parts[0])) return false;
        id = KickPrefix + parts[0].ToLowerInvariant();
        return true;
    }

    /// <summary>Link de live de qualquer plataforma (Twitch ou Kick) → identificador da lista.</summary>
    public static bool TryParseLiveLink(string? url, out string id) =>
        TryParseTwitchChannel(url, out id) || TryParseKickChannel(url, out id);

    private static readonly HashSet<string> ReservedTwitchPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "directory", "videos", "settings", "login", "signup", "p", "downloads", "jobs", "popout", "subscriptions",
        "inventory", "wallet", "search", "turbo", "prime", "moderator", "friends", "messages", "drops", "store",
        "broadcast", "dashboard", "following", "privacy", "legal", "security", "embed", "team", "u", "user",
    };

    [GeneratedRegex("^[A-Za-z0-9_]{2,25}$")]
    private static partial Regex TwitchLoginPattern();

    public static bool IsValidTwitchLogin(string? s) => s is not null && TwitchLoginPattern().IsMatch(s);

    private LiveTab? _selectedLive;
    private double _liveZoom = 1.0;

    /// <summary>As lives abertas nesta conta, na ordem em que foram abertas.</summary>
    public ObservableCollection<LiveTab> Lives { get; } = new();

    /// <summary>A live mostrada quando o painel está visível.</summary>
    public LiveTab? SelectedLive
    {
        get => _selectedLive;
        private set
        {
            if (_selectedLive == value) return;
            if (_selectedLive is not null) _selectedLive.IsSelected = false;
            _selectedLive = value;
            if (value is not null) value.IsSelected = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LiveChannel));
            OnPropertyChanged(nameof(LiveMuted));
            ApplyLiveMemoryTargets();
        }
    }

    public bool IsLiveOpen => Lives.Count > 0;
    public int LiveCount => Lives.Count;

    /// <summary>Canais guardados desta conta (reabrem com ela).</summary>
    public IReadOnlyList<string> SavedLiveChannels => Account.LiveChannels;

    // Atalhos para a live escolhida (usados pela barra do painel e pelo autoteste).
    public CoreWebView2? LiveCore => SelectedLive?.Core;
    public WebView2? LiveView => SelectedLive?.View;
    public string? LiveChannel => SelectedLive?.Channel ?? Account.LiveChannels.FirstOrDefault();
    public bool LiveMuted => SelectedLive?.Muted ?? true;
    public List<CoreWebView2Frame> LiveFrames => SelectedLive?.Frames ?? new();

    /// <summary>Frames principais de todas as lives (o MemoryMonitor separa a memória delas).</summary>
    public IEnumerable<uint> LiveMainFrameIds => Lives.Select(l => l.MainFrameId).Where(id => id != 0);

    public LiveTab? FindLive(string channel) => Lives.FirstOrDefault(l => l.Channel == channel);

    /// <summary>
    /// O painel aparece na tela? Escondido, todas as lives continuam abertas e logadas — como abas do
    /// Chrome em segundo plano, que é o que o jogo exige.
    /// </summary>
    public bool IsLiveVisible => Account.LiveVisible;

    /// <summary>Alguma live ainda iniciando (o painel ocupa uma faixa mínima enquanto isso).</summary>
    public bool IsLiveBooting => Lives.Any(l => l.IsBooting);

    /// <summary>Mostra/esconde o painel sem fechar nenhuma live.</summary>
    public void SetLiveVisible(bool visible)
    {
        if (Account.LiveVisible == visible) return;
        Account.LiveVisible = visible;
        foreach (var l in Lives) l.PanelVisible = visible;
        OnPropertyChanged(nameof(IsLiveVisible));
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        ApplyLiveMemoryTargets();
        LoggingService.Log.Info($"[conta{Slot}] Painel de lives {(visible ? "visível" : "escondido (lives em segundo plano)")}.");
    }

    public void SelectLive(LiveTab tab)
    {
        if (Lives.Contains(tab)) SelectedLive = tab;
    }

    /// <summary>Escondidas: meta de memória baixa. Só a live mostrada na tela fica normal.</summary>
    private void ApplyLiveMemoryTargets()
    {
        foreach (var l in Lives)
        {
            if (l.Core is null) continue;
            try
            {
                var shown = Account.LiveVisible && l == SelectedLive;
                l.Core.MemoryUsageTargetLevel = !shown && _settings.LiveHiddenLowMemory
                    ? CoreWebView2MemoryUsageTargetLevel.Low
                    : CoreWebView2MemoryUsageTargetLevel.Normal;
            }
            catch { }
        }
    }

    /// <summary>"https://www.twitch.tv/canal" → "canal". Ignora páginas que não são de canal.</summary>
    public static bool TryParseTwitchChannel(string? url, out string channel)
    {
        channel = "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return false;
        var host = u.Host.ToLowerInvariant();
        if (host is not ("twitch.tv" or "www.twitch.tv" or "m.twitch.tv")) return false;
        var parts = u.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 1 || ReservedTwitchPaths.Contains(parts[0]) || !TwitchLoginPattern().IsMatch(parts[0])) return false;
        channel = parts[0].ToLowerInvariant();
        return true;
    }

    /// <summary>
    /// Abre mais uma live nesta conta (se o canal já estiver aberto, só a seleciona). A conta precisa
    /// estar aberta. As lives se somam: o bônus do jogo cresce com cada live oficial aberta.
    /// </summary>
    public async Task OpenLiveAsync(string channel)
    {
        if ((_core is null && _eco is null) || !IsValidLiveId(channel)) return; // conta aberta (página ou modo econômico)
        channel = channel.ToLowerInvariant();

        if (FindLive(channel) is { } existing)
        {
            SelectedLive = existing;
            return;
        }
        if (Lives.Count >= MaxLivesPerAccount)
        {
            LoggingService.Log.Warn($"[conta{Slot}] Limite de {MaxLivesPerAccount} lives por conta; {channel} não foi aberta.");
            LiveLimitReached?.Invoke(this, channel);
            return;
        }

        if (!Account.LiveChannels.Contains(channel))
        {
            Account.LiveChannels.Add(channel);
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        var tab = new LiveTab(channel) { PanelVisible = Account.LiveVisible, Status = $"Abrindo {channel}…" };
        tab.Meta = BonusMeta.Achar(Account.LiveMetas.GetValueOrDefault(channel))?.Chave;
        if (Account.LiveRecompensas.TryGetValue(channel, out var rec)) tab.Recompensas = rec;
        var gen = ++tab.Generation;
        var wv = new WebView2
        {
            DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 14, 14, 16),
            ZoomFactor = _liveZoom,
        };
        // Nasce visível numa faixa mínima e é recolhida logo depois de iniciar: assim a página fica
        // "hidden" de verdade (o controle WPF só avisa o navegador quando a visibilidade MUDA).
        tab.IsBooting = true;
        tab.View = wv;
        Lives.Add(tab);
        OnLivesChanged();
        SelectedLive = tab;

        try
        {
            var env = await _profiles.GetEnvironmentAsync();
            if (gen != tab.Generation) return;
            // Mesmo perfil da conta: mesmos cookies da Twitch.
            await wv.EnsureCoreWebView2Async(env, _profiles.CreateControllerOptions(env, Slot));
            if (gen != tab.Generation) return;
            // Continua visível (na faixa mínima) até o vídeo começar: ver AquecerAsync.

            var core = wv.CoreWebView2;
            tab.Core = core;
            var s = core.Settings;
            s.AreDevToolsEnabled = _settings.DeveloperMode;
            s.IsStatusBarEnabled = false;
            s.AreHostObjectsAllowed = false;
            s.IsWebMessageEnabled = false;
            s.IsSwipeNavigationEnabled = false;

            core.IsMuted = _settings.LiveMutedByDefault;
            tab.Muted = core.IsMuted;
            if (_settings.LiveLowestQuality)
                await core.AddScriptToExecuteOnDocumentCreatedAsync(LowestQualityScript());
            // A live escondida precisa TOCAR: a Twitch e a Kick só dão pontos com o vídeo rodando, e o player não começa
            // numa página "hidden". A página passa a se ver como visível e o vídeo (mudo) é retomado se parar.
            await core.AddScriptToExecuteOnDocumentCreatedAsync(SempreVisivelScript);
            if (_settings.LiveLightMode)
                core.SetVirtualHostNameToFolderMapping(LightHost, EnsureLightPageFolder(), CoreWebView2HostResourceAccessKind.DenyCors);

            // Os handlers capturam a aba; somem junto com o controller quando a live é fechada.
            core.NavigationStarting += OnLiveNavigationStarting;
            core.NewWindowRequested += OnLiveNewWindowRequested;
            core.ContentLoading += (_, _) => { try { tab.MainFrameId = core.FrameId; } catch { } };
            core.NavigationCompleted += (_, e) => tab.Status = e.IsSuccess || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled
                ? "" : $"não carregou ({e.WebErrorStatus})";
            core.ProcessFailed += (_, e) => OnLiveProcessFailed(tab, e);
            core.PermissionRequested += OnPermissionRequested;
            core.DownloadStarting += OnDownloadStarting;
            core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
            core.FrameCreated += (_, e) =>
            {
                var frame = e.Frame;
                tab.Frames.Add(frame);
                frame.Destroyed += (_, _) => tab.Frames.Remove(frame);
            };

            ApplyLiveZoom();
            ApplyLiveMemoryTargets();
            LoggingService.Log.Info($"[conta{Slot}] Live aberta: {channel} ({Lives.Count} na conta; mudo={core.IsMuted}, {(Account.LiveVisible ? "painel visível" : "em segundo plano")}).");
            core.Navigate(LiveAddress(channel));
            _ = AquecerAsync(tab, gen);
            EnsureLiveHealthTimer();
            _ = CheckLivesSoonAsync();
        }
        catch (Exception ex) when (gen == tab.Generation)
        {
            LoggingService.Log.Error($"[conta{Slot}] Falha ao abrir a live {channel}", ex);
            tab.Status = $"falha ao abrir: {ex.Message}";
            DisposeTab(tab);
        }
        catch (Exception ex)
        {
            LoggingService.Log.Info($"[conta{Slot}] Abertura da live {channel} descartada ({ex.GetType().Name}).");
        }
    }

    /// <summary>Reabre todas as lives guardadas desta conta.</summary>
    public async Task OpenSavedLivesAsync()
    {
        foreach (var ch in Account.LiveChannels.ToList()) await OpenLiveAsync(ch);
    }

    /// <summary>Fecha uma live. <paramref name="forget"/> = tirar o canal da lista (não reabre com a conta).</summary>
    public void CloseLive(LiveTab tab, bool forget = true)
    {
        DisposeTab(tab);
        if (forget && Account.LiveChannels.Remove(tab.Channel)) SettingsChanged?.Invoke(this, EventArgs.Empty);
        LoggingService.Log.Info($"[conta{Slot}] Live {tab.Channel} fechada{(forget ? "" : " (será reaberta com a conta)")}.");
    }

    /// <summary>Fecha todas as lives. <paramref name="forget"/> = esquecer também os canais guardados.</summary>
    public void CloseLive(bool forget = true)
    {
        foreach (var tab in Lives.ToList()) DisposeTab(tab);
        if (forget && Account.LiveChannels.Count > 0)
        {
            Account.LiveChannels.Clear();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetLiveMuted(bool muted)
    {
        if (SelectedLive is not { Core: { } core } tab) return;
        core.IsMuted = muted;
        tab.Muted = muted;
        OnPropertyChanged(nameof(LiveMuted));
    }

    /// <summary>Zoom das lives para caber no painel mantendo o layout desktop (vídeo + chat ao lado).</summary>
    public void SetLiveZoom(double zoom)
    {
        _liveZoom = Math.Clamp(zoom, 0.25, 1.0);
        ApplyLiveZoom();
    }

    private void ApplyLiveZoom()
    {
        foreach (var l in Lives)
        {
            if (l.View is not { } v) continue;
            try { if (Math.Abs(v.ZoomFactor - _liveZoom) > 0.001) v.ZoomFactor = _liveZoom; }
            catch { }
        }
    }

    /// <summary>
    /// Recarrega as lives desta conta, uma de cada vez (intervalo entre elas), para soltar a memória
    /// que o chat acumula. Não mexe na visibilidade nem no jogo. Retorna quantas recarregou.
    /// </summary>
    public async Task<int> ReloadLivesAsync(TimeSpan gap)
    {
        var count = 0;
        foreach (var tab in Lives.ToList())
        {
            if (tab.Core is not { } core || !Lives.Contains(tab)) continue;
            try
            {
                tab.IsBooting = true;
                OnPropertyChanged(nameof(IsLiveBooting));
                core.Reload();
                _ = AquecerAsync(tab, tab.Generation);
                tab.LastReloadUtc = DateTime.UtcNow;
                count++;
                LoggingService.Log.Info($"[conta{Slot}] Live {tab.Channel} recarregada para liberar memória.");
            }
            catch (Exception ex)
            {
                LoggingService.Log.Warn($"[conta{Slot}] Recarga da live {tab.Channel}: {ex.Message}");
            }
            if (gap > TimeSpan.Zero) await Task.Delay(gap);
        }
        return count;
    }

    /// <summary>A conta tentou abrir mais lives que o limite.</summary>
    public event EventHandler<string>? LiveLimitReached;

    // ------------------------------------------------------------------ conferência das lives da Twitch

    /// <summary>
    /// O bônus da Twitch só vale se o servidor achar o seu login NO CHAT da live. A cada 2 minutos o
    /// app olha cada live da Twitch: está logada (e com qual conta)? O chat carregou? O canal está no
    /// ar? O resultado vai para a bolinha da aba (verde/vermelha, com o motivo) e para o log quando muda.
    /// </summary>
    private const string TwitchHealthScript = """
        (() => {
          try {
            const h = location.hostname;
            if (!(h === 'twitch.tv' || h.endsWith('.twitch.tv'))) return JSON.stringify({ naoTwitch: true });
            const ck = (document.cookie.match(/(?:^|;\s*)login=([^;]+)/) || [])[1];
            let login = ck ? decodeURIComponent(ck) : null;
            if (!login) { try { login = JSON.parse(localStorage.getItem('twilight-user') || 'null')?.login || null; } catch {} }
            const chat = !!document.querySelector('[data-test-selector="chat-scrollable-area__message-container"], .chat-scrollable-area__message-container, [data-a-target="chat-scroller"]');
            // O botão "Entrar" só existe deslogado. Logado, o menu do topo mostra a FOTO de perfil (o menu
            // em si existe também para quem não entrou — é o de configurações).
            // No chat (embutido/popout) não há esse botão: deslogado, aparece um botão escrito "Entrar".
            const soChat = /\/(embed|popout)\/[^/]+\/chat/.test(location.pathname);
            const botaoEntrar = [...document.querySelectorAll('button')].some(b => /^(entrar|log in|iniciar sessão|sign in)$/i.test((b.innerText || '').trim()));
            const entrar = !!document.querySelector('[data-a-target="login-button"]') || (soChat && botaoEntrar);
            const foto = !!document.querySelector('[data-a-target="user-menu-toggle"] img');
            if (!entrar && foto && !login) login = '(sua conta)';
            // No chat embutido o cookie pode não ser legível (cookie de terceiros); sem "Entrar" e com o chat, está logado.
            if (soChat && !entrar && !login && chat) login = '(conta do chat)';
            const offline = !!document.querySelector('[data-a-target="player-overlay-offline"], .channel-status-info--offline');
            return JSON.stringify({ login, chat, entrar, offline });
          } catch (e) { return JSON.stringify({ erro: String(e) }); }
        })()
        """;

    private System.Windows.Threading.DispatcherTimer? _liveHealthTimer;

    private void EnsureLiveHealthTimer()
    {
        if (_liveHealthTimer is not null) return;
        // Login a cada 2 min; pontos e baú a cada 30 s (o saldo aparece no app quase em tempo real).
        var tick = 0;
        _liveHealthTimer = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(30),
            System.Windows.Threading.DispatcherPriority.Background, async (_, _) => { if (++tick % 4 == 0) await CheckLivesAsync(); else await LerPontosAsync(); },
            System.Windows.Threading.Dispatcher.CurrentDispatcher);
        _liveHealthTimer.Start();
    }

    /// <summary>Primeira conferência ~40 s depois de abrir (o tempo de a página e o chat carregarem).</summary>
    private async Task CheckLivesSoonAsync()
    {
        try { await Task.Delay(TimeSpan.FromSeconds(40)); await CheckLivesAsync(); } catch { }
    }

    /// <summary>Confere as lives da Twitch desta conta agora (também usada pelo autoteste).</summary>
    public async Task CheckLivesAsync()
    {
        foreach (var tab in Lives.ToList())
        {
            if (tab.IsKick || tab.Core is not { } core) continue;
            string? json;
            try { json = System.Text.Json.JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(TwitchHealthScript)); }
            catch { continue; }
            if (json is null) continue;
            // Modo leve: a página é do app; o login está no CHAT embutido (um quadro da Twitch dentro dela).
            if (json.Contains("\"naoTwitch\"", StringComparison.Ordinal))
            {
                json = null;
                foreach (var frame in tab.Frames.ToList())
                {
                    string? r;
                    try { r = System.Text.Json.JsonSerializer.Deserialize<string>(await frame.ExecuteScriptAsync(TwitchHealthScript)); }
                    catch { continue; }
                    // O quadro do chat é o que tem a área de mensagens; o do player não tem.
                    if (r is not null && !r.Contains("\"naoTwitch\"", StringComparison.Ordinal) && r.Contains("\"chat\":true", StringComparison.Ordinal)) { json = r; break; }
                }
                if (json is null) continue; // o chat embutido ainda não carregou
            }
            string? login = null; bool chat = false, entrar = false, offline = false;
            try
            {
                using var d = System.Text.Json.JsonDocument.Parse(json);
                var r = d.RootElement;
                if (r.TryGetProperty("login", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.String) login = l.GetString();
                chat = r.TryGetProperty("chat", out var c) && c.GetBoolean();
                entrar = r.TryGetProperty("entrar", out var en) && en.GetBoolean();
                offline = r.TryGetProperty("offline", out var o) && o.GetBoolean();
            }
            catch { continue; }

            var (ok, status) = login is null || entrar
                ? (false, "⚠ NÃO está logada na Twitch nesta conta — não ganha pontos do canal. Mostre a live (📺) e clique em Entrar.")
                : offline ? (true, $"logada como {login} · canal offline agora (só ganha pontos com a live no ar)")
                : (true, $"logada como {login} · juntando pontos do canal");
            if (tab.LastHealthLogged != status)
            {
                // Estava logada e perdeu o login: anota o que aconteceu logo antes (para achar a causa).
                if (tab.Healthy == true && (login is null || entrar))
                    LoggingService.Log.Warn($"[conta{Slot}] Live {tab.Channel}: a Twitch DESLOGOU (antes: {tab.LastHealthLogged}). Última recarga da aba: {tab.LastReloadText}.");
                LoggingService.Log.Info($"[conta{Slot}] Live {tab.Channel}: {status}");
            }
            tab.LastHealthLogged = status;
            tab.Status = status;
            tab.Healthy = ok;
        }
        await TrocarOfflineAsync();
        await LerPontosAsync();
    }

    /// <summary>
    /// Canal que saiu do ar (o jogo deixou de listá-lo nos oficiais ao vivo por 2 checagens seguidas) é fechado e
    /// trocado por outro oficial da mesma plataforma que esteja ao vivo e ainda não aberto. Sem substituto, fica como está.
    /// </summary>
    private async Task TrocarOfflineAsync()
    {
        foreach (var tab in Lives.ToList())
        {
            var plat = tab.IsKick ? "kick" : "twitch";
            if (!Game.CanaisOficiaisAoVivo.TryGetValue(plat, out var vivos) || vivos.Count == 0) { tab.OfflineSeguidas = 0; continue; }
            var nome = tab.IsKick ? tab.Channel[KickPrefix.Length..] : tab.Channel;
            if (vivos.Contains(nome)) { tab.OfflineSeguidas = 0; continue; }
            if (++tab.OfflineSeguidas < 2) continue;
            var novo = vivos.Select(v => tab.IsKick ? KickPrefix + v : v)
                .FirstOrDefault(id => IsValidLiveId(id) && FindLive(id) is null);
            if (novo is null) continue;
            LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName} saiu do ar; trocando por {novo}.");
            CloseLive(tab, forget: true);
            await OpenLiveAsync(novo);
        }
    }

    // ------------------------------------------------------------------ pontos do canal

    /// <summary>
    /// Lê o saldo de pontos do canal na página e, na Twitch, clica no baú de bônus quando ele aparece (o mesmo clique do
    /// jogador: +50 pontos a cada ~15 min). Kick: o saldo aparece no botão de pontos ao lado do chat.
    /// </summary>
    /// <summary>
    /// O navegador não carrega vídeo numa página que nunca apareceu na tela, e sem vídeo a Twitch não dá pontos. Por isso a
    /// live fica visível (na faixa mínima do painel) até o vídeo tocar alguns segundos, e só então vai para o segundo plano,
    /// onde continua tocando. Desiste em 90 s (canal offline, por exemplo) e esconde do mesmo jeito.
    /// </summary>
    private async Task AquecerAsync(LiveTab tab, int gen)
    {
        // Só a Twitch e a Kick têm o vídeo que rende pontos; outras páginas (o autoteste) vão direto para o segundo plano.
        var aquecer = Uri.TryCreate(LiveUrlForChannel(tab.Channel), UriKind.Absolute, out var u) &&
                      (u.Host.EndsWith("twitch.tv", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("kick.com", StringComparison.OrdinalIgnoreCase));
        const string tocando = "[...document.querySelectorAll('video')].some(v => !v.paused && v.currentTime > 3 && v.readyState >= 2)";
        var ok = false;
        for (var i = 0; aquecer && i < 30 && gen == tab.Generation; i++)
        {
            await Task.Delay(3000);
            if (tab.Core is not { } core) return;
            try { if (await core.ExecuteScriptAsync(tocando) == "true") { ok = true; break; } } catch { }
        }
        if (gen != tab.Generation) return;
        tab.IsBooting = false;
        OnPropertyChanged(nameof(IsLiveBooting));
        if (aquecer) LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: {(ok ? "vídeo tocando; indo para o segundo plano" : "o vídeo não começou em 90 s (canal offline?); escondida mesmo assim")}.");
    }

    internal const string SempreVisivelScript = """
        (() => {
          try {
            const h = location.hostname;
            if (!(h === 'twitch.tv' || h.endsWith('.twitch.tv') || h === 'kick.com' || h.endsWith('.kick.com'))) return;
            Object.defineProperty(Document.prototype, 'visibilityState', { get: () => 'visible', configurable: true });
            Object.defineProperty(Document.prototype, 'hidden', { get: () => false, configurable: true });
            Document.prototype.hasFocus = () => true;
            const bloquear = e => { e.stopImmediatePropagation(); };
            document.addEventListener('visibilitychange', bloquear, true);
            window.addEventListener('visibilitychange', bloquear, true);
            window.addEventListener('blur', bloquear, true);
            // Pausou (anúncio, "ainda está assistindo?", troca de aba): volta a tocar em até 3 s.
            const retomar = () => {
              for (const v of document.querySelectorAll('video')) {
                if (v.paused && !v.ended && v.readyState >= 1) v.play().catch(() => {});
              }
              // Botões que a Twitch põe por cima do player para continuar assistindo.
              for (const b of document.querySelectorAll('[data-a-target="player-overlay-mature-accept"], [data-a-target="content-classification-gate-overlay-start-watching-button"], [data-a-target="player-play-pause-button"][data-a-player-state="paused"]'))
                b.click();
            };
            document.addEventListener('pause', e => { if (e.target instanceof HTMLVideoElement) setTimeout(retomar, 500); }, true);
            setInterval(retomar, 3000);
          } catch {}
        })();
        """;

    internal const string PontosScript = """
        (() => {
          try {
            const num = t => { const m = String(t || '').replace(/\s/g, '').match(/^(\d[\d.,]*)(k|mil|mi|m)?$/i); if (!m) return null;
              let n = parseFloat(m[1].replace(/[.,](?=\d{3}\b)/g, '').replace(',', '.')); const suf = (m[2] || '').toLowerCase(); if (suf === 'k' || suf === 'mil') n *= 1e3; if (suf === 'm' || suf === 'mi') n *= 1e6; return Math.round(n); };
            const h = location.hostname;
            if (h === 'twitch.tv' || h.endsWith('.twitch.tv')) {
              let bau = false;
              const icone = document.querySelector('.claimable-bonus__icon');
              const botao = icone && icone.closest('button');
              if (botao) { botao.click(); bau = true; }
              // Deslogado a Twitch não dá pontos (e o que aparecer ali não é saldo seu).
              if (document.querySelector('[data-a-target="login-button"]')) return JSON.stringify({ pts: null, bau: false, deslogado: true });
              const el = document.querySelector('[data-test-selector="copo-balance-string"]');
              return JSON.stringify({ pts: el ? num(el.innerText) : null, bau });
            }
            if (h === 'kick.com' || h.endsWith('.kick.com')) {
              const cands = [...document.querySelectorAll('[data-testid*="point" i], [class*="channel-point" i], [class*="points" i], button[aria-label*="point" i], button[aria-label*="ponto" i]')];
              for (const c of cands) { const n = num((c.innerText || '').trim()); if (n !== null) return JSON.stringify({ pts: n, bau: false }); }
              return JSON.stringify({ pts: null, bau: false });
            }
            return JSON.stringify({ pts: null, bau: false });
          } catch (e) { return JSON.stringify({ erro: String(e) }); }
        })()
        """;

    private const string DiagnosticoPontosScript = """
        (() => {
          const out = [];
          for (const el of document.querySelectorAll('button, [aria-label], [data-testid], [class]')) {
            const t = ((el.getAttribute('aria-label') || '') + ' ' + (el.getAttribute('data-testid') || '') + ' ' + (typeof el.className === 'string' ? el.className : '')).toLowerCase();
            if (!/point|ponto|copo|bonus/.test(t)) continue;
            out.push((el.tagName + '|' + t.slice(0, 90) + '|' + (el.innerText || '').trim().slice(0, 30)).replace(/\s+/g, ' '));
            if (out.length >= 15) break;
          }
          return JSON.stringify({ url: location.href, logado: !document.querySelector('[data-a-target="login-button"]'), itens: out });
        })()
        """;

    /// <summary>
    /// Resgata o bônus da meta na página da live: abre a janela de pontos do canal, acha a recompensa pelo nome (XP, Capture
    /// ou Shiny, e a duração), clica e confirma. Anota no log cada resultado (e, se não achar, os botões que a página tem).
    /// </summary>
    private async Task ResgatarAsync(LiveTab tab, CoreWebView2 core, BonusMeta meta)
    {
        tab.Resgatando = true;
        try
        {
            LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: {tab.Pontos:N0} pontos, resgatando a meta {meta.Texto}.");
            await core.ExecuteScriptAsync(ResgatarScript(meta, tab.Pontos ?? 0));
            string? r = null;
            for (var i = 0; i < 10; i++)
            {
                await Task.Delay(1500);
                try { r = System.Text.Json.JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("JSON.stringify(window.__tiResgate||null)")); } catch { }
                if (r is not null && r != "null" && !r.Contains("\"st\":\"inicio\"") && !r.Contains("\"st\":\"andando\"")) break;
            }
            var ok = r?.Contains("\"st\":\"ok\"") == true;
            var preco = 0L;
            try { using var jd = System.Text.Json.JsonDocument.Parse(r ?? "{}"); if (jd.RootElement.TryGetProperty("preco", out var pv) && pv.TryGetInt64(out var pl)) preco = pl; } catch { }
            if (preco > 0) tab.CustoMeta = preco;
            var st = "";
            try { using var js = System.Text.Json.JsonDocument.Parse(r ?? "{}"); if (js.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && js.RootElement.TryGetProperty("st", out var sv)) st = sv.GetString() ?? ""; } catch { }
            var clicou = ok;
            string? detalhe = null;
            if (ok)
            {
                // Confere de verdade: os pontos do canal têm que cair.
                var antes = tab.Pontos ?? 0;
                long? depois = null;
                for (var i = 0; i < 8 && depois is null; i++)
                {
                    await Task.Delay(5000);
                    await LerPontosAsync();
                    if (tab.Pontos is { } p2 && p2 < antes) depois = p2;
                }
                ok = depois is not null;
                detalhe = ok ? $"{antes:N0} → {depois:N0} pontos" : null;
                LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: conferência do resgate — pontos {antes:N0} → {(depois ?? tab.Pontos):N0} ({(ok ? "confirmado" : "os pontos não caíram, NÃO resgatou")}).");
            }
            LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: resgate {(ok ? "FEITO" : "não feito")} — {r}");
            ResgateLog.Anotar(Slot, tab.DisplayName, tab.IsKick, meta.Texto.Split(" — ")[0], ok,
                ok ? $"Resgatado · {detalhe}" : clicou ? "Clicou, mas os pontos não caíram" : st switch
                {
                    "pontos-insuficientes" => $"Faltam pontos (custa {preco:N0}, tem {tab.Pontos:N0})",
                    "recompensa-nao-achada" => "Recompensa não achada no canal",
                    "sem-botao-de-pontos" => "Botão de pontos não achado",
                    "sem-botao-confirmar" => "Botão Resgatar não achado",
                    "" => "A página não respondeu",
                    _ => st,
                });
            if (st == "recompensa-nao-achada" && tab.Recompensas is { } atuais)
                GuardarRecompensas(tab, atuais.Where(k => k != meta.Chave).ToList());
            // Depois de um resgate, espera 5 min; se não deu, tenta de novo em 3 min.
            tab.ProximoResgate = DateTime.UtcNow + TimeSpan.FromMinutes(ok ? 5 : 3);
            if (ok) tab.Status = $"bônus resgatado: {meta.Texto}";
        }
        catch (Exception ex)
        {
            LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: resgate falhou ({ex.Message}).");
            ResgateLog.Anotar(Slot, tab.DisplayName, tab.IsKick, meta.Texto.Split(" — ")[0], false, $"Erro: {ex.Message}");
            tab.ProximoResgate = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        }
        finally { tab.Resgatando = false; }
    }

    private static string ResgatarScript(BonusMeta m, long pontos) => $$"""
        (async () => {
          const R = window.__tiResgate = { st: 'inicio' };
          const dorme = ms => new Promise(r => setTimeout(r, ms));
          const clicar = el => el.click();
          const txt = el => (el.textContent || '').replace(/\s+/g, ' ').trim();
          const palavra = new RegExp('{{m.Palavra}}', 'i'), horas = {{m.Horas}};
          // O botão que abre os pontos do canal na Kick (a Kick muda o layout: vários jeitos, do mais certo ao mais solto).
          const kickBotaoDePontos = () => {
            const valor = t => { const m = String(t || '').replace(/\s/g, '').match(/^(\d[\d.,]*)(k|mil|mi|m)?$/i); if (!m) return null;
              let n = parseFloat(m[1].replace(/[.,](?=\d{3}\b)/g, '').replace(',', '.')); const s = (m[2] || '').toLowerCase(); if (s === 'k' || s === 'mil') n *= 1e3; if (s === 'm' || s === 'mi') n *= 1e6; return Math.round(n); };
            const clicavel = el => el && (el.closest('button, [role="button"], a, [tabindex]') || el);
            const bs = [...document.querySelectorAll('button, [role="button"]')];
            const t = el => (el.innerText || el.textContent || '').replace(/\s+/g, ' ').trim();
            for (const c of document.querySelectorAll('[data-testid*="point" i], [class*="channel-point" i], [class*="points" i], button[aria-label*="point" i], button[aria-label*="ponto" i]')) {
              const n = valor(t(c)); if (n !== null && n > 0) return clicavel(c);
            }
            return bs.find(b => {{pontos}} > 0 && valor(t(b)) === {{pontos}} && t(b).length < 12)
              || bs.find(b => { const n = valor(t(b)); return n !== null && n > 0 && t(b).length < 12; })
              || bs.find(b => /pontos do canal|channel points|points/i.test((b.getAttribute('aria-label') || '') + ' ' + (b.getAttribute('title') || '')));
          };
          const casa = t => { if (!palavra.test(t) || !/15\s*%/.test(t)) return false; const h = t.match(/\((\d+)\s*h\)/i); return horas > 1 ? (h && +h[1] === horas) : !h; };
          try {
            R.st = 'andando';
            const ehTwitch = location.host.includes('twitch.tv');
            const botoes = () => [...document.querySelectorAll('button, [role="button"]')];
            const numero = t => (t || '').replace(/[^\d]/g, '');
            const abrir = ehTwitch
              ? document.querySelector('[data-test-selector="community-points-summary"] button') || document.querySelector('button[aria-label*="Pontos" i], button[aria-label*="Points" i]')
              // Kick: o botão do saldo de pontos — o MESMO elemento que a leitura do saldo usa (data-testid/class com
              // "point"), depois o texto só com número (com "1,2K"/"12K"), depois o aria-label. O de KICKs mostra 0.
              : kickBotaoDePontos();
            R.abriu = abrir ? txt(abrir).slice(0, 20) : null;
            if (!abrir) {
              R.st = 'sem-botao-de-pontos';
              // Para ajustar o seletor se a Kick mudar de novo: os botões curtos e o que tem "point" na página.
              R.vistos = [...document.querySelectorAll('button, [role="button"], [data-testid*="point" i], [class*="point" i]')]
                .map(el => (el.tagName + '|' + (el.getAttribute('data-testid') || '') + '|' + (el.getAttribute('aria-label') || '') + '|' + txt(el).slice(0, 20)).replace(/\s+/g, ' '))
                .filter(x => x.length < 120).slice(0, 25);
              return;
            }
            clicar(abrir);
            await dorme(ehTwitch ? 2500 : 4000);
            // O nome da recompensa pode estar fora do botão (no cartão em volta) ou só no aria-label/title.
            const rotulo = el => [txt(el), el.getAttribute && el.getAttribute('aria-label'), el.getAttribute && el.getAttribute('title')].filter(Boolean).join(' ');
            const casaSolto = t => { if (!palavra.test(t)) return false; const h = t.match(/\((\d+)\s*h\)|(\d+)\s*h(ora)?s?/i); const n = h ? +(h[1] || h[2]) : 1; return n === horas; };
            const clicavel = el => {
              for (let e = el, i = 0; e && i < 6; e = e.parentElement, i++) {
                if (e.matches && e.matches('button, [role="button"], a')) return e;
                const bs = e.querySelectorAll ? e.querySelectorAll('button, [role="button"]') : [];
                if (bs.length === 1) return bs[0];
                if (bs.length > 1) break;
              }
              // Sem botão (cartões em div, como na Kick): o maior pedaço da página que só tem esta recompensa.
              let card = el;
              while (card.parentElement && txt(card.parentElement).length <= Math.max(txt(card).length * 1.6, txt(card).length + 12)) card = card.parentElement;
              return card.querySelector('[class*="cursor-pointer"], [tabindex]') || card;
            };
            let alvo = null;
            // Mensagem do chat ("Fulano resgatou Bônus +15% XP…") não é a recompensa: nem ela nem nada dentro dela.
            const JANELA = '[role="dialog"], [role="alertdialog"], [data-state="open"], [aria-modal="true"], .reward-center__content, [class*="modal" i], [class*="popover" i]';
            const doChat = el => { for (let e = el, i = 0; e && i < 5; e = e.parentElement, i++) { const t = txt(e); if (t.length > 200 || (i > 0 && e.matches && e.matches(JANELA))) break; if (/resgatou|redeemed|resgatad/i.test(t)) return true; } return false; };
            // Primeiro dentro da janela de pontos que abriu (lá o cartão é um botão "200Bônus +15% XP PokeIdle").
            const abertas = () => [...document.querySelectorAll(JANELA)]
              .filter(el => el.offsetParent !== null || el.getClientRects().length);
            const ehNome = el => { const t = el.tagName === 'IMG' ? (el.alt || '') : rotulo(el); return t.length > 0 && t.length < 120 && (casa(t) || (/15\s*%/.test(t) && casaSolto(t))) && !doChat(el); };
            const porTamanho = (a, b) => rotulo(a).length - rotulo(b).length;
            const naJanelaDePontos = abertas().flatMap(j => [...j.querySelectorAll('button, [role="button"]')]).filter(ehNome).sort(porTamanho);
            if (naJanelaDePontos.length) { alvo = naJanelaDePontos[0]; R.recompensa = rotulo(alvo); R.onde = 'janela'; }
            const nomes = alvo ? [] : [...document.querySelectorAll('button, [role="button"], p, span, div, h3, h4, img')].filter(ehNome).sort(porTamanho);
            for (const el of nomes) { const c = clicavel(el); if (c && !doChat(c)) { alvo = c; R.recompensa = rotulo(el); break; } }
            // Twitch: sem nome legível, o botão com o preço exato (se só um tem esse preço).
            if (!alvo && ehTwitch) {
              const preco = botoes().filter(b => numero(txt(b)) === '{{m.CustoTwitch}}' && txt(b).length < 10 && !doChat(b));
              if (preco.length === 1) { alvo = preco[0]; R.recompensa = 'pelo preço {{m.CustoTwitch}}'; }
            }
            // Preço da recompensa (no cartão dela): sem pontos suficientes não clica.
            if (alvo) {
              const semNumeros = t => t.replace(/\+?\s*\d+\s*%/g, ' ').replace(/\(\s*\d+\s*h\s*\)/gi, ' ');
              let card = alvo;
              // Sobe só enquanto o pai tem um botão só (o cartão desta recompensa), até achar o preço.
              for (let i = 0; i < 4 && !/\d/.test(semNumeros(txt(card))) && card.parentElement; i++) {
                const pai = card.parentElement;
                if (pai.querySelectorAll('button, [role="button"]').length > 1 || txt(pai).length > 120) break;
                card = pai;
              }
              R.cartao = txt(card).slice(0, 80);
              const limpo = semNumeros(txt(card));
              const mp = limpo.match(/\d[\d.,]*/);
              if (mp) R.preco = +mp[0].replace(/[.,]/g, '');
              if (R.preco > 0 && {{pontos}} > 0 && R.preco > {{pontos}}) {
                R.st = 'pontos-insuficientes';
                document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
                return;
              }
            }
            const cands = alvo ? [alvo] : [];
            if (!cands.length) {
              R.st = 'recompensa-nao-achada';
              R.vistos = [...document.querySelectorAll('button, [role="button"]')].map(rotulo).filter(t => t && t.length < 90).slice(-40);
              R.textos = [...document.querySelectorAll('p, span, h2, h3')].map(txt).filter(t => /b[oô]nus|pontos do canal|xp/i.test(t) && t.length < 80).slice(0, 20);
              document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
              return;
            }
            cands[0].click();
            await dorme(2000);
            // O botão de confirmar: dentro da janela da recompensa que abriu (diálogo/popover), não um "Confirmar" qualquer
            // da página. Twitch: o botão do custo (RequiredPointsButton, ou o que tem o preço / "Resgatar"); Kick: "Resgatar".
            const janelas = [...document.querySelectorAll('[role="dialog"], [role="alertdialog"], [data-state="open"], [aria-modal="true"], .reward-center__content, [class*="modal" i], [class*="popover" i]')]
              .filter(el => el.offsetParent !== null || el.getClientRects().length);
            const naJanela = janelas.length ? janelas.flatMap(j => [...j.querySelectorAll('button, [role="button"]')]) : [];
            const todosBotoes = [...document.querySelectorAll('button, [role="button"]')];
            const rotuloB = b => rotulo(b).replace(/\s+/g, ' ').trim();
            const ehConfirmar = b => b.getAttribute('data-test-selector') === 'RequiredPointsButton'
              || /(^|\s)(resgatar|redeem|confirmar|confirm|trocar|claim)(\s|$)/i.test(rotuloB(b));
            const precoAlvo = R.preco > 0 ? String(R.preco) : (ehTwitch ? '{{m.CustoTwitch}}' : '');
            const ehPreco = b => precoAlvo && numero(txt(b)) === precoAlvo && txt(b).length < 14 && b !== cands[0];
            const conf = [...naJanela].reverse().find(ehConfirmar) || [...naJanela].reverse().find(ehPreco)
              || [...todosBotoes].reverse().find(b => b.getAttribute('data-test-selector') === 'RequiredPointsButton')
              || [...todosBotoes].reverse().find(b => /^(resgatar|redeem)/i.test(txt(b)));
            if (!conf) {
              R.st = 'sem-botao-confirmar';
              R.janelas = janelas.length;
              R.vistos = (naJanela.length ? naJanela : todosBotoes).map(b => rotuloB(b) + (b.getAttribute('data-test-selector') ? ' [' + b.getAttribute('data-test-selector') + ']' : '')).filter(t => t && t.length < 90).slice(-30);
              document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
              return;
            }
            R.confirmou = rotuloB(conf).slice(0, 60) + (conf.getAttribute('data-test-selector') ? ' [' + conf.getAttribute('data-test-selector') + ']' : '');
            if (conf.disabled || conf.getAttribute('aria-disabled') === 'true') { R.st = 'pontos-insuficientes'; document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); return; }
            conf.click();
            await dorme(2500);
            // O que a página mostra depois (mensagem de sucesso/erro), para o log.
            R.depois = [...document.querySelectorAll('[role="dialog"] *, [role="alert"], [role="status"], [class*="toast" i]')].map(txt).filter(t => t && t.length < 100 && /resgat|redeem|sucesso|success|erro|error|pontos|points|limite|cooldown|aguarde/i.test(t)).slice(0, 6);
            R.st = 'ok';
            document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
          } catch (e) { R.st = 'erro'; R.msg = String(e); }
        })();
        """;

    /// <summary>Abre a janela de pontos do canal, anota quais bônus do PokeIdle (XP, Capture, Shiny e as durações) ele tem e fecha.</summary>
    private const string RecompensasScript = """
        (async () => {
          const R = window.__tiRec = { st: 'andando' };
          const dorme = ms => new Promise(r => setTimeout(r, ms));
          const txt = el => (el.textContent || '').replace(/\s+/g, ' ').trim();
          const rotulo = el => [txt(el), el.getAttribute && el.getAttribute('aria-label'), el.getAttribute && el.getAttribute('title'), el.tagName === 'IMG' ? el.alt : ''].filter(Boolean).join(' ');
          const esc = () => document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
          // O botão que abre os pontos do canal na Kick (a Kick muda o layout: vários jeitos, do mais certo ao mais solto).
          const kickBotaoDePontos = () => {
            const valor = t => { const m = String(t || '').replace(/\s/g, '').match(/^(\d[\d.,]*)(k|mil|mi|m)?$/i); if (!m) return null;
              let n = parseFloat(m[1].replace(/[.,](?=\d{3}\b)/g, '').replace(',', '.')); const s = (m[2] || '').toLowerCase(); if (s === 'k' || s === 'mil') n *= 1e3; if (s === 'm' || s === 'mi') n *= 1e6; return Math.round(n); };
            const clicavel = el => el && (el.closest('button, [role="button"], a, [tabindex]') || el);
            const bs = [...document.querySelectorAll('button, [role="button"]')];
            const t = el => (el.innerText || el.textContent || '').replace(/\s+/g, ' ').trim();
            for (const c of document.querySelectorAll('[data-testid*="point" i], [class*="channel-point" i], [class*="points" i], button[aria-label*="point" i], button[aria-label*="ponto" i]')) {
              const n = valor(t(c)); if (n !== null && n > 0) return clicavel(c);
            }
            return bs.find(b => false)
              || bs.find(b => { const n = valor(t(b)); return n !== null && n > 0 && t(b).length < 12; })
              || bs.find(b => /pontos do canal|channel points|points/i.test((b.getAttribute('aria-label') || '') + ' ' + (b.getAttribute('title') || '')));
          };
          try {
            const ehTwitch = location.host.includes('twitch.tv');
            const botoes = () => [...document.querySelectorAll('button, [role="button"]')];
            const numero = t => (t || '').replace(/[^\d]/g, '');
            const abrir = ehTwitch
              ? document.querySelector('[data-test-selector="community-points-summary"] button') || document.querySelector('button[aria-label*="Pontos" i], button[aria-label*="Points" i]')
              : kickBotaoDePontos();
            if (!abrir) { R.st = 'sem-botao-de-pontos'; return; }
            abrir.click();
            await dorme(ehTwitch ? 2500 : 4000);
            const achadas = new Set();
            for (const el of document.querySelectorAll('button, [role="button"], p, span, div, h3, h4, img')) {
              const t = rotulo(el);
              if (!t || t.length > 120 || !/15\s*%/.test(t)) continue;
              const p = /\bxp\b/i.test(t) ? 'xp' : /captur/i.test(t) ? 'cap' : /shiny/i.test(t) ? 'shi' : null;
              if (!p) continue;
              const h = t.match(/\((\d+)\s*h\)|(\d+)\s*h(ora)?s?/i);
              const n = h ? +(h[1] || h[2]) : 1;
              if ([1, 3, 5, 10].includes(n)) achadas.add(p + n);
            }
            R.chaves = [...achadas];
            R.st = 'ok';
            esc();
          } catch (e) { R.st = 'erro'; R.msg = String(e); }
        })();
        """;

    private async Task LerRecompensasAsync(LiveTab tab, CoreWebView2 core)
    {
        tab.LendoRecompensas = true;
        try
        {
            await core.ExecuteScriptAsync(RecompensasScript);
            string? r = null;
            for (var i = 0; i < 8; i++)
            {
                await Task.Delay(1500);
                try { r = System.Text.Json.JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("JSON.stringify(window.__tiRec||null)")); } catch { }
                if (r is not null && r != "null" && !r.Contains("\"st\":\"andando\"")) break;
            }
            using var d = System.Text.Json.JsonDocument.Parse(r ?? "{}");
            if (d.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object || !d.RootElement.TryGetProperty("chaves", out var ch) || ch.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                tab.RecompensasLidasEm = DateTime.UtcNow - TimeSpan.FromHours(5.75); // tenta de novo em ~15 min
                LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: não deu para ler as recompensas ({r}).");
                return;
            }
            var chaves = BonusMeta.Todos.Select(b => b.Chave).Where(k => ch.EnumerateArray().Any(x => x.GetString() == k)).ToList();
            tab.RecompensasLidasEm = DateTime.UtcNow;
            GuardarRecompensas(tab, chaves);
            LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: recompensas do PokeIdle no canal: {(chaves.Count == 0 ? "nenhuma" : string.Join(", ", chaves.Select(k => BonusMeta.Achar(k)!.Curto)))}.");
        }
        catch (Exception ex) { LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: leitura das recompensas falhou ({ex.Message})."); }
        finally { tab.LendoRecompensas = false; }
    }

    /// <summary>Guarda a lista do canal; se a meta escolhida não existe nele, a meta é tirada.</summary>
    private void GuardarRecompensas(LiveTab tab, List<string> chaves)
    {
        tab.Recompensas = chaves;
        Account.LiveRecompensas[tab.Channel] = chaves;
        if (tab.Meta is { } m && !chaves.Contains(m))
        {
            LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: o canal não tem {BonusMeta.Achar(m)?.Curto}; meta retirada.");
            SetLiveMeta(tab, null);
        }
        else SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Define a meta de uma live (null = sem meta) e guarda nas configurações da conta.</summary>
    public void SetLiveMeta(LiveTab tab, string? chave)
    {
        tab.Meta = BonusMeta.Achar(chave)?.Chave;
        tab.CustoMeta = 0;
        tab.ProximoResgate = default;
        if (tab.Meta is null) Account.LiveMetas.Remove(tab.Channel); else Account.LiveMetas[tab.Channel] = tab.Meta;
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: meta {(BonusMeta.Achar(tab.Meta)?.Texto ?? "nenhuma")}.");
    }

    private async Task LerPontosAsync()
    {
        foreach (var tab in Lives.ToList())
        {
            if (tab.Core is not { } core) continue;
            // Página de erro (internet caiu): volta para a live, no máximo a cada 2 min.
            if (core.Source?.StartsWith("chrome-error:", StringComparison.OrdinalIgnoreCase) == true)
            {
                if (DateTime.UtcNow - tab.ErroDeRedeEm > TimeSpan.FromMinutes(2))
                {
                    tab.ErroDeRedeEm = DateTime.UtcNow;
                    LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: página de erro (sem internet?); abrindo a live de novo.");
                    try { core.Navigate(LiveUrlForChannel(tab.Channel)); } catch { }
                }
                continue;
            }
            string? json;
            try { json = System.Text.Json.JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(PontosScript)); }
            catch { continue; }
            if (json is null) continue;
            try
            {
                using var d = System.Text.Json.JsonDocument.Parse(json);
                var r = d.RootElement;
                var antes = tab.PodeResgatar;
                var lido = r.TryGetProperty("pts", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number ? p.GetInt64() : (long?)null;
                if (lido is { } v0 && tab.BauBase is { } baseBau)
                {
                    // A página ainda não mostra os +50 do baú: soma até ela alcançar (ou até 6 min, quando já recarregou).
                    if (v0 >= baseBau + 50 || DateTime.UtcNow - tab.BauEm > TimeSpan.FromMinutes(6)) tab.BauBase = null;
                    else lido = v0 + 50;
                }
                if (lido is { } v)
                {
                    if (tab.Pontos != v) LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: {v:N0} pontos do canal.");
                    tab.Pontos = v;
                }
                else if (r.TryGetProperty("deslogado", out var dz) && dz.ValueKind == System.Text.Json.JsonValueKind.True) tab.Pontos = null;
                else if (!tab.DiagnosticoPontos)
                {
                    // Não achou o saldo: anota uma vez o que a página tem com "point"/"ponto" (para ajustar o seletor).
                    tab.DiagnosticoPontos = true;
                    try
                    {
                        var diag = System.Text.Json.JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(DiagnosticoPontosScript));
                        LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: saldo de pontos não encontrado. Página: {diag}");
                    }
                    catch { }
                }
                if (r.TryGetProperty("bau", out var b) && b.ValueKind == System.Text.Json.JsonValueKind.True)
                {
                    tab.Baus++;
                    ResgateLog.Anotar(Slot, tab.DisplayName, tab.IsKick, "🎁 Baú de bônus (+50)", true, $"Baú coletado · {tab.Baus} nesta live");
                    // Saldo de antes do clique (o lido agora já pode estar com o +50 somado de um baú anterior).
                    tab.BauBase = r.TryGetProperty("pts", out var p0) && p0.ValueKind == System.Text.Json.JsonValueKind.Number ? p0.GetInt64() : tab.Pontos;
                    tab.BauEm = DateTime.UtcNow;
                    if (tab.BauBase is { } b0) { tab.Pontos = b0 + 50; LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: {tab.Pontos:N0} pontos do canal (com o baú)."); }
                    LoggingService.Log.Info($"[conta{Slot}] Live {tab.Channel}: baú de bônus pego ({tab.Baus} desde que abriu).");
                }
                // Lê as recompensas do canal (ao abrir e a cada 6 h), para a página Canais e metas mostrar só as que existem.
                if (tab.Pontos is not null && !tab.Resgatando && !tab.LendoRecompensas && DateTime.UtcNow - tab.RecompensasLidasEm > TimeSpan.FromHours(6))
                    _ = LerRecompensasAsync(tab, core);
                else if (BonusMeta.Achar(tab.Meta) is { } meta && !tab.Resgatando && !tab.LendoRecompensas && DateTime.UtcNow >= tab.ProximoResgate
                    && tab.Pontos is { } saldo && saldo >= (tab.IsKick ? tab.CustoMeta : meta.CustoTwitch))
                    _ = ResgatarAsync(tab, core, meta);
                if (!antes && tab.PodeResgatar)
                    LoggingService.Log.Info($"[conta{Slot}] Live {tab.DisplayName}: {tab.Pontos:N0} pontos — já dá para resgatar +15% XP ({tab.CustoXp} por hora).");
            }
            catch { }
        }
    }

    /// <summary>
    /// Padrão de qualidade 160p, gravado UMA vez: se o jogador trocar no player, a escolha dele vale.
    /// Twitch: localStorage "video-quality". Kick: sessionStorage "stream_quality" (a altura, 160), que
    /// vale por aba — por isso é gravado no início de cada aba, a não ser que o jogador já tenha escolhido.
    /// </summary>
    private static string LowestQualityScript()
    {
        var hosts = string.Join(",", LiveQualityHosts.Select(h => $"'{h}'"));
        return $$"""
            (() => {
              try {
                const h = location.hostname;
                if (![{{hosts}}].some(x => h === x || h.endsWith('.' + x))) return;
                const kick = h === 'kick.com' || h.endsWith('.kick.com') || /^\/?kick:/.test(new URLSearchParams(location.search).get('c') || '');
                if (kick) {
                  if (!sessionStorage.getItem('stream_quality')) sessionStorage.setItem('stream_quality', '160');
                  return;
                }
                if (localStorage.getItem('__thoseidles_qualidade')) return;
                localStorage.setItem('video-quality', JSON.stringify({ default: '160p30' }));
                localStorage.setItem('__thoseidles_qualidade', '1');
              } catch {}
            })();
            """;
    }

    private void DisposeTab(LiveTab tab)
    {
        tab.Generation++;
        var core = tab.Core;
        tab.Core = null;
        if (core is not null)
        {
            try
            {
                core.NavigationStarting -= OnLiveNavigationStarting;
                core.NewWindowRequested -= OnLiveNewWindowRequested;
                core.PermissionRequested -= OnPermissionRequested;
                core.DownloadStarting -= OnDownloadStarting;
                core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
            }
            catch { }
        }
        tab.Frames.Clear();
        tab.MainFrameId = 0;
        tab.IsBooting = false;
        var wv = tab.View;
        var index = Lives.IndexOf(tab);
        Lives.Remove(tab); // sai da árvore visual antes de ser descartada
        tab.View = null;
        if (wv is not null)
        {
            try { wv.Dispose(); }
            catch (Exception ex) { LoggingService.Log.Warn($"[conta{Slot}] Dispose da live {tab.Channel}: {ex.Message}"); }
        }
        if (SelectedLive == tab)
            SelectedLive = Lives.Count == 0 ? null : Lives[Math.Clamp(index, 0, Lives.Count - 1)];
        OnLivesChanged();
    }

    private void OnLivesChanged()
    {
        OnPropertyChanged(nameof(IsLiveOpen));
        OnPropertyChanged(nameof(LiveCount));
        OnPropertyChanged(nameof(IsLiveBooting));
        OnPropertyChanged(nameof(LiveChannel));
    }

    // ------------------------------------------------------------------ eventos das lives

    private void OnLiveNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // Dentro das lives só a Twitch e a Kick (e o login delas) ou a página do modo leve. O resto vai para o navegador padrão.
        var isLight = Uri.TryCreate(e.Uri, UriKind.Absolute, out var lu) && lu.Scheme == Uri.UriSchemeHttps &&
                      lu.Host.Equals(LightHost, StringComparison.OrdinalIgnoreCase) && _settings.LiveLightMode;
        if (isLight) return;
        var decision = _policy.Evaluate(e.Uri, e.IsRedirected, e.IsUserInitiated);
        var ok = Uri.TryCreate(e.Uri, UriKind.Absolute, out var u);
        bool HostIs(string d) => ok && (u!.Host.Equals(d, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));
        var isLiveSite = HostIs("twitch.tv") || HostIs("kick.com");
        var isLocalTest = _policy.AllowLocalhostHttp && u is not null && u.IsLoopback;
        if (decision == NavigationDecision.Allow && (isLiveSite || isLocalTest || e.IsRedirected || e.Uri == "about:blank")) return;
        // Login na própria aba (o "Continuar com Google" da Kick vai e volta por aqui).
        if (IsLoginPage(e.Uri)) return;

        e.Cancel = true;
        LoggingService.Log.Info($"[conta{Slot}] Live: navegação para {(ok ? u!.Host : "?")} bloqueada{(e.IsUserInitiated ? "; aberta no navegador padrão" : "")}.");
        if (e.IsUserInitiated && NavigationPolicy.IsSafeExternalUrl(e.Uri)) OpenExternal(e.Uri);
    }

    private void OnLiveNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        // Link para outro canal dentro de uma live: abre como mais uma live da conta.
        if (TryParseLiveLink(e.Uri, out var channel))
        {
            _ = OpenLiveAsync(channel);
            return;
        }
        // A Twitch pedindo outra página dela mesma (login, "entrar no chat"…): abre NA PRÓPRIA aba da
        // live, como um navegador faria — o login feito numa janela à parte não voltava para a live.
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var tu) && tu.Scheme == Uri.UriSchemeHttps &&
            (tu.Host.Equals("twitch.tv", StringComparison.OrdinalIgnoreCase) || tu.Host.EndsWith(".twitch.tv", StringComparison.OrdinalIgnoreCase)) &&
            !tu.Host.Equals("id.twitch.tv", StringComparison.OrdinalIgnoreCase) && sender is CoreWebView2 origem)
        {
            LoggingService.Log.Info($"[conta{Slot}] Live: a Twitch pediu {tu.AbsolutePath}; aberto na própria aba.");
            try { origem.Navigate(e.Uri); } catch { }
            return;
        }
        // "Entrar com Google" da Kick (e afins): janela de login no perfil da conta.
        if (IsLoginPopupUrl(e.Uri))
        {
            OpenLoginPopup(e);
            return;
        }
        LoggingService.Log.Info($"[conta{Slot}] Live: pop-up para {(Uri.TryCreate(e.Uri, UriKind.Absolute, out var pu) ? pu.Host : "?")} aberto no navegador padrão.");
        if (NavigationPolicy.IsSafeExternalUrl(e.Uri) && DateTime.UtcNow - _lastExternalOpenUtc > TimeSpan.FromSeconds(2))
            OpenExternal(e.Uri);
    }

    private void OnLiveProcessFailed(LiveTab tab, CoreWebView2ProcessFailedEventArgs e)
    {
        LoggingService.Log.Warn($"[conta{Slot}] Live {tab.Channel}: ProcessFailed {e.ProcessFailedKind} ({e.Reason})");
        if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
        {
            // Recria só esta live; o jogo e as outras lives não são tocados.
            DisposeTab(tab);
            _ = OpenLiveAsync(tab.Channel);
        }
    }
}

/// <summary>
/// Os bônus do PokeIdle que dá para resgatar com pontos de canal (os mesmos nomes na Twitch e na Kick). O preço é o da
/// Twitch; na Kick o preço é lido na página (o botão de resgatar vem desligado se não tiver pontos).
/// </summary>
public sealed record BonusMeta(string Chave, string Nome, string Palavra, int Horas, int CustoTwitch)
{
    public string Curto => $"{Palavra}{(Horas > 1 ? $" {Horas}h" : "")}";
    public string Texto => $"+15% {Palavra}{(Horas > 1 ? $" ({Horas}h)" : " (1h)")} — {CustoTwitch:N0} na Twitch";

    public static readonly BonusMeta[] Todos =
    {
        new("xp1", "XP", "XP", 1, 300), new("xp3", "XP", "XP", 3, 900), new("xp5", "XP", "XP", 5, 1500), new("xp10", "XP", "XP", 10, 3000),
        new("cap1", "Capture", "Capture", 1, 500), new("cap3", "Capture", "Capture", 3, 1500), new("cap5", "Capture", "Capture", 5, 2500), new("cap10", "Capture", "Capture", 10, 5000),
        new("shi1", "Shiny", "Shiny", 1, 1000), new("shi3", "Shiny", "Shiny", 3, 3000), new("shi5", "Shiny", "Shiny", 5, 5000), new("shi10", "Shiny", "Shiny", 10, 10000),
    };

    public static BonusMeta? Achar(string? chave) => chave is null ? null : Todos.FirstOrDefault(b => b.Chave == chave);
}

/// <summary>Uma tentativa de resgate automático (mostrada na página Canais e metas).</summary>
public sealed record ResgateItem(DateTime Em, int Conta, string Canal, bool Kick, string Bonus, bool Ok, string Resultado);

/// <summary>O histórico dos resgates automáticos desta execução (os mais novos primeiro, até 200).</summary>
public static class ResgateLog
{
    public static System.Collections.ObjectModel.ObservableCollection<ResgateItem> Itens { get; } = new();

    public static void Anotar(int conta, string canal, bool kick, string bonus, bool ok, string resultado)
    {
        void Faz() { Itens.Insert(0, new ResgateItem(DateTime.Now, conta, canal, kick, bonus, ok, resultado)); while (Itens.Count > 200) Itens.RemoveAt(Itens.Count - 1); }
        var d = System.Windows.Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) Faz(); else d.BeginInvoke(Faz);
    }
}
