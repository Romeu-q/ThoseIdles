using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ThoseIdles.Services;

/// <summary>
/// Preço sugerido na tela "Novo anúncio" do mercado do jogo, calculado com o motor do Precificador
/// (briaoale.github.io/tools/precificador-pokemon). A página não pode baixar de lá (CSP do jogo), então o
/// app baixa o motor e as vendas e executa o cálculo na própria página. Só mostra valores; não preenche nem publica nada.
/// </summary>
public sealed partial class BrowserSession
{
    private const string PrecBase = "https://briaoale.github.io/tools/";
    private static readonly string[] PrecArquivos =
        ["catalogo/especies.js", "catalogo/pve-power.js", "motor/market-bonuses.js", "motor/pve-pricing.js", "js/nota.js", "js/central.js"];

    private static readonly SemaphoreSlim PrecLock = new(1, 1);
    private static string? _precBundle;
    private static DateTime _precBundleEm;
    private static readonly HttpClient PrecHttp = new() { Timeout = TimeSpan.FromSeconds(60) };

    private const string PrecificadorPageScript = """
        (() => {
          if (window.__tiPrecHook) return; window.__tiPrecHook = 1;
          const PKS = new Map(); window.__tiPks = PKS;
          const ehPk = (o) => o && typeof o === 'object' && o.ivs && typeof o.ivs === 'object' && Number.isFinite(Number(o.level)) && (o.speciesId != null) && o.id != null;
          const varrer = (o, d) => {
            if (!o || typeof o !== 'object' || d > 7) return;
            if (Array.isArray(o)) { for (const x of o) varrer(x, d + 1); return; }
            if (ehPk(o)) { const a = PKS.get(o.id); PKS.set(o.id, a ? { ...a, ...o } : o); }
            for (const k in o) { const v = o[k]; if (v && typeof v === 'object') varrer(v, d + 1); }
          };
          const WS = window.WebSocket;
          window.WebSocket = new Proxy(WS, { construct(alvo, args) {
            const ws = new alvo(...args);
            try {
              window.__tiPrecWs = ws;
              ws.addEventListener('message', (ev) => {
                if (typeof ev.data !== 'string') return;
                if (window.__tiPrecMerc && ev.data.startsWith('{"t":"market"')) {
                  try { const m = JSON.parse(ev.data); if (m.aba === 'vitrine') { const f = window.__tiPrecMerc; window.__tiPrecMerc = null; ev.stopImmediatePropagation(); f(m); return; } } catch {}
                }
                if (ev.data.indexOf('"ivs"') < 0) return;
                try { varrer(JSON.parse(ev.data), 0); } catch {}
              });
            } catch {}
            return ws;
          } });

          const fmt = (n) => new Intl.NumberFormat('pt-BR').format(Math.round(n));
          const pedidos = {}; let seq = 0;
          window.__tiPrecResp = (id, r) => { const f = pedidos[id]; delete pedidos[id]; if (f) f(r); };
          const precificar = (sheet) => new Promise((ok) => {
            const id = ++seq; pedidos[id] = ok;
            try { window.chrome.webview.postMessage({ ti: 'precificar', id, txt: sheet.txt, cands: sheet.c }); } catch { ok({ erro: 'sem canal' }); }
            setTimeout(() => { if (pedidos[id]) { delete pedidos[id]; ok({ erro: 'demorou demais' }); } }, 90000);
          });
          const mercado = (busca, moeda) => new Promise((ok) => {
            const ws = window.__tiPrecWs;
            if (!ws || ws.readyState !== 1 || window.__tiPrecMerc) return ok(null);
            const t = setTimeout(() => { window.__tiPrecMerc = null; ok(null); }, 6000);
            window.__tiPrecMerc = (m) => { clearTimeout(t); ok(m); };
            ws.send(JSON.stringify({ t: 'market.listar', tipo: 'pokemon', moeda, busca, ordem: 'recentes', criterios: [], elementos: [], tiposUnidos: true,
              categoria: '', soShiny: false, soP5: false, soMega: false, soLendario: false, soTmElemental: false, soTmAoe: false, semOutland: false, pagina: 0, especieId: 0 }));
          });
          const mediana = (xs) => { const s = xs.filter((x) => x > 0).sort((a, b) => a - b); return s.length ? s[Math.floor(s.length / 2)] : 0; };
          const TAXA = new Map();
          async function taxaCoins(nome) {
            const c = TAXA.get(nome); if (c && Date.now() - c.em < 30 * 60000) return c.v;
            const g = await mercado(nome, 'gold'); const o = await mercado(nome, 'orb');
            const pg = mediana((g?.linhas || []).map((a) => Number(a.preco)));
            const po = mediana((o?.linhas || []).map((a) => Number(a.preco)));
            const v = pg > 0 && po > 0 ? pg / po : null;
            TAXA.set(nome, { v, em: Date.now() }); return v;
          }

          const fichaDe = (pk) => ({ speciesId: pk.speciesId, level: pk.level, potencia: pk.potencia, quality: pk.quality ?? pk.qualidade, shiny: !!pk.shiny,
            ivs: pk.ivs, tmElemental: pk.tmElemental ?? pk.tm_elemental ?? null, tmAoe: [true, 'true', 1].includes(pk.tmAoe ?? pk.tm_aoe) });
          function candidatos(caixa) {
            const txt = (caixa.innerText || '').replace(/\s+/g, ' ');
            const nv = txt.match(/(?:Nv|Lv|N[íi]vel|Level)\.?\s*([\d.,]+)/i); if (!nv) return null;
            const nivel = Number(nv[1].replace(/[.,]/g, ''));
            const c = [...PKS.values()].filter((pk) => Number(pk.level) === nivel).map(fichaDe);
            return { txt: txt.slice(0, 400), c: c.slice(-40) };
          }

          async function montar(caixa) {
            const ajuda = caixa.querySelector('#cm-preco-ajuda'); if (!ajuda || caixa.querySelector('#ti-prec')) return;
            const el = document.createElement('div'); el.id = 'ti-prec';
            el.style.cssText = 'margin:6px 0 2px;padding:6px 10px;border-radius:8px;background:rgba(139,92,246,.15);border:1px solid rgba(167,139,250,.45);font-size:12.5px;line-height:1.5';
            el.textContent = '💎 Precificador: calculando…';
            ajuda.parentElement.insertAdjacentElement('afterend', el);
            const cand = candidatos(caixa);
            if (!cand) { el.textContent = '💎 Precificador: não li o nível do pokémon nesta tela'; return; }
            const r = cand.c.length ? await precificar(cand) : { erro: 'abra a ficha deste pokémon uma vez e tente de novo' };
            if (!el.isConnected) return;
            if (!r || r.erro || !r.median) { el.textContent = '💎 Precificador: ' + (r?.erro || 'sem preço para este pokémon'); return; }
            el.innerHTML = `💎 <b>~${fmt(r.median)} gemas</b> <span style="opacity:.7">(${fmt(r.low)}–${fmt(r.high)})</span><span id="ti-prec-coins"></span>`;
            const taxa = await taxaCoins(r.nome);
            const sp = el.querySelector('#ti-prec-coins'); if (!sp) return;
            if (taxa) sp.innerHTML = ` · 🪙 <b>~${fmt(r.median * taxa)} coins</b> <span style="opacity:.7">(${fmt(r.low * taxa)}–${fmt(r.high * taxa)})</span>`;
          }
          // Botão "🏷 Anunciar" na ficha: abre Mercado → Anunciar → Um Pokémon e escolhe este pokémon.
          const esperar = async (f, ms = 6000) => { const fim = Date.now() + ms; while (Date.now() < fim) { const v = f(); if (v) return v; await new Promise((r) => setTimeout(r, 120)); } return null; };
          const avisar = (m) => { try { window.__tiUI?.toast?.('Anunciar', m, 'erro'); } catch {} if (!window.__tiUI?.toast) alert(m); };
          function pkDaFicha() {
            const corpo = document.getElementById('ficha-corpo'); const f = corpo && window.__tiHub?.lerFicha?.(corpo); if (!f) return null;
            const MAP = { HP: 'hp', ATK: 'atk', DEF: 'def', SPATK: 'spAtk', 'SP.ATK': 'spAtk', SPDEF: 'spDef', 'SP.DEF': 'spDef', SPD: 'speed', SPEED: 'speed', SPE: 'speed' };
            const ivs = {}; for (const [k, v] of Object.entries(f.stats || {})) { const kk = MAP[k.replace(/\s/g, '')]; if (kk && v.iv) ivs[kk] = v.iv; }
            let c = [...PKS.values()].filter((pk) => Number(pk.level) === f.nivel && !!pk.shiny === !!f.shiny);
            const igualIv = c.filter((pk) => Object.keys(ivs).length && Object.entries(ivs).every(([k, v]) => Number(pk.ivs?.[k]) === v));
            if (igualIv.length) c = igualIv;
            if (c.length > 1 && f.numero) { const n = c.filter((pk) => Number(pk.speciesId) === f.numero); if (n.length) c = n; }
            return c.length === 1 ? c[0] : c.length ? c[c.length - 1] : null;
          }
          async function anunciarDaFicha() {
            const pk = pkDaFicha();
            if (!pk) return avisar('Não achei este pokémon entre os seus. Recarregue a página (F5) e tente de novo.');
            document.querySelector('#ficha-corpo')?.closest('[role="dialog"], .modal, .dlg, .fi-modal')?.querySelector('[data-fechar], .fechar, .dlg-fechar, button[aria-label="Fechar"]')?.click();
            const abrirMerc = document.querySelector('[data-modal="community"]');
            if (!document.getElementById('cm-anunciar')) abrirMerc?.click();
            const bt = await esperar(() => document.getElementById('cm-anunciar')); if (!bt) return avisar('Não consegui abrir o Mercado.');
            bt.click();
            const tp = await esperar(() => document.querySelector('[data-tipo="pokemon"]')); if (!tp) return avisar('Não consegui abrir o anúncio.');
            tp.click();
            const grade = await esperar(() => document.getElementById('cm-pks')); if (!grade) return avisar('Este pokémon não pode ser anunciado agora.');
            const card = await esperar(() => { const c = document.querySelector(`[data-chave="cm-sel${pk.id}"]`); if (!c) grade.scrollTop = grade.scrollHeight; return c; }, 10000);
            if (!card) return avisar('Este pokémon não aparece na lista de anúncio (ele pode estar travado, ser o ativo ou estar abaixo do mínimo do mercado).');
            card.scrollIntoView({ block: 'center' }); card.click();
          }
          function botaoNaFicha() {
            const acoes = document.querySelector('#ficha-corpo .fi-acoes'); if (!acoes || acoes.querySelector('#ti-fi-anunciar')) return;
            if ([...acoes.closest('#ficha-corpo').querySelectorAll('button')].some((b) => /^\s*(comprar|buy)\b/i.test(b.textContent || ''))) return; // ficha de anúncio de outro
            const b = document.createElement('button'); b.type = 'button'; b.id = 'ti-fi-anunciar'; b.className = 'fi-calc fi-acao';
            b.title = 'Anunciar este pokémon no Mercado, com o preço sugerido pelo Precificador'; b.innerHTML = '<span>🏷 Anunciar</span>';
            b.onclick = anunciarDaFicha; acoes.prepend(b);
          }

          new MutationObserver(() => {
            botaoNaFicha();
            const inp = document.getElementById('cm-preco'); if (!inp) return;
            const caixa = inp.closest('.cm-form')?.parentElement; if (caixa && !caixa.querySelector('#ti-prec')) montar(caixa);
          }).observe(document, { childList: true, subtree: true });
        })();
        """;

