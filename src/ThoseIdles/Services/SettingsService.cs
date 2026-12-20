using System.Text.Json;
using System.Text.Json.Serialization;

namespace ThoseIdles.Services;

public sealed class AccountSettings
{
    /// <summary>1 a 4. Determina o nome do perfil WebView2 (conta1…conta4), que nunca muda.</summary>
    public int Slot { get; set; }

    /// <summary>Nome exibido. Renomear não toca no perfil nem na sessão.</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>
    /// O nome foi escolhido à mão ("Mudar o nome"). Sem isso, a conta passa a se chamar pelo nick do jogador assim que
    /// o app lê o nick (contas antigas renomeadas, com nome diferente de "Conta N", contam como escolhidas à mão).
    /// </summary>
    public bool NomeManual { get; set; }

    /// <summary>O nome atual veio do nick do jogo (não conta como escolhido à mão na migração acima).</summary>
    public bool NomeAutomatico { get; set; }

    /// <summary>Se a conta abre junto com "Abrir todas" / na inicialização.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Extensão /hunt ligada nesta conta (só vale com <see cref="AppSettings.EnableHuntExtension"/>).</summary>
    public bool HuntEnabled { get; set; } = true;

    /// <summary>Zoom da página desta conta (1.0 = 100%). Ctrl + roda do mouse na página ajusta e salva.</summary>
    public double Zoom { get; set; }

    /// <summary>Modo econômico: a conta fica conectada por um cliente leve, sem a página do jogo.</summary>
    public bool EconomyMode { get; set; }

    /// <summary>Nick/token/aparelho do jogo para o modo econômico, criptografados com DPAPI (só este usuário do Windows lê).</summary>
    public string? EconomySessionProtected { get; set; }

    /// <summary>
    /// Lives abertas nesta conta (reabrem com ela): canal da Twitch ("canal") ou da Kick ("kick:canal").
    /// O bônus da Twitch soma por live; na Kick, assistir rende os pontos do canal para os resgates.
    /// </summary>
    public List<string> LiveChannels { get; set; } = new();

    /// <summary>Meta de cada live: canal → chave do bônus a resgatar sozinho (vazio = sem meta).</summary>
    public Dictionary<string, string> LiveMetas { get; set; } = new();
    /// <summary>Por canal: as recompensas do PokeIdle que o canal tem (chaves de BonusMeta), lidas na página da live.</summary>
    public Dictionary<string, List<string>> LiveRecompensas { get; set; } = new();

    /// <summary>Formato antigo (uma live só). Lido apenas para migrar para <see cref="LiveChannels"/>.</summary>
    [JsonPropertyName("liveChannel")]
    public string? LegacyLiveChannel { get; set; }

    /// <summary>Se a live desta conta aparece na tela. Escondida ela continua aberta, como uma aba em segundo plano.</summary>
    public bool LiveVisible { get; set; }

    /// <summary>Altura da live em relação ao painel da conta (0.15–0.85).</summary>
    public double LiveSplit { get; set; } = 0.4;

    /// <summary>Id e pasta da extensão instalada neste perfil (o id de uma extensão desempacotada depende da pasta).</summary>
    public string? HuntExtensionId { get; set; }
    public string? HuntExtensionFolder { get; set; }
    /// <summary>A Rotom Sniper instalada no perfil desta conta (id e pasta da versão).</summary>
    public string? RotomExtensionId { get; set; }
    public string? RotomExtensionFolder { get; set; }

    /// <summary>Compra automaticamente no Market NPC (em ouro) pokébolas, poções e revives quando o estoque estiver acabando.</summary>
    public bool AutoBuyBalls { get; set; } = true;
    public bool AutoBuyPotions { get; set; } = true;
    public bool AutoBuyRevives { get; set; } = true;

    /// <summary>Quando uma pokébola marcada tiver menos que isso na bolsa, compra <see cref="AutoBuyBallsQty"/>.</summary>
    public int AutoBuyBallsMin { get; set; } = 100;
    public int AutoBuyBallsQty { get; set; } = 500;

    /// <summary>Quando uma poção ou revive marcado tiver menos que isso na bolsa, compra <see cref="AutoBuyItemsQty"/>.</summary>
    public int AutoBuyItemsMin { get; set; } = 30;
    public int AutoBuyItemsQty { get; set; } = 100;

