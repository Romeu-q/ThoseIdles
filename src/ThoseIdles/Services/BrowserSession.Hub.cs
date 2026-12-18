using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ThoseIdles.Services;

/// <summary>
/// PokéIdle Hub (https://pokeidleguide.io): Pokédex, Calculadora de XP, Vale a pena?, Guias…
/// Os botões que o script do jogo põe na ficha do Pokémon pedem (postMessage) para abrir o Hub numa
/// janela do app, no perfil desta conta, na página certa e já com a ficha colada no campo.
/// A página do jogo só pode pedir ISSO: uma das rotas conhecidas, com um texto curto.
/// </summary>
public sealed partial class BrowserSession
{
    public const string HubOrigin = "https://pokeidleguide.io";
    public const string TrackerOrigin = "https://pokeidle.io/tracker";
    public const string ToolsOrigin = "https://briaoale.github.io/tools/";
    private static readonly string[] HubRoutes = { "pokedex", "xp", "hunt", "vale-a-pena", "mercado", "guias", "wishlist" };
    private static readonly string[] TrackerRoutes = { "", "meta", "ladder", "mensal", "guilds" };
    private static readonly string[] ToolsSubRoutes = { "", "precificador-pokemon/", "tendencias/", "simulador/" };
    private const int HubMaxFicha = 6000;

    private Window? _hubWindow;
    private WebView2? _hubView;
    private string? _hubPending; // script de preencher, à espera do carregamento da página

    private Window? _trackerWindow;
    private WebView2? _trackerView;

    private Window? _toolsWindow;
    private WebView2? _toolsView;

    /// <summary>As janelas do Deck desta conta (o autoteste confere).</summary>
    public Window? HubWindow => _hubWindow;
    public CoreWebView2? HubCore => _hubView?.CoreWebView2;
    public Window? TrackerWindow => _trackerWindow;
    public CoreWebView2? TrackerCore => _trackerView?.CoreWebView2;
    public Window? ToolsWindow => _toolsWindow;
    public CoreWebView2? ToolsCore => _toolsView?.CoreWebView2;

    public static bool IsHubUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && (string.Equals(u.Host, new Uri(HubOrigin).Host, StringComparison.OrdinalIgnoreCase)
            // O endereço antigo (até 11/2026): se ainda redirecionar para o novo, a janela acompanha.
            || string.Equals(u.Host, "pokeidle-gg.pages.dev", StringComparison.OrdinalIgnoreCase));

    public static bool IsTrackerUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && string.Equals(u.Host, "pokeidle.io", StringComparison.OrdinalIgnoreCase)
        && (string.Equals(u.AbsolutePath, "/tracker", StringComparison.OrdinalIgnoreCase)
            || u.AbsolutePath.StartsWith("/tracker/", StringComparison.OrdinalIgnoreCase));

    public static bool IsToolsUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && string.Equals(u.Host, "briaoale.github.io", StringComparison.OrdinalIgnoreCase)
        && (string.Equals(u.AbsolutePath, "/tools", StringComparison.OrdinalIgnoreCase)
            || u.AbsolutePath.StartsWith("/tools/", StringComparison.OrdinalIgnoreCase));