    private async Task InstalarPrecificadorAsync(CoreWebView2 core)
    {
        try { await core.AddScriptToExecuteOnDocumentCreatedAsync(PrecificadorPageScript); }
        catch (Exception ex) { LoggingService.Log.Info($"[conta{Slot}] Precificador: script não entrou ({ex.Message})"); }
    }

    private static async Task<string> PrecBundleAsync()
    {
        await PrecLock.WaitAsync();
        try
        {
            if (_precBundle is not null && DateTime.UtcNow - _precBundleEm < TimeSpan.FromMinutes(30)) return _precBundle;
            var sb = new StringBuilder();
            foreach (var f in PrecArquivos) sb.Append(await PrecHttp.GetStringAsync(PrecBase + f)).Append(";\n");
            var precos = await PrecHttp.GetStringAsync(PrecBase + "precos.json");
            using (JsonDocument.Parse(precos)) { } // só aceita JSON válido
            sb.Append("window.__tiPrecos=").Append(precos).Append(";\n");
            sb.Append("window.__tiPrecRows=PokeIdleCentral.linhas(window.__tiPrecos);window.__tiPrecCentral=PokeIdleCentral.create(window);window.__tiPrecVer=")
              .Append(JsonSerializer.Serialize(DateTime.UtcNow.Ticks.ToString())).Append(";'ok'");
            _precBundleEm = DateTime.UtcNow;
            return _precBundle = sb.ToString();
        }
        finally { PrecLock.Release(); }
    }