    /// <summary>IDs de bolas/poções/revives marcados diretamente para auto-compra no Market (além dos marcados na automação).</summary>
    public List<int> AutoBuyExtraIds { get; set; } = new();

    /// <summary>IDs de bolas/poções/revives que o usuário desligou da auto-compra mesmo estando na automação.</summary>
    public List<int> AutoBuyDisabledIds { get; set; } = new();

    /// <summary>Seleciona automaticamente o maior tier da Outland liberado pelo nível do treinador.</summary>
    public bool AutoOutlandTier { get; set; } = true;

    [JsonIgnore]
    public string ProfileName => ProfileManager.ProfileNameForSlot(Slot);
}

/// <summary>Posições das divisórias (frações 0–1 da área útil). Ajustadas arrastando na tela.</summary>
public sealed class LayoutSplits
{
    /// <summary>Altura da linha de cima na grade.</summary>
    public double Row { get; set; } = 0.5;
    /// <summary>Largura da conta 1 dentro da linha de cima (o resto é da conta 2).</summary>
    public double Top { get; set; } = 0.5;
    /// <summary>Largura da conta 3 dentro da linha de baixo (o resto é da conta 4).</summary>
    public double Bottom { get; set; } = 0.5;
    /// <summary>No modo "uma conta": largura da conta em foco (o resto é a coluna de miniaturas).</summary>
    public double Focus { get; set; } = 0.78;

    public void Normalize()
    {
        Row = Clamp(Row);
        Top = Clamp(Top);
        Bottom = Clamp(Bottom);
        Focus = Math.Clamp(double.IsFinite(Focus) ? Focus : 0.78, 0.3, 0.95);
    }

    private static double Clamp(double v) => Math.Clamp(double.IsFinite(v) ? v : 0.5, 0.1, 0.9);
}

public sealed class WindowPlacement
{
    /// <summary>null = ainda não posicionada (centraliza).</summary>
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 1400;
    public double Height { get; set; } = 900;
    public bool Maximized { get; set; } = true;
}

public sealed class AppSettings
{
    public const int AccountCount = 4;

    public string StartUrl { get; set; } = "https://pokeidle.io/app";
    public List<AccountSettings> Accounts { get; set; } = new();

    public bool StartAllOnLaunch { get; set; } = true;

    /// <summary>Quantas contas o jogador usa (1–4): só as primeiras N aparecem e abrem.</summary>
    public int VisibleAccounts { get; set; } = AccountCount;

    /// <summary>Habilita DevTools (F12 / botão). Desligado por padrão.</summary>
    public bool DeveloperMode { get; set; }

    /// <summary>Observa o WebSocket do jogo (via DevTools Protocol, só leitura) para o indicador "Conectado".</summary>
    public bool MonitorGameConnection { get; set; } = true;

    public int MemoryPollSeconds { get; set; } = 5;

    /// <summary>Zoom das páginas na grade 2x2 (1.0 = 100%).</summary>
    public double GridZoom { get; set; } = 1.0;

    /// <summary>No modo foco, as outras contas viram miniaturas reduzidas por zoom (o jogo segue rodando).</summary>
    public bool ScaleThumbnails { get; set; } = true;

    /// <summary>Renderiza a UI WPF por software: o anfitrião não carrega Direct3D. Os jogos não são afetados.</summary>
    public bool SoftwareRenderingForUi { get; set; } = true;

    /// <summary>
    /// Opcional e desligado por padrão: pede ao WebView2 MemoryUsageTargetLevel.Low nas miniaturas.
    /// Não pausa scripts, mas pode descartar caches e deixar a página mais lenta quando voltar ao foco.
    /// </summary>
    public bool LowMemoryTargetForThumbnails { get; set; }

    /// <summary>
    /// Carrega a extensão "/hunt for PokeIdle" (guia de hunts, só leitura) nos perfis.
    /// Desligado por padrão: o ambiente WebView2 só habilita extensões quando isto está ligado.
    /// </summary>
    public bool EnableHuntExtension { get; set; }

    /// <summary>Consulta a loja ao abrir o app e a cada 12 h; versão nova é baixada e validada sozinha.</summary>
    public bool AutoUpdateHuntExtension { get; set; } = true;