    private static readonly Lazy<string> HubScript = new(() => ReadResource("PokeIdleHub.js"));
    private static readonly Lazy<string> HubSiteScript = new(() => ReadResource("PokeIdleHubSite.js"));
    private static readonly System.Text.RegularExpressions.Regex SlugValido = new("^[a-z0-9][a-z0-9_-]{0,63}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static readonly System.Text.RegularExpressions.Regex NickTrackerValido = new("^[A-Za-z0-9_]{3,20}$");
    private static readonly System.Text.RegularExpressions.Regex HashToolsValido = new("^[A-Za-z0-9_.=&%+-]{1,450}$");

    /// <summary>Da página do Hub: só { ti: 'cacar', slug } (o botão "▶ Caçar" da Calculadora de XP).</summary>
    private void OnHubWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            if (!IsHubUrl(e.Source)) return;
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || Str(r, "ti") != "cacar" || Str(r, "slug") is not { } slug || !SlugValido.IsMatch(slug)) return;
            _ = IrCacarAsync(slug);
        }
        catch { }
    }

    /// <summary>
    /// Leva a conta para a hunt: pela página do jogo (o script dela manda "hunt.select", como o clique
    /// no mapa) ou, no modo econômico, pelo cliente leve. A resposta aparece na janela do Hub.
    /// </summary>
    public async Task IrCacarAsync(string slug)
    {
        LoggingService.Log.Info($"[conta{Slot}] PokéIdle Hub: ir caçar em {slug}.");
        if (_eco is { } eco)
        {
            var (ok, msg) = await eco.IrCacarAsync(slug, texto => AvisarHub(true, texto));
            AvisarHub(ok, msg);
            return;
        }
        if (_core is null) { AvisarHub(false, "A conta está fechada. Abra a conta para ir caçar."); return; }
        // Com a página aberta, o script manda direto ao servidor: então as travas do jogo (3 s sem dano, porta de 10 s
        // e a guarda de 4 s) são esperadas aqui, com o estado que a página repassa.
        for (var i = 0; i < 600; i++)
        {
            var falta = Math.Max(_pageGame.EsperaCombateMs(), Math.Max(_pageGame.EsperaPortaMs(), _pageGame.EsperaGuardaMs()));
            if (falta <= 0) break;
            AvisarHub(true, $"Aguardando {falta / 1000:0.0} s para trocar de hunt (trava do jogo)…");
            await Task.Delay((int)Math.Clamp(falta, 50, 100));
        }
        _pageGame.ArmarGuarda();
        // A página responde com { ti: 'cacou' } (OnGameWebMessage → AvisarHub).
        var tem = await _core.ExecuteScriptAsync($"(window.__tiHub && typeof window.__tiHub.cacar === 'function') ? (window.__tiHub.cacar({JsonSerializer.Serialize(slug)}), true) : false");
        if (tem != "true") AvisarHub(false, "O jogo desta conta ainda não carregou.");
    }

    /// <summary>Manda "passe.resgatar" (prêmio do dia do passe). true se a mensagem saiu.</summary>
    public async Task<bool> ResgatarPasseAsync()
    {
        if (_eco is { } eco) return await eco.EnviarAsync(new { t = "passe.resgatar" });
        if (_core is null) return false;
        var r = await _core.ExecuteScriptAsync("(window.__tiHub && typeof window.__tiHub.passe === 'function') ? window.__tiHub.passe() : false");
        return r == "true";
    }

    private void AvisarHub(bool ok, string msg)
    {
        LoggingService.Log.Info($"[conta{Slot}] Ir caçar: {(ok ? "ok" : "não")} — {msg}");
        if (HubCore is not { } core || !IsHubUrl(core.Source)) return;
        if (msg.Length > 300) msg = msg[..300];
        _ = core.ExecuteScriptAsync($"window.__tiCacou && window.__tiCacou({(ok ? "true" : "false")}, {JsonSerializer.Serialize(msg)})");
    }

    /// <summary>Liga o canal página do jogo → app (uma vez por página/core): Hub e Resumo usam o mesmo.</summary>
    private void EnableGameMessages(CoreWebView2 core)
    {
        core.Settings.IsWebMessageEnabled = true;
        core.WebMessageReceived += OnGameWebMessage;
    }

    private async Task EnableHubButtonsAsync(CoreWebView2 core)
    {
        if (HubScript.Value is not { Length: > 0 } script) return;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
    }

    private void OnGameWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            // Só da página do jogo (a mesma origem do StartUrl), e só a mensagem esperada.
            var origem = new Uri(_settings.StartUrl);
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var src) || !string.Equals(src.Host, origem.Host, StringComparison.OrdinalIgnoreCase)) return;
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var r = doc.RootElement;
            // "J" + a mensagem do servidor (welcome, estado ou batalha), repassada para o Resumo das contas.
            if (r.ValueKind == JsonValueKind.String)
            {
                if (_settings.EnableResumo && r.GetString() is { Length: > 1 } s && s[0] == 'J') FeedPageMessage(s[1..]);
                return;
            }
            if (r.ValueKind != JsonValueKind.Object) return;
            // Resposta do "ir caçar": vai para a janela do Hub, como aviso.
            if (Str(r, "ti") == "cacou")
            {
                AvisarHub(r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True, Str(r, "msg") ?? "");
                return;
            }
            if (Str(r, "ti") == "nivel")
            {
                if (sender is CoreWebView2 nc && r.TryGetProperty("id", out var nid) && nid.TryGetInt32(out var npedido)
                    && r.TryGetProperty("nivel", out var nv) && nv.TryGetInt32(out var nivel) && nivel is >= 1 and <= 1_000_000
                    && r.TryGetProperty("pk", out var npk) && npk.ValueKind == JsonValueKind.Object)
                    _ = OutroNivelAsync(nc, npedido, npk.Clone(), nivel);
                return;
            }
            if (Str(r, "ti") == "precificar")
            {
                if (sender is CoreWebView2 pc && r.TryGetProperty("id", out var pidr) && pidr.TryGetInt32(out var pedido)
                    && r.TryGetProperty("cands", out var cands) && cands.ValueKind == JsonValueKind.Array)
                    _ = PrecificarAsync(pc, pedido, Str(r, "txt") ?? "", cands.Clone());
                return;
            }
            if (Str(r, "ti") == "tracker")
            {
                var nick = Str(r, "nick");
                if (nick is not null && !NickTrackerValido.IsMatch(nick)) return;
                int? pkId = null;
                if (r.TryGetProperty("pokemonId", out var pid))
                {
                    if (!pid.TryGetInt32(out var id) || id is < 1 or > 10_000) return;
                    pkId = id;
                }
                var rotaTk = Str(r, "rota");
                if (rotaTk is not null && !TrackerRoutes.Contains(rotaTk)) return;
                _ = OpenTrackerAsync(nick, pkId, rotaTk);
                return;
            }
            if (Str(r, "ti") == "tools")
            {
                var sub = Str(r, "sub") ?? "";
                if (!ToolsSubRoutes.Contains(sub)) return;
                var hash = Str(r, "hash");
                if (hash is not null && (sub != "precificador-pokemon/" || !HashToolsValido.IsMatch(hash))) return;
                _ = OpenToolsAsync(sub, hash);
                return;
            }
            if (Str(r, "ti") != "hub") return;
            var rota = Str(r, "rota");
            if (rota is null || !HubRoutes.Contains(rota)) return;
            var ficha = Str(r, "ficha");
            var busca = Str(r, "busca");
            if (ficha is { Length: > HubMaxFicha } || busca is { Length: > 80 }) return;
            var alvo = Str(r, "alvo") == "candidato" ? "candidato" : "atual";
            var xp = rota == "xp" && r.TryGetProperty("xp", out var x) ? DadosDeXp(x) : null;
            _ = OpenHubAsync(rota, ficha, busca, alvo, xp);
        }
        catch { }
    }

    private static string? Str(JsonElement o, string p) => o.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static readonly string[] EscolhasBool = { "vip", "xpBoost", "xpBoostPokemon", "boostGuild", "twitch", "kick", "atrasados" };

    /// <summary>
    /// Os dados da conta para a Calculadora de XP, refeitos campo a campo (nada além do que a
    /// Calculadora guarda): nível do treinador e as escolhas de bônus. JSON pronto, ou null.
    /// </summary>
    internal static string? DadosDeXp(JsonElement x)
    {
        if (x.ValueKind != JsonValueKind.Object || !x.TryGetProperty("nivelTreinador", out var nv) || !nv.TryGetInt32(out var nivel) || nivel is < 1 or > 1_000_000)
            return null;
        var escolhas = new Dictionary<string, object>();
        if (x.TryGetProperty("escolhas", out var es) && es.ValueKind == JsonValueKind.Object)
        {
            foreach (var k in EscolhasBool)
                if (es.TryGetProperty(k, out var b) && b.ValueKind is JsonValueKind.True or JsonValueKind.False) escolhas[k] = b.GetBoolean();
            if (es.TryGetProperty("guildPosicao", out var gp) && gp.TryGetInt32(out var g)) escolhas["guildPosicao"] = Math.Clamp(g, 0, 10);
            if (es.TryGetProperty("eventoPct", out var ep) && ep.TryGetDouble(out var ev)) escolhas["eventoPct"] = Math.Clamp(ev, 0, 10_000);
            if (es.TryGetProperty("atrasadosAlvo", out var aa) && aa.TryGetInt32(out var a) && a > 0) escolhas["atrasadosAlvo"] = a;
        }
        return JsonSerializer.Serialize(new { nivelTreinador = nivel, escolhas });
    }

    /// <summary>
    /// Script que roda NO HUB: vai para a rota e, quando o campo aparecer, cola a ficha (ou a busca)
    /// e avisa a página (evento "input"), como se você tivesse colado.
    /// </summary>
    internal static string HubFillScript(string rota, string? ficha, string? busca, string alvo, string? xp = null)
    {
        var dados = JsonSerializer.Serialize(new { rota, ficha = ficha ?? "", busca = busca ?? "", alvo });
        return $$"""
            (async (d, xp) => {
              if (xp && d.rota === 'xp') {
                // A Calculadora guarda o que foi preenchido no navegador: nível e bônus entram ali, e a
                // página é redesenhada para ler (o resto do que você escolheu, como a cadência, fica).
                const CHAVE = 'pokeidle-painel.calculadora-xp.v2';
                let s = {};
                try { s = JSON.parse(localStorage.getItem(CHAVE) || '{}') || {}; } catch { }
                s.nivelTreinador = xp.nivelTreinador;
                s.escolhas = { ...(s.escolhas || {}), ...xp.escolhas };
                s.metaEscolhida = null;
                s.tutorialVisto = true;
                if (d.ficha) { s.fichaAberta = true; s.tutorialFichaVisto = true; }
                try { localStorage.setItem(CHAVE, JSON.stringify(s)); } catch { }
                location.hash = location.hash === '#xp/ti' ? 'xp' : 'xp/ti';
                await new Promise(r => setTimeout(r, 50));
              } else if (location.hash.slice(1).split('/')[0] !== d.rota) location.hash = d.rota;
              if (!d.ficha && !d.busca) return 'rota';
              const esperar = async (sel) => {
                for (let i = 0; i < 150; i++) {
                  const el = document.querySelector(sel);
                  if (el) return el;
                  await new Promise(r => setTimeout(r, 100));
                }
                return null;
              };
              const por = (el, v) => {
                el.value = v;
                el.dispatchEvent(new Event('input', { bubbles: true }));
                el.dispatchEvent(new Event('change', { bubbles: true }));
              };
              let campo = null;
              if (d.rota === 'pokedex' && d.busca) campo = await esperar('#dex-search');
              else if (d.rota === 'xp' && d.ficha) {
                campo = await esperar('#xpc-ficha');
                const det = campo?.closest('details');
                if (det) det.open = true;
              } else if (d.rota === 'vale-a-pena' && d.ficha) {
                if (d.alvo === 'candidato') {
                  (await esperar('[data-modo="ficha"]'))?.click();
                  campo = await esperar('#vp-ficha-cand');
                } else campo = await esperar('#vp-ficha-atual');
              }
              if (!campo) return 'sem campo';
              por(campo, d.rota === 'pokedex' ? d.busca : d.ficha);
              campo.scrollIntoView({ block: 'center' });
              return 'preenchido';
            })({{dados}}, {{xp ?? "null"}})
            """;
    }

    /// <summary>Abre (ou traz para a frente) a janela do Hub desta conta na rota pedida.</summary>
    public async Task OpenHubAsync(string rota, string? ficha = null, string? busca = null, string alvo = "atual", string? xp = null)
    {
        var fill = HubFillScript(rota, ficha, busca, alvo, xp);
        try
        {
            if (_hubWindow is not null && _hubView?.CoreWebView2 is { } atual)
            {
                if (_hubWindow.WindowState == WindowState.Minimized) _hubWindow.WindowState = WindowState.Normal;
                ThoseIdles.Views.DeckHost.Selecionar(_hubWindow);
                if (IsHubUrl(atual.Source)) { await atual.ExecuteScriptAsync(fill); }
                else { _hubPending = fill; atual.Navigate($"{HubOrigin}/#{rota}"); }
                LoggingService.Log.Info($"[conta{Slot}] PokéIdle Hub: {rota}{(ficha is { Length: > 0 } ? " (com a ficha)" : "")}.");
                return;
            }
            if (_hubWindow is not null) { _hubPending = fill; ThoseIdles.Views.DeckHost.Selecionar(_hubWindow); return; } // ainda abrindo

            var wv = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x16, 0x18, 0x1d) };
            var win = new Window
            {
                Title = $"{Account.DisplayName} — PokéIdle Hub",
                Width = 1180,
                Height = 820,
                Content = wv,
                ShowInTaskbar = true,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Application.Current?.MainWindow,
            };
            _hubWindow = win;
            _hubView = wv;
            _hubPending = fill;
            win.Closed += (_, _) =>
            {
                if (_hubWindow == win) { _hubWindow = null; _hubView = null; _hubPending = null; }
                try { wv.Dispose(); } catch { }
            };
            if (!ThoseIdles.Views.DeckHost.Mostrar(win, wv)) win.Show();

            var env = await _profiles.GetEnvironmentAsync();
            await wv.EnsureCoreWebView2Async(env, _profiles.CreateControllerOptions(env, Slot));
            var core = wv.CoreWebView2;
            core.Settings.AreDevToolsEnabled = _settings.DeveloperMode;
            core.Settings.AreHostObjectsAllowed = false;
            // Mensagens só para o "▶ Caçar" (script do app na página do Hub; ver OnHubWebMessage).
            core.Settings.IsWebMessageEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.WebMessageReceived += OnHubWebMessage;
            if (HubSiteScript.Value is { Length: > 0 } site) await core.AddScriptToExecuteOnDocumentCreatedAsync(site);
            core.DocumentTitleChanged += (_, _) => { try { win.Title = $"{Account.DisplayName} — {core.DocumentTitle}"; } catch { } };
            core.NavigationStarting += (_, ev) =>
            {
                // O Hub, o login dos Guias (Discord) e as páginas de login conhecidas ficam aqui;
                // qualquer outro link sai para o navegador padrão.
                if (IsHubUrl(ev.Uri) || IsLoginPage(ev.Uri) || ev.Uri == "about:blank") return;
                ev.Cancel = true;
                if (NavigationPolicy.IsSafeExternalUrl(ev.Uri)) OpenExternal(ev.Uri);
            };
            core.NavigationCompleted += async (_, ev) =>
            {
                if (!ev.IsSuccess || _hubPending is not { } pend || !IsHubUrl(core.Source)) return;
                _hubPending = null;
                try { await core.ExecuteScriptAsync(pend); } catch { }
            };
            core.NewWindowRequested += (_, ev) =>
            {
                if (IsLoginPopupUrl(ev.Uri)) { OpenLoginPopup(ev); return; }
                ev.Handled = true;
                if (IsHubUrl(ev.Uri)) core.Navigate(ev.Uri);
                else if (NavigationPolicy.IsSafeExternalUrl(ev.Uri)) OpenExternal(ev.Uri);
            };
            core.PermissionRequested += OnPermissionRequested;
            core.DownloadStarting += OnDownloadStarting;
            core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
            core.Navigate($"{HubOrigin}/#{rota}");
            LoggingService.Log.Info($"[conta{Slot}] PokéIdle Hub aberto: {rota}{(ficha is { Length: > 0 } ? " (com a ficha)" : "")}.");
        }
        catch (Exception ex)
        {
            LoggingService.Log.Warn($"[conta{Slot}] PokéIdle Hub não abriu ({ex.Message}); abrindo no navegador padrão.");
            try { _hubWindow?.Close(); } catch { }
            OpenExternal($"{HubOrigin}/#{rota}");
        }
    }

    /// <summary>
    /// Abre (ou traz para a frente) o PokeIdle Tracker (https://pokeidle.io/tracker) desta conta.
    /// Se souber o nick do treinador (ou receber speciesId), abre direto na página dele.
    /// </summary>
    public async Task OpenTrackerAsync(string? nick = null, int? pokemonId = null, string? rota = null)
    {
        string targetUrl;
        if (pokemonId is >= 1 and <= 10_000)
            targetUrl = $"{TrackerOrigin}/pokemon/{pokemonId.Value}";
        else if (nick is not null && NickTrackerValido.IsMatch(nick))
            targetUrl = $"{TrackerOrigin}/j/{Uri.EscapeDataString(nick)}";
        else if (!string.IsNullOrEmpty(rota) && TrackerRoutes.Contains(rota))
            targetUrl = $"{TrackerOrigin}/{rota}";
        else if (rota is null && Game.Nick is { } gn && NickTrackerValido.IsMatch(gn))
            targetUrl = $"{TrackerOrigin}/j/{Uri.EscapeDataString(gn)}";
        else
            targetUrl = TrackerOrigin;

        try
        {
            if (_trackerWindow is not null && _trackerView?.CoreWebView2 is { } atual)
            {
                if (_trackerWindow.WindowState == WindowState.Minimized) _trackerWindow.WindowState = WindowState.Normal;
                ThoseIdles.Views.DeckHost.Selecionar(_trackerWindow);
                if (!string.Equals(atual.Source, targetUrl, StringComparison.OrdinalIgnoreCase))
                    atual.Navigate(targetUrl);
                LoggingService.Log.Info($"[conta{Slot}] Tracker reutilizado: {targetUrl}.");
                return;
            }
            if (_trackerWindow is not null) { ThoseIdles.Views.DeckHost.Selecionar(_trackerWindow); return; }

            var wv = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x16, 0x10, 0x14) };
            var win = new Window
            {
                Title = $"{Account.DisplayName} — PokeIdle Tracker",
                Width = 1180,
                Height = 820,
                Content = wv,
                ShowInTaskbar = true,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Application.Current?.MainWindow,
            };
            _trackerWindow = win;
            _trackerView = wv;
            win.Closed += (_, _) =>
            {
                if (_trackerWindow == win) { _trackerWindow = null; _trackerView = null; }
                try { wv.Dispose(); } catch { }
            };
            if (!ThoseIdles.Views.DeckHost.Mostrar(win, wv)) win.Show();

            var env = await _profiles.GetEnvironmentAsync();
            await wv.EnsureCoreWebView2Async(env, _profiles.CreateControllerOptions(env, Slot));
            var core = wv.CoreWebView2;
            core.Settings.AreDevToolsEnabled = _settings.DeveloperMode;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.DocumentTitleChanged += (_, _) => { try { win.Title = $"{Account.DisplayName} — {core.DocumentTitle}"; } catch { } };
            core.NavigationStarting += (_, ev) =>
            {
                // PROTEÇÃO CRÍTICA: nunca deixa o botão "Jogar" (/app) abrir outra instância do jogo neste perfil,
                // o que derrubaria a sessão principal com 4001 ("sessão tomada").
                if (IsTrackerUrl(ev.Uri) || ev.Uri == "about:blank") return;
                ev.Cancel = true;
                if (Uri.TryCreate(ev.Uri, UriKind.Absolute, out var u) && string.Equals(u.Host, "pokeidle.io", StringComparison.OrdinalIgnoreCase)
                    && (u.AbsolutePath is "/" or "/app" || u.AbsolutePath.StartsWith("/app/", StringComparison.OrdinalIgnoreCase)))
                {
                    Application.Current?.MainWindow?.Activate();
                    return;
                }
                if (NavigationPolicy.IsSafeExternalUrl(ev.Uri)) OpenExternal(ev.Uri);
            };
            core.NewWindowRequested += (_, ev) =>
            {
                ev.Handled = true;
                if (IsTrackerUrl(ev.Uri)) core.Navigate(ev.Uri);
                else if (NavigationPolicy.IsSafeExternalUrl(ev.Uri)) OpenExternal(ev.Uri);
            };
            // "Copiar pro ChatGPT" do Precificador precisa da área de transferência; só no Tools.
            core.PermissionRequested += (s2, ev) =>
            {
                if (ev.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && IsToolsUrl(ev.Uri))
                {
                    ev.State = CoreWebView2PermissionState.Allow;
                    ev.SavesInProfile = false;
                    return;
                }
                OnPermissionRequested(s2, ev);
            };
            core.DownloadStarting += OnDownloadStarting;
            core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
            core.Navigate(targetUrl);
            LoggingService.Log.Info($"[conta{Slot}] Tracker aberto: {targetUrl}.");
        }
        catch (Exception ex)
        {
            LoggingService.Log.Warn($"[conta{Slot}] Tracker não abriu ({ex.Message}); abrindo no navegador padrão.");
            try { _trackerWindow?.Close(); } catch { }
            OpenExternal(targetUrl);
        }
    }

    /// <summary>
    /// Abre (ou traz para a frente) o Tools · PokeIdle (https://briaoale.github.io/tools/) desta conta
    /// (Precificador em Gemas, Tendências e Simulador de PvP).
    /// </summary>
    public async Task OpenToolsAsync(string subRoute = "", string? hash = null)
    {
        if (!ToolsSubRoutes.Contains(subRoute)) subRoute = "";
        var safeHash = subRoute == "precificador-pokemon/" && hash is not null && HashToolsValido.IsMatch(hash)
            ? "#" + hash
            : "";
        var targetUrl = $"{ToolsOrigin}{subRoute}{safeHash}";

        try
        {
            if (_toolsWindow is not null && _toolsView?.CoreWebView2 is { } atual)
            {
                if (_toolsWindow.WindowState == WindowState.Minimized) _toolsWindow.WindowState = WindowState.Normal;
                ThoseIdles.Views.DeckHost.Selecionar(_toolsWindow);
                atual.Navigate(targetUrl);
                LoggingService.Log.Info($"[conta{Slot}] Tools reutilizado: {subRoute}{(safeHash.Length > 0 ? " (com ficha)" : "")}.");
                return;
            }
            if (_toolsWindow is not null) { ThoseIdles.Views.DeckHost.Selecionar(_toolsWindow); return; }

            var wv = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x14, 0x16, 0x1c) };
            var win = new Window
            {
                Title = $"{Account.DisplayName} — Tools · PokeIdle",
                Width = 1180,
                Height = 820,
                Content = wv,
                ShowInTaskbar = true,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Application.Current?.MainWindow,
            };
            _toolsWindow = win;
            _toolsView = wv;
            win.Closed += (_, _) =>
            {
                if (_toolsWindow == win) { _toolsWindow = null; _toolsView = null; }
                try { wv.Dispose(); } catch { }
            };
            if (!ThoseIdles.Views.DeckHost.Mostrar(win, wv)) win.Show();

            var env = await _profiles.GetEnvironmentAsync();
            await wv.EnsureCoreWebView2Async(env, _profiles.CreateControllerOptions(env, Slot));
            var core = wv.CoreWebView2;
            core.Settings.AreDevToolsEnabled = _settings.DeveloperMode;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.DocumentTitleChanged += (_, _) => { try { win.Title = $"{Account.DisplayName} — {core.DocumentTitle}"; } catch { } };
            core.NavigationStarting += (_, ev) =>
            {
                if (IsToolsUrl(ev.Uri) || ev.Uri == "about:blank") return;
                ev.Cancel = true;
                if (NavigationPolicy.IsSafeExternalUrl(ev.Uri)) OpenExternal(ev.Uri);
            };
            core.NewWindowRequested += (_, ev) =>
            {
                ev.Handled = true;
                if (IsToolsUrl(ev.Uri)) core.Navigate(ev.Uri);
                else if (NavigationPolicy.IsSafeExternalUrl(ev.Uri)) OpenExternal(ev.Uri);
            };
            core.PermissionRequested += OnPermissionRequested;
            core.DownloadStarting += OnDownloadStarting;
            core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
            core.Navigate(targetUrl);
            LoggingService.Log.Info($"[conta{Slot}] Tools aberto: {subRoute}{(safeHash.Length > 0 ? " (com ficha)" : "")}.");
        }
        catch (Exception ex)
        {
            LoggingService.Log.Warn($"[conta{Slot}] Tools não abriu ({ex.Message}); abrindo no navegador padrão.");
            try { _toolsWindow?.Close(); } catch { }
            OpenExternal(targetUrl);
        }
    }

    /// <summary>Fecha as janelas do Deck desta conta (Hub, Tracker e Tools) quando a conta fecha ou é limpa.</summary>
    private void CloseHubWindow()
    {
        try { _hubWindow?.Close(); } catch { }
        try { _trackerWindow?.Close(); } catch { }
        try { _toolsWindow?.Close(); } catch { }
    }
}
