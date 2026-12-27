using System.Net.Http;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ThoseIdles.Services;

/// <summary>
/// Bot do Top Catch (o placar semanal de espécies diferentes capturadas com bola; zera domingo 00:00 de Brasília).
/// Com a página do jogo aberta, ele:
///  1) pede ao servidor a lista da semana (a mesma mensagem "topcatch.pedir" do painel do jogo);
///  2) compara com as espécies de cada hunt (ignorando Outland, que não conta no Top Catch) usando a chave de Pokédex do jogo;
///  3) sobe região por região (Kanto → Johto → Hoenn → Sinnoh → Unova → Kalos → Alola → Galar → Paldea), do menor nível
///     para o maior dentro de cada região, até o nível do treinador (se cair no Centro por derrota, cura e pula aquela hunt);
///  4) clica na bola dos caídos dessas espécies na lista "caídos" da página (o mesmo clique do jogador, com a bola
///     escolhida lá);
///  5) quando não falta mais nada ao alcance, volta para a hunt em que a conta estava e se desliga.
/// Só roda quando o usuário liga, por conta e risco dele (os Termos de 27/12/2026 restringem automação de fora). Manda no máximo uma bola por caído a cada 2,5 s e respeita as travas de
/// troca de hunt do jogo (via <see cref="IrCacarAsync"/>).
/// </summary>
public sealed partial class BrowserSession
{
    /// Guarda as hunts (com as espécies) do welcome e a última resposta do Top Catch.
    private const string TopCatchHookScript = """
        (() => {
          if (window.__tiTcHook) return; window.__tiTcHook = 1;
          const T = window.__tiTc = { hunts: null, tc: null, tcEm: 0, clicados: new Map(), nivel: 0, slug: null, noCentro: false };
          const lerEst = (e) => {
            if (!e || typeof e !== 'object') return;
            if (Number(e.level) > 0) T.nivel = Number(e.level);
            if ('huntSlug' in e) T.slug = e.huntSlug ?? null;
            if ('noCentro' in e) T.noCentro = !!e.noCentro;
          };
          const WS = window.WebSocket;
          window.WebSocket = new Proxy(WS, { construct(alvo, args) {
            const ws = new alvo(...args);
            try {
              T.ws = ws;
              ws.addEventListener('message', (ev) => {
                const d = ev.data;
                if (typeof d !== 'string' || d.length < 12) return;
                const ini = d.slice(0, 40);
                if (ini.includes('"t":"welcome"')) {
                  try {
                    const m = JSON.parse(d);
                    lerEst(m.estado);
                    if (Array.isArray(m.hunts)) T.hunts = m.hunts.map((h) => {
                      const area = String(h.area ?? '');
                      const regiao = String(h.regiao ?? h.region ?? area ?? '');
                      return {
                        slug: String(h.slug ?? ''), nome: String(h.nome ?? h.name ?? h.slug ?? ''),
                        nivel: Number(h.nivel ?? h.level) || 0, area, regiao,
                        especies: (h.especies ?? []).map((e) => Number(e?.pokeId)).filter((x) => x > 0 && !(x >= 2001 && x < 2059) && !(x >= 10501 && x < 10548)),
                      };
                    }).filter((h) => h.slug && h.especies.length > 0 && h.area.toLowerCase() !== 'outland' && h.regiao.toLowerCase() !== 'outland');
                  } catch {}
                } else if (ini.includes('"t":"estado"')) {
                  try { lerEst(JSON.parse(d).estado); } catch {}
                } else if (ini.includes('"t":"topCatch"')) {
                  try {
                    const m = JSON.parse(d);
                    T.tc = { s: String(m.s ?? ''), chaves: new Set((m.e ?? []).map((x) => String(Array.isArray(x) ? x[0] : x))), parcial: !!m.parcial };
                    T.tcEm = Date.now();
                  } catch {}
                }
              });
            } catch {}
            return ws;
          } });
        })();
        """;