    /// <summary>Live da Twitch: abre muda (o áudio fica desligado no WebView2, não só no player).</summary>
    public bool LiveMutedByDefault { get; set; } = true;

    /// <summary>Live da Twitch: qualidade padrão 160p (gravada uma vez; trocar no player continua valendo).</summary>
    public bool LiveLowestQuality { get; set; } = true;

    /// <summary>
    /// Resumo de todas as contas (janela com os números das quatro: ouro/h, XP/h, capturas, shinies…). Com a
    /// página do jogo aberta, um script repassa ao app o que o servidor já manda (só leitura).
    /// </summary>
    public bool EnableResumo { get; set; } = true;

    /// <summary>Com conta aberta, não deixa o computador entrar em repouso.</summary>
    public bool KeepAwake { get; set; } = true;

    /// <summary>Fechar a janela só esconde o app (ícone perto do relógio); contas e lives seguem.</summary>
    public bool RunInBackground { get; set; } = true;

    /// <summary>Minimizar esconde o app no ícone perto do relógio (sai da barra de tarefas).</summary>
    public bool MinimizeToTray { get; set; }

    /// <summary>Tarefas da tela Objetivos.</summary>
    public List<Objetivo> Objetivos { get; set; } = new();

    /// <summary>Quadros por segundo nos jogos (0 = sem limite).</summary>
    public int GameFps { get; set; } = 30;

    /// <summary>Conta fora da tela por 2 min entra no modo econômico sozinha; volta ao aparecer.</summary>
    public bool UltraEconomy { get; set; } = true;

    /// <summary>Ir sozinho para a melhor hunt de XP quando ela mudar.</summary>
    public bool AutoMelhorHunt { get; set; } = true;
    public bool AutoPasse { get; set; } = true;

    /// <summary>Webhook do Discord para os avisos (vazio = desligado).</summary>
    public string DiscordWebhook { get; set; } = "";

    /// <summary>
    /// PokéIdle Hub (pokeidleguide.io): botões na ficha do Pokémon (Pokédex, Calcular XP, Vale a
    /// pena?) e no jogo (Guias…) que abrem o site numa janela do app, já com a ficha preenchida.
    /// </summary>
    public bool EnablePokeIdleHub { get; set; } = true;

    /// <summary>Reabre a live de cada conta quando a conta abre.</summary>
    public bool ReopenLives { get; set; } = true;

    /// <summary>
    /// Modo leve: em vez do site inteiro da Twitch, uma página mínima do app com o PLAYER e o CHAT
    /// oficiais incorporados (embed). Desligado por padrão: o chat incorporado precisa reconhecer o
    /// login da Twitch para o jogo detectar o jogador — confira na sua conta antes de usar.
    /// </summary>
    public bool LiveLightMode { get; set; }

    /// <summary>Live escondida: pede ao WebView2 meta de memória baixa para aquela aba (o jogo não é afetado).</summary>
    public bool LiveHiddenLowMemory { get; set; } = true;

    /// <summary>
    /// Recarrega cada live a cada N minutos (0 = nunca). A página da live acumula memória e às vezes trava o
    /// player; recarregar a cada 5 min volta ao tamanho inicial e garante o vídeo rodando (e os pontos caindo).
    /// </summary>
    public int LiveReloadMinutes { get; set; } = 5;

    /// <summary>Já passou para o padrão de 5 min (quem tinha o antigo, 60, passa uma vez).</summary>
    public bool LiveReload5 { get; set; }

    /// <summary>Botão "Exportar TXT" na página Shinies do jogo (espécie, potência, qualidade, IVs, valor no RMT).</summary>
    public bool EnableShinyExport { get; set; } = true;

    /// <summary>Botão "🎯 Sniper" no perfil do jogo (compra automática por regras). Desligado por padrão.</summary>
    public bool EnableSniper { get; set; }

    /// <summary>
    /// Já ligou a /hunt e a Rotom Sniper por padrão (uma vez só). Depois disso, se o usuário desligar
    /// alguma, o app respeita e não liga de novo.
    /// </summary>
    public bool ExtensoesPorPadrao { get; set; }