    private static object? LimparFicha(JsonElement sheet)
    {
        if (sheet.ValueKind != JsonValueKind.Object) return null;
        int I(string k) => sheet.TryGetProperty(k, out var v) && v.TryGetDouble(out var d) ? (int)d : 0;
        double D(string k) => sheet.TryGetProperty(k, out var v) && v.TryGetDouble(out var d) ? d : 0;
        var ivs = new Dictionary<string, int>();
        if (sheet.TryGetProperty("ivs", out var iv) && iv.ValueKind == JsonValueKind.Object)
            foreach (var k in new[] { "hp", "atk", "def", "spAtk", "spDef", "speed" })
                ivs[k] = iv.TryGetProperty(k, out var x) && x.TryGetDouble(out var d) ? (int)d : 0;
        var tm = sheet.TryGetProperty("tmElemental", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        if (tm is not null && (tm.Length > 12 || !tm.All(char.IsLetter))) tm = null;
        return new
        {
            speciesId = I("speciesId"), level = I("level"), potencia = Math.Max(1, I("potencia")), quality = D("quality"),
            shiny = sheet.TryGetProperty("shiny", out var s) && s.ValueKind == JsonValueKind.True, ivs, tmElemental = tm,
            tmAoe = sheet.TryGetProperty("tmAoe", out var a) && a.ValueKind == JsonValueKind.True,
        };
    }