    /// Um passo do bot dentro da página: pede a lista quando precisa, calcula o que falta por hunt e clica nos caídos.
    private const string TopCatchPassoScript = """
        (async (nivelTreinador, nivelPk, slugAtual, bloqueadas) => {
          const T = window.__tiTc;
          if (!T || !T.ws || T.ws.readyState !== 1) return { erro: 'A conexão do jogo nesta conta ainda não foi vista. Recarregue a conta (F5).' };
          if (!T.hunts || !T.hunts.length) return { erro: 'Ainda sem a lista de hunts do jogo (recarregue a conta para o app ler o welcome).' };
          // A lista da semana: pede de novo a cada 60 s (o servidor também avisa a cada captura nova, mas só o painel ouve).
          if (!T.tc || Date.now() - T.tcEm > 60000 || T.tc.parcial) {
            if (!T.pedidoEm || Date.now() - T.pedidoEm > 5000) { T.pedidoEm = Date.now(); T.ws.send(JSON.stringify({ t: 'topcatch.pedir' })); }
            if (!T.tc) return { esperando: true };
          }
          let P;
          try { P = await import('/shared/pokedex.mjs'); } catch (e) { return { erro: 'Não deu para ler a Pokédex do jogo: ' + e.message }; }
          // Nomes das espécies (para casar com os caídos, que a página mostra pelo nome).
          if (!T.nomes) {
            T.nomes = new Map();
            for (const f of ['creatures', 'creatures-novos', 'creatures-formas']) {
              try { const j = await (await fetch('/assets/' + f + '.json')).json(); for (const c of j.creatures ?? []) if (c?.pokeId && c?.name) T.nomes.set(Number(c.pokeId), String(c.name)); } catch {}
            }
          }
          const ehOutland = (h) => String(h.area || '').toLowerCase() === 'outland' || String(h.regiao || '').toLowerCase() === 'outland';
          const ORDEM_REG = { kanto: 1, johto: 2, hoenn: 3, sinnoh: 4, unova: 5, kalos: 6, alola: 7, galar: 8, paldea: 9 };
          const ordemRegiao = (h) => {
            const r = String(h.regiao || h.area || '').trim().toLowerCase();
            if (ORDEM_REG[r]) return ORDEM_REG[r];
            const suf = String(h.slug || '').toLowerCase().split('_').pop();
            if (ORDEM_REG[suf]) return ORDEM_REG[suf];
            const n = h.nivel || 0;
            return n < 150 ? 1 : n < 500 ? 2 : n < 1000 ? 3 : n < 5000 ? 4 : n < 10000 ? 5 : n < 25000 ? 6 : n < 40000 ? 7 : n < 75000 ? 8 : 9;
          };
          const chave = (id) => {
            if ((id >= 2001 && id < 2059) || (id >= 10501 && id < 10548)) return null;
            try { return String(P.chavePokedex(id)); } catch { return null; }
          };
          const faltaNa = (h) => {
            if (ehOutland(h)) return [];
            const out = []; const vistas = new Set();
            for (const id of h.especies) {
              const k = chave(id); if (!k || k === 'null' || T.tc.chaves.has(k) || vistas.has(k)) continue;
              vistas.add(k); out.push({ id, k, nome: T.nomes.get(id) ?? '' });
            }
            return out;
          };
          const nvTr = Number(nivelTreinador) || T.nivel || 0;
          const slug = slugAtual || T.slug || null;
          const bloq = new Set(bloqueadas || []);
          const todas = T.hunts.filter((h) => !ehOutland(h)).map((h) => ({ h, falta: faltaNa(h) }));
          const faltamTotal = new Set(todas.flatMap((x) => x.falta.map((f) => f.k))).size;
          const atual = todas.find((x) => x.h.slug === slug) ?? null;
          // Sobe região por região (Kanto → Johto → Hoenn → Sinnoh → Unova → Kalos → Alola → Galar → Paldea),
          // e dentro de cada região do menor nível para o maior (desempatando por mais espécies faltando), até o nível do treinador.
          const alcance = todas.filter((x) => x.falta.length > 0 && !bloq.has(x.h.slug) && (!nvTr || x.h.nivel <= nvTr));
          alcance.sort((a, b) => ordemRegiao(a.h) - ordemRegiao(b.h) || a.h.nivel - b.h.nivel || b.falta.length - a.falta.length);
          const alvo = alcance[0] ?? null;
          // Caídos das espécies que faltam aqui: uma bola por caído a cada 2,5 s.
          let clicou = 0;
          const nomesAqui = new Set((atual?.falta ?? []).map((f) => f.nome.toLowerCase()).filter(Boolean));
          const agora = Date.now();
          for (const [slot, em] of T.clicados) if (agora - em > 30000) T.clicados.delete(slot);
          if (nomesAqui.size) {
            for (const el of document.querySelectorAll('#caidos-lista .caido')) {
              const quem = el.querySelector('.caido-quem');
              const nome = (quem?.childNodes[0]?.textContent ?? quem?.textContent ?? '').trim().toLowerCase();
              if (!nomesAqui.has(nome)) continue;
              const slot = el.dataset.slot ?? '';
              if (agora - (T.clicados.get(slot) ?? 0) < 2500) continue;
              T.clicados.set(slot, agora); el.click(); clicou++;
            }
            if (clicou) setTimeout(() => { try { T.ws.send(JSON.stringify({ t: 'topcatch.pedir' })); T.pedidoEm = Date.now(); } catch {} }, 3000);
          }
          return {
            semana: T.tc.s, capturadas: T.tc.chaves.size, faltamTotal, clicou,
            slugEfetivo: slug, noCentro: !!T.noCentro,
            atual: atual ? { slug: atual.h.slug, nome: atual.h.nome, faltam: atual.falta.map((f) => f.nome || ('#' + f.id)) } : null,
            alvo: alvo ? { slug: alvo.h.slug, nome: alvo.h.nome, nivel: alvo.h.nivel, faltam: alvo.falta.length } : null,
            foraDoAlcance: todas.filter((x) => x.falta.length > 0 && nvTr > 0 && x.h.nivel > nvTr).length,
          };
        })
        """;