    /// <summary>O usuário já fechou o "como usar" do topo.</summary>
    public bool WelcomeDismissed { get; set; }

    /// <summary>Avisa quando sai uma versão nova do app no GitHub (só avisa; não baixa nada).</summary>
    public bool CheckAppUpdates { get; set; } = true;

    /// <summary>Versão cujo aviso o usuário dispensou (não avisa de novo por ela).</summary>
    public string? DismissedAppUpdate { get; set; }

    /// <summary>Grava amostras de memória em CSV na pasta benchmark.</summary>
    public bool RecordBenchmarkCsv { get; set; }

    /// <summary>Hosts aceitos na navegação principal. "*.dominio" aceita subdomínios.</summary>
    public List<string> AllowedHosts { get; set; } = new();

    public bool FocusMode { get; set; }
    /// <summary>"Uma só": só a conta em foco aparece; as outras ficam ocultas e conectadas.</summary>
    public bool SoloMode { get; set; }

    /// <summary>Já passou para a interface nova (uma conta grande + pílulas + ilha), uma vez só.</summary>
    public bool InterfaceIlha { get; set; }
    /// <summary>Desliga as microanimações da interface (não afeta o WebView2).</summary>
    public bool ReduzirAnimacoes { get; set; }
    /// <summary>O garimpador P5 do Mercado PvP estava ligado: abre o Mercado escondido ao iniciar.</summary>
    public bool GarimpadorAoIniciar { get; set; }
    /// <summary>Barra lateral com os nomes (false = só ícones).</summary>
    public bool MenuLateralAberto { get; set; }
    /// <summary>A barra lateral recolhida (só os ícones).</summary>
    public bool SidebarCompacta { get; set; }
    /// <summary>Modo escuro do tema do PokeIdle (fundo escuro no lugar do xadrez azul).</summary>
    public bool ModoEscuro { get; set; }
    /// <summary>O nível que o usuário quer alcançar com o Pokémon em campo (Resumo: "em quantos dias chego"); 0 = nenhum.</summary>
    public long NivelAlvoPokemon { get; set; }

    /// <summary>A janela principal mostra o RESUMO das contas (os números das quatro de uma vez) no lugar da grade de jogos.</summary>
    public bool SummaryMode { get; set; }

    /// <summary>Abrir já na Econômica resumida (Resumo + contas no modo leve).</summary>
    public bool IniciarResumido { get; set; } = true;
    public int FocusedSlot { get; set; } = 1;

    public WindowPlacement Window { get; set; } = new();

    public LayoutSplits Splits { get; set; } = new();

    public static readonly string[] DefaultAllowedHosts =
    {
        "pokeidle.io", "*.pokeidle.io",
        // Login por Google / Discord / Twitch (o jogo navega na MESMA aba: /auth/<provedor>).
        "accounts.google.com", "*.google.com", "accounts.youtube.com",
        "discord.com", "*.discord.com",
        "id.twitch.tv", "*.twitch.tv",
        // "Vincular Kick" do jogo (o mesmo caminho: /auth/kick → login da Kick → volta).
        "kick.com", "*.kick.com",
        "challenges.cloudflare.com",
    };

    public AccountSettings Account(int slot) => Accounts.First(a => a.Slot == slot);