    private async Task PrecificarAsync(CoreWebView2 core, int id, string texto, JsonElement cands)
    {
        string resp;
        try
        {
            var lista = cands.EnumerateArray().Take(40).Select(LimparFicha).Where(x => x is not null).ToList();
            var dados = JsonSerializer.Serialize(new { texto = texto.Length > 400 ? texto[..400] : texto, lista });
            LoggingService.Log.Info($"[conta{Slot}] Precificador: pedido com {lista.Count} candidato(s)");

            var pronto = await core.ExecuteScriptAsync("!!window.__tiPrecCentral");
            if (pronto != "true") await core.ExecuteScriptAsync(await PrecBundleAsync());

            resp = await core.ExecuteScriptAsync($$"""
                (() => { try {
                  const d = {{dados}}, P = window.PokeIdlePvePricing, central = window.__tiPrecCentral, precos = window.__tiPrecos;
                  if (!central) return { erro: 'precificador não carregou' };
                  const low = d.texto.toLowerCase(), shinyTela = /shiny|✨/i.test(d.texto);
                  const ok = d.lista.map((p) => ({ p, e: central.species.get(p.speciesId) })).filter((x) => x.e && low.includes(x.e.n.toLowerCase()));
                  ok.sort((a, b) => (b.e.n.length - a.e.n.length) || ((b.p.shiny === shinyTela) - (a.p.shiny === shinyTela)));
                  const x = ok[0]; if (!x) return { erro: 'não achei este pokémon (abra a ficha dele uma vez)' };
                  const sheet = { ...x.p, nome: x.e.n };
                  try { sheet.nota = PokeIdleNota.create(central.species).nota(x.e.id, sheet); } catch {}
                  const r = P.priceSheet(central, sheet, { rows: window.__tiPrecRows, itemPrices: precos.itens, now: Date.parse(precos.geradoEm),
                    bias: precos.correcao?.bias, correcao: precos.correcao });
                  if (!r.available) return { erro: 'poucas vendas parecidas' };
                  return { nome: x.e.n, low: r.low, median: r.median, high: r.high };
                } catch (err) { return { erro: String(err && err.message || err).slice(0, 120) }; } })()
                """);
            LoggingService.Log.Info($"[conta{Slot}] Precificador: {(resp.Length > 200 ? resp[..200] : resp)}");
        }
        catch (Exception ex)
        {
            LoggingService.Log.Info($"[conta{Slot}] Precificador: {ex.Message}");
            resp = JsonSerializer.Serialize(new { erro = "não consegui baixar o precificador" });
        }
        try { await core.ExecuteScriptAsync($"window.__tiPrecResp && window.__tiPrecResp({id}, {resp})"); } catch { }
    }
}