    /// <summary>A chave de Pokédex do jogo para o Top Catch (Outland fica fora porque não conta no Top Catch).</summary>
    internal static string? ChavePokedex(int id)
    {
        if (id < 1) return null;
        if ((id >= 2001 && id < 2059) || (id >= 10501 && id < 10548)) return null; // Outland não conta no Top Catch
        if (id >= 13000 && id < 14000) return (id - 13000).ToString();            // número antigo de Hoenn
        return id.ToString();
    }

    internal static int OrdemRegiaoTopCatch(string? regiao, string slug, int nivel)
    {
        static int DeNome(string s) => s switch
        {
            "kanto" => 1,
            "johto" => 2,
            "hoenn" => 3,
            "sinnoh" => 4,
            "unova" => 5,
            "kalos" => 6,
            "alola" => 7,
            "galar" => 8,
            "paldea" => 9,
            _ => 0,
        };
        var r = DeNome((regiao ?? "").Trim().ToLowerInvariant());
        if (r > 0) return r;
        var idx = slug.LastIndexOf('_');
        if (idx >= 0)
        {
            r = DeNome(slug[(idx + 1)..].ToLowerInvariant());
            if (r > 0) return r;
        }
        return nivel switch
        {
            < 150 => 1,
            < 500 => 2,
            < 1_000 => 3,
            < 5_000 => 4,
            < 10_000 => 5,
            < 25_000 => 6,
            < 40_000 => 7,
            < 75_000 => 8,
            _ => 9,
        };
    }

    private static Dictionary<int, string>? _nomesEspecies;
    private static DateTime _nomesEm;