    /// <summary>Corrige qualquer valor ausente ou fora da faixa depois de ler o arquivo.</summary>
    public void Normalize()
    {
        var fixedAccounts = new List<AccountSettings>(AccountCount);
        for (var slot = 1; slot <= AccountCount; slot++)
        {
            var a = Accounts?.FirstOrDefault(x => x.Slot == slot) ?? new AccountSettings { Slot = slot };
            a.Slot = slot;
            a.DisplayName = string.IsNullOrWhiteSpace(a.DisplayName) ? $"Conta {slot}" : a.DisplayName.Trim();
            if (!a.NomeManual && !a.NomeAutomatico && a.DisplayName != $"Conta {slot}") a.NomeManual = true;
            if (a.DisplayName.Length > 40) a.DisplayName = a.DisplayName[..40];
            fixedAccounts.Add(a);
        }
        Accounts = fixedAccounts;

        if (!Uri.TryCreate(StartUrl, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps)
            StartUrl = "https://pokeidle.io/app";
        MemoryPollSeconds = Math.Clamp(MemoryPollSeconds, 2, 60);
        if (!LiveReload5) { if (LiveReloadMinutes == 60) LiveReloadMinutes = 5; LiveReload5 = true; }
        LiveReloadMinutes = LiveReloadMinutes <= 0 ? 0 : Math.Clamp(LiveReloadMinutes, 5, 24 * 60);
        GridZoom = Math.Clamp(GridZoom, 0.25, 2.0);
        VisibleAccounts = Math.Clamp(VisibleAccounts, 1, AccountCount);
        FocusedSlot = Math.Clamp(FocusedSlot, 1, VisibleAccounts);
        // Os padrões entram sempre (quem tem um settings.json antigo ganha os hosts novos, como a Kick).
        AllowedHosts = (AllowedHosts ?? new()).Concat(DefaultAllowedHosts)
            .Select(h => h.Trim().ToLowerInvariant()).Where(h => h.Length > 0).Distinct().ToList();
        Window ??= new WindowPlacement();
        Splits ??= new LayoutSplits();
        Splits.Normalize();
        foreach (var a in Accounts)
        {
            a.Zoom = Math.Clamp(double.IsFinite(a.Zoom) && a.Zoom > 0 ? a.Zoom : GridZoom, 0.25, 3.0);
            a.LiveSplit = Math.Clamp(double.IsFinite(a.LiveSplit) && a.LiveSplit > 0 ? a.LiveSplit : 0.4, 0.15, 0.85);
            a.LiveChannels ??= new();
            a.LiveMetas ??= new();
            a.LiveRecompensas ??= new();
            if (a.LegacyLiveChannel is { } old && !a.LiveChannels.Contains(old)) a.LiveChannels.Insert(0, old);
            a.LegacyLiveChannel = null;
            a.LiveChannels = a.LiveChannels
                .Where(BrowserSession.IsValidLiveId)
                .Select(c => c.ToLowerInvariant()).Distinct().Take(BrowserSession.MaxLivesPerAccount).ToList();
            a.AutoBuyBallsMin = Math.Clamp(a.AutoBuyBallsMin > 0 ? a.AutoBuyBallsMin : 100, 10, 50_000);
            a.AutoBuyBallsQty = Math.Clamp(a.AutoBuyBallsQty > 0 ? a.AutoBuyBallsQty : 500, 10, 50_000);
            a.AutoBuyItemsMin = Math.Clamp(a.AutoBuyItemsMin > 0 ? a.AutoBuyItemsMin : 30, 5, 10_000);
            a.AutoBuyItemsQty = Math.Clamp(a.AutoBuyItemsQty > 0 ? a.AutoBuyItemsQty : 100, 10, 10_000);
            a.AutoBuyExtraIds = (a.AutoBuyExtraIds ?? new()).Distinct().ToList();
            a.AutoBuyDisabledIds = (a.AutoBuyDisabledIds ?? new()).Distinct().ToList();
        }
    }
}

/// <summary>Lê e grava settings.json com escrita atômica (arquivo temporário + substituição).</summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    private readonly string _path;
    private readonly bool _persist;
    private readonly object _gate = new();

    public AppSettings Current { get; }

    public SettingsService(string path, bool persist = true)
    {
        _path = path;
        _persist = persist;
        Current = Load();
    }

    private AppSettings Load()
    {
        AppSettings? s = null;
        try
        {
            if (File.Exists(_path))
                s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonOptions);
        }
        catch (Exception ex)
        {
            LoggingService.Log.Error("settings.json inválido; usando padrões (o arquivo antigo foi copiado para settings.bad.json)", ex);
            try { File.Copy(_path, Path.ChangeExtension(_path, ".bad.json"), overwrite: true); } catch { }
        }
        s ??= new AppSettings();
        s.Normalize();
        return s;
    }

    public void Save()
    {
        if (!_persist) return;
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var tmp = _path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOptions));
                File.Move(tmp, _path, overwrite: true);
            }
            catch (Exception ex)
            {
                LoggingService.Log.Error("Falha ao salvar settings.json", ex);
            }
        }
    }
}

public sealed class Objetivo
{
    public string Texto { get; set; } = "";
    public bool Semanal { get; set; }
    public DateTime? FeitoEm { get; set; }
}