    private static async Task<Dictionary<int, string>> NomesEspeciesAsync()
    {
        if (_nomesEspecies is { Count: > 0 } n && DateTime.UtcNow - _nomesEm < TimeSpan.FromHours(6)) return n;
        var mapa = new Dictionary<int, string>();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ThoseIdles");
        foreach (var f in new[] { "creatures", "creatures-novos", "creatures-formas" })
        {
            try
            {
                using var doc = JsonDocument.Parse(await http.GetStringAsync(SpeciesCatalog.BaseUrl + f + ".json"));
                if (doc.RootElement.TryGetProperty("creatures", out var cs) && cs.ValueKind == JsonValueKind.Array)
                    foreach (var c in cs.EnumerateArray())
                        if (c.TryGetProperty("pokeId", out var id) && id.ValueKind == JsonValueKind.Number && c.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String)
                            mapa[(int)id.GetDouble()] = nm.GetString()!;
            }
            catch (Exception ex) { LoggingService.Log.Info($"Top Catch: {f}.json não baixou ({ex.Message})."); }
        }
        if (mapa.Count > 0) { _nomesEspecies = mapa; _nomesEm = DateTime.UtcNow; }
        return mapa;
    }

    private DateTime _tcPedidoEm;

    /// <summary>O mesmo passo do script da página, feito no modo econômico: devolve o mesmo JSON.</summary>
    private async Task<string> PassoEconomicoAsync(EconomyClient eco, int nivelTreinador, int nivelPk, string? slugAtual, HashSet<string> bloq, Dictionary<string, DateTime> clicados)
    {
        object R(object o) => o;
        var hunts = eco.HuntsEspecies;
        if (hunts.Count == 0) return JsonSerializer.Serialize(R(new { erro = "Ainda sem a lista de hunts do jogo (reconecte o modo econômico desta conta)." }));
        var tc = eco.TopCatch;
        var agora = DateTime.UtcNow;
        if ((tc is null || agora - tc.Em > TimeSpan.FromSeconds(60) || tc.Parcial) && agora - _tcPedidoEm > TimeSpan.FromSeconds(5))
        {
            _tcPedidoEm = agora;
            await eco.EnviarAsync(new { t = "topcatch.pedir" });
        }
        if (tc is null) return JsonSerializer.Serialize(R(new { esperando = true }));
        var nomes = await NomesEspeciesAsync();

        List<(int Id, string K, string Nome)> FaltaNa(EconomyClient.HuntEspecies h)
        {
            var out_ = new List<(int, string, string)>(); var vistas = new HashSet<string>();
            foreach (var id in h.Especies)
            {
                var k = ChavePokedex(id);
                if (k is null || tc.Chaves.Contains(k) || !vistas.Add(k)) continue;
                out_.Add((id, k, nomes.GetValueOrDefault(id) ?? ""));
            }
            return out_;
        }
        var todas = hunts.Select(h => (H: h, Falta: FaltaNa(h))).ToList();
        var faltamTotal = todas.SelectMany(x => x.Falta.Select(f => f.K)).Distinct().Count();
        var atual = todas.FirstOrDefault(x => x.H.Slug == slugAtual);
        var alvo = todas
            .Where(x => x.Falta.Count > 0 && !bloq.Contains(x.H.Slug) && (nivelTreinador == 0 || x.H.Nivel <= nivelTreinador))
            .OrderBy(x => OrdemRegiaoTopCatch(x.H.Regiao, x.H.Slug, x.H.Nivel))
            .ThenBy(x => x.H.Nivel)
            .ThenByDescending(x => x.Falta.Count)
            .FirstOrDefault();

        // Caídos das espécies que faltam aqui: a bola escolhida como no jogo (a primeira do catálogo que a conta tem).
        var clicou = 0;
        foreach (var k in clicados.Where(c => agora - c.Value > TimeSpan.FromSeconds(30)).Select(c => c.Key).ToList()) clicados.Remove(k);
        var nomesAqui = (atual.H is null ? new() : atual.Falta).Select(f => f.Nome.ToLowerInvariant()).Where(x => x.Length > 0).ToHashSet();
        if (nomesAqui.Count > 0)
        {
            var bola = Game.CatalogoBolas.FirstOrDefault(b => Game.Balls(b.Id) > 0)?.Id;
            foreach (var c in eco.Caidos())
            {
                if (bola is null || !nomesAqui.Contains(c.Nome.Trim().ToLowerInvariant())) continue;
                var chave = c.Slot.ToString() ?? "";
                if (clicados.TryGetValue(chave, out var em) && agora - em < TimeSpan.FromMilliseconds(2500)) continue;
                clicados[chave] = agora;
                if (await eco.EnviarAsync(new { t = "ball.throw", ballId = bola.Value, slot = c.Slot })) clicou++;
            }
            if (clicou > 0) _ = Task.Delay(3000).ContinueWith(_ => { _tcPedidoEm = DateTime.UtcNow; return eco.EnviarAsync(new { t = "topcatch.pedir" }); });
            if (bola is null && eco.Caidos().Count > 0) LoggingService.Log.Info($"[conta{Slot}] Top Catch: sem pokébola para jogar.");
        }
        return JsonSerializer.Serialize(R(new
        {
            semana = tc.Semana, capturadas = tc.Chaves.Count, faltamTotal, clicou,
            slugEfetivo = slugAtual, noCentro = Game.NoCentro,
            atual = atual.H is null ? null : R(new { slug = atual.H.Slug, nome = atual.H.Nome, faltam = atual.Falta.Select(f => f.Nome.Length > 0 ? f.Nome : "#" + f.Id).ToArray() }),
            alvo = alvo.H is null ? null : R(new { slug = alvo.H.Slug, nome = alvo.H.Nome, nivel = alvo.H.Nivel, faltam = alvo.Falta.Count }),
            foraDoAlcance = todas.Count(x => x.Falta.Count > 0 && nivelTreinador > 0 && x.H.Nivel > nivelTreinador),
        }));
    }

    private async Task InstalarHookTopCatchAsync(CoreWebView2 core)
    {
        try { await core.AddScriptToExecuteOnDocumentCreatedAsync(TopCatchHookScript); }
        catch (Exception ex) { LoggingService.Log.Info($"[conta{Slot}] Top Catch: hook não entrou ({ex.Message})"); }
    }

    private CancellationTokenSource? _topCatchCts;
    private string _topCatchStatus = "";

    /// <summary>O bot do Top Catch está rodando nesta conta.</summary>
    public bool TopCatchLigado => _topCatchCts is not null;

    /// <summary>O que o bot está fazendo agora ("Caçando em X: faltam Charmander, Pidgey" etc.).</summary>
    public string TopCatchStatus { get => _topCatchStatus; private set { if (_topCatchStatus != value) { _topCatchStatus = value; OnPropertyChanged(nameof(TopCatchStatus)); } } }

    /// <summary>Liga ou desliga o bot. Ao desligar à mão, a conta fica onde está.</summary>
    public void AlternarTopCatch()
    {
        if (_topCatchCts is { } c) { c.Cancel(); return; }
        if (VerificacaoPendente) { TopCatchStatus = "Responda à verificação do jogo antes de ligar."; return; }
        if (_core is null && _eco is null) { TopCatchStatus = "Abra a página do jogo desta conta ou o modo econômico."; return; }
        var cts = _topCatchCts = new CancellationTokenSource();
        OnPropertyChanged(nameof(TopCatchLigado));
        _ = RodarTopCatchAsync(cts.Token).ContinueWith(_ =>
        {
            if (_topCatchCts == cts) _topCatchCts = null;
            cts.Dispose();
            OnPropertyChanged(nameof(TopCatchLigado));
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private async Task RodarTopCatchAsync(CancellationToken ct)
    {
        var origem = Game.HuntSlug;
        var bloqueadas = new Dictionary<string, DateTime>();
        string? indoPara = null; DateTime indoDesde = default;
        string? huntDaVez = null;
        EconomyClient? ecoCampo = null;
        var clicados = new Dictionary<string, DateTime>();
        var tentativas = new Dictionary<string, int>();
        LoggingService.Log.Info($"[conta{Slot}] Top Catch: bot ligado (hunt de origem: {origem ?? "nenhuma"}).");
        TopCatchStatus = "Lendo a lista da semana…";
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(4000, ct);
                var core = _core;
                var eco = _eco;
                if (core is null && eco is null) { TopCatchStatus = "Parado: a conta está fechada."; break; }
                var agora = DateTime.UtcNow;
                foreach (var k in bloqueadas.Where(b => b.Value < agora).Select(b => b.Key).ToList()) bloqueadas.Remove(k);
                var slug = Game.HuntSlug;
                var nivelTreinador = Game.Level;
                var nivelPk = Game.Ativo?.Level ?? 0;
                string? json = null;
                if (eco is not null)
                {
                    if (ecoCampo != eco) { ecoCampo?.DefinirCampoAsync(false); ecoCampo = eco; await eco.DefinirCampoAsync(true); }
                    json = await PassoEconomicoAsync(eco, (int)nivelTreinador, (int)nivelPk, slug, bloqueadas.Keys.ToHashSet(), clicados);
                }
                else
                {
                ecoCampo = null;
                var chamada = $"({TopCatchPassoScript})({nivelTreinador}, {nivelPk}, {JsonSerializer.Serialize(slug)}, {JsonSerializer.Serialize(bloqueadas.Keys.ToArray())})";
                // ExecuteScriptAsync não espera promessas: o resultado fica numa variável e é lido logo depois.
                await core!.ExecuteScriptAsync($"window.__tiTcRes = undefined; {chamada}.then(r => window.__tiTcRes = JSON.stringify(r), e => window.__tiTcRes = JSON.stringify({{ erro: String(e) }}));");
                for (var i = 0; i < 40 && json is null; i++)
                {
                    await Task.Delay(150, ct);
                    var raw = await core.ExecuteScriptAsync("window.__tiTcRes ?? null");
                    if (raw is not ("null" or "undefined")) json = JsonSerializer.Deserialize<string>(raw);
                }
                }
                if (json is null) { TopCatchStatus = "A página não respondeu; tentando de novo…"; continue; }
                using var doc = JsonDocument.Parse(json);
                var r = doc.RootElement;
                if (r.TryGetProperty("erro", out var erro)) { TopCatchStatus = erro.GetString() ?? "Erro."; continue; }
                if (r.TryGetProperty("esperando", out _)) { TopCatchStatus = "Esperando a lista da semana do servidor…"; continue; }

                if (r.TryGetProperty("slugEfetivo", out var se) && se.ValueKind == JsonValueKind.String) slug ??= se.GetString();
                var noCentro = Game.NoCentro || (r.TryGetProperty("noCentro", out var nc) && nc.ValueKind == JsonValueKind.True);

                var capturadas = r.GetProperty("capturadas").GetInt32();
                var faltamTotal = r.GetProperty("faltamTotal").GetInt32();
                var fora = r.GetProperty("foraDoAlcance").GetInt32();
                var clicou = r.GetProperty("clicou").GetInt32();
                if (clicou > 0) LoggingService.Log.Info($"[conta{Slot}] Top Catch: bola em {clicou} caído(s) de espécie nova.");

                // A troca de hunt pedida não aconteceu em 20 s: a hunt é bloqueada por 30 min (acesso, nível, Outland...).
                if (indoPara is not null)
                {
                    if (slug == indoPara) { tentativas.Remove(indoPara); indoPara = null; }
                    else if (agora - indoDesde > TimeSpan.FromSeconds(12))
                    {
                        var n = tentativas.GetValueOrDefault(indoPara) + 1;
                        tentativas[indoPara] = n;
                        var motivo = _eco?.UltimoErro is { } ue && _eco.UltimoErroEm > indoDesde.AddSeconds(-70) ? $" (o jogo respondeu: {ue})" : "";
                        if (n >= 3)
                        {
                            LoggingService.Log.Info($"[conta{Slot}] Top Catch: não entrou em {indoPara} em 3 tentativas{motivo}; pulando essa hunt por 30 min.");
                            bloqueadas[indoPara] = agora.AddMinutes(30); tentativas.Remove(indoPara);
                        }
                        else LoggingService.Log.Info($"[conta{Slot}] Top Catch: não entrou em {indoPara} (tentativa {n} de 3){motivo}; tentando de novo.");
                        indoPara = null;
                        continue; // recalcula com a lista de puladas atualizada
                    }
                    else { TopCatchStatus = "Indo para a próxima hunt…"; continue; }
                }

                // Se a conta estava numa hunt e caiu no Centro Pokémon (time derrotado), cura e bloqueia essa hunt por 30 min.
                if (noCentro && slug is null && huntDaVez is not null)
                {
                    var huntPesada = huntDaVez;
                    huntDaVez = null;
                    bloqueadas[huntPesada] = agora.AddMinutes(30);
                    TopCatchStatus = $"Time derrotado em {huntPesada}; curando no Centro e tentando outra hunt…";
                    LoggingService.Log.Info($"[conta{Slot}] Top Catch: caiu no Centro vindo de {huntPesada}; curando e pulando por 30 min.");
                    await CurarNoCentroTopCatchAsync(core, eco);
                    await Task.Delay(1200, ct);
                    continue;
                }

                if (slug != huntDaVez) huntDaVez = slug;

                var atualTem = r.TryGetProperty("atual", out var at) && at.ValueKind == JsonValueKind.Object ? at : (JsonElement?)null;
                var faltamAqui = atualTem is { } a ? a.GetProperty("faltam").EnumerateArray().Select(x => x.GetString() ?? "").ToList() : new List<string>();
                var alvo = r.TryGetProperty("alvo", out var al) && al.ValueKind == JsonValueKind.Object ? al : (JsonElement?)null;

                // Fica na hunt atual até capturar todas as espécies que faltam nela (sem timeout de 10 min).
                if (faltamAqui.Count > 0)
                {
                    TopCatchStatus = $"Semana: {capturadas} espécies. Em {atualTem!.Value.GetProperty("nome").GetString()}, faltam {string.Join(", ", faltamAqui.Take(4))}{(faltamAqui.Count > 4 ? $" e mais {faltamAqui.Count - 4}" : "")}.";
                    continue;
                }
                if (alvo is { } alv && alv.GetProperty("slug").GetString() is { } novo && novo != slug)
                {
                    if (noCentro) await CurarNoCentroTopCatchAsync(core, eco);
                    TopCatchStatus = $"Semana: {capturadas} espécies. Indo para {alv.GetProperty("nome").GetString()} (Nv {alv.GetProperty("nivel").GetInt32():N0}, {alv.GetProperty("faltam").GetInt32()} espécies novas).";
                    LoggingService.Log.Info($"[conta{Slot}] Top Catch: indo para {novo}.");
                    indoPara = novo;
                    await IrCacarAsync(novo);
                    indoDesde = DateTime.UtcNow; // conta depois de mandar (a espera da trava do jogo pode levar até 1 min)
                    continue;
                }
                // Nada mais ao alcance: volta para onde estava e desliga.
                var puladas = bloqueadas.Count;
                TopCatchStatus = $"Pronto: {capturadas} espécies na semana; nada mais ao alcance"
                    + (fora > 0 ? $" ({fora} hunts acima do nível do treinador)" : "")
                    + (puladas > 0 ? $" ({puladas} puladas por derrota/acesso)" : "")
                    + ".";
                LoggingService.Log.Info($"[conta{Slot}] Top Catch: {TopCatchStatus}");
                if (noCentro) await CurarNoCentroTopCatchAsync(core, eco);
                if (origem is not null && origem != slug) await IrCacarAsync(origem);
                break;
            }
        }
        catch (OperationCanceledException) { TopCatchStatus = "Desligado."; }
        catch (Exception ex)
        {
            TopCatchStatus = "Parou com erro: " + ex.Message;
            LoggingService.Log.Warn($"[conta{Slot}] Top Catch: {ex}");
        }
        // Modo econômico: o servidor volta a não mandar o campo.
        if (ecoCampo is not null) { try { await ecoCampo.DefinirCampoAsync(false); } catch { } }
        LoggingService.Log.Info($"[conta{Slot}] Top Catch: bot desligado.");
    }

    private static async Task CurarNoCentroTopCatchAsync(CoreWebView2? core, EconomyClient? eco)
    {
        try
        {
            if (eco is not null) await eco.EnviarAsync(new { t = "centro.curar" });
            else if (core is not null) await core.ExecuteScriptAsync("try { window.__tiTc?.ws?.send(JSON.stringify({ t: 'centro.curar' })); } catch {}");
        }
        catch { }
    }
}
