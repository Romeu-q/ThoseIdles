using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ThoseIdles.Services;

/// <summary>
/// Consulta (só leitura) das ofertas de Pokémon do mercado do jogo, pela conexão que a página da
/// conta já tem aberta. Manda o mesmo pedido que a aba Mercado do jogo manda ("market.listar") e
/// devolve a resposta crua. Nunca compra, vende nem anuncia nada.
/// </summary>
public sealed partial class BrowserSession
{
    /// Guarda o WebSocket do jogo e a última resposta do mercado pedida pelo app.
    private const string MercadoHookScript = """
        (() => {
          if (window.__tiMercadoHook) return; window.__tiMercadoHook = 1;
          const WS = window.WebSocket;
          window.WebSocket = new Proxy(WS, { construct(alvo, args) {
            const ws = new alvo(...args);
            try {
              window.__tiWs = ws;
              ws.addEventListener('message', (ev) => {
                if (!window.__tiMercadoEspera || typeof ev.data !== 'string' || !ev.data.startsWith('{"t":"market"')) return;
                try { const m = JSON.parse(ev.data); if (m.aba === 'vitrine') { window.__tiMercadoResp = ev.data; window.__tiMercadoEspera = false; } } catch {}
              });
            } catch {}
            return ws;
          } });
        })();
        """;

    private async Task InstalarHookMercadoAsync(CoreWebView2 core)
    {
        try { await core.AddScriptToExecuteOnDocumentCreatedAsync(MercadoHookScript); }
        catch (Exception ex) { LoggingService.Log.Info($"[conta{Slot}] Mercado: hook não entrou ({ex.Message})"); }
    }

    private readonly SemaphoreSlim _mercadoLock = new(1, 1);

    /// <summary>Pede uma página das ofertas de Pokémon. Retorna o JSON da resposta do jogo, ou o motivo de não dar.</summary>
    /// <summary>Os filtros do RMT do jogo que a tela do app pode mandar (os mesmos campos do pedido da vitrine do jogo).</summary>
    private static readonly HashSet<string> FiltrosDoMercado = new(StringComparer.Ordinal)
    {
        "ordem", "criterios", "elementos", "tiposUnidos", "soShiny", "soP5", "soMega", "soLendario", "soTmElemental", "soTmAoe", "semOutland",
        "nivelMin", "nivelMax", "potenciaMin", "potenciaMax", "qualidadeMin", "qualidadeMax", "notaMin", "notaMax", "bstMin", "bstMax",
        "precoMin", "precoMax", "ivHpMin", "ivHpMax", "ivAtkMin", "ivAtkMax", "ivDefMin", "ivDefMax", "ivSpAtkMin", "ivSpAtkMax",
        "ivSpDefMin", "ivSpDefMax", "ivSpdMin", "ivSpdMax",
    };

    public async Task<(string? Json, string? Erro)> ListarMercadoAsync(int pagina, string busca, bool soGemas, bool soShiny = false, string? filtrosJson = null)
    {
        var core = _core;
        if (core is null && _eco is null) return (null, "A página do jogo desta conta não está aberta.");
        await _mercadoLock.WaitAsync();
        try
        {
            var obj = new System.Text.Json.Nodes.JsonObject
            {
                ["t"] = "market.listar", ["tipo"] = "pokemon", ["moeda"] = soGemas ? "orb" : "gold", ["busca"] = (busca ?? "").Trim(),
                ["ordem"] = "recentes", ["criterios"] = new System.Text.Json.Nodes.JsonArray(), ["elementos"] = new System.Text.Json.Nodes.JsonArray(),
                ["tiposUnidos"] = true, ["categoria"] = "", ["soShiny"] = soShiny, ["soP5"] = false, ["soMega"] = false, ["soLendario"] = false,
                ["soTmElemental"] = false, ["soTmAoe"] = false, ["semOutland"] = false,
            };
            foreach (var k in FiltrosDoMercado.Where(k => k.EndsWith("Min") || k.EndsWith("Max"))) obj[k] = "";
            // Os filtros do RMT que a tela escolheu (só os campos conhecidos do pedido do jogo).
            if (!string.IsNullOrWhiteSpace(filtrosJson) && System.Text.Json.Nodes.JsonNode.Parse(filtrosJson) is System.Text.Json.Nodes.JsonObject f)
                foreach (var (k, v) in f.ToList())
                    if (FiltrosDoMercado.Contains(k)) obj[k] = v?.DeepClone();
            obj["pagina"] = Math.Max(0, pagina);
            obj["especieId"] = 0;
            // Modo leve: a mesma consulta pela conexão do app (sem página do jogo).
            if (core is null)
            {
                if (_eco is not { } eco) return (null, "A conta não está conectada.");
                var resp = await eco.ListarMercadoAsync(obj);
                return resp is null ? (null, "O mercado não respondeu a tempo (modo leve).") : (resp, null);
            }
            var pedido = obj.ToJsonString();
            var enviar = $$"""
                (() => {
                  const ws = window.__tiWs;
                  if (!ws || ws.readyState !== 1) return 'semws';
                  window.__tiMercadoResp = null; window.__tiMercadoEspera = true;
                  ws.send(JSON.stringify({{pedido}}));
                  return 'ok';
                })()
                """;
            var r = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(enviar));
            if (r == "semws") return (null, "A conexão do jogo nesta conta ainda não foi vista. Recarregue a conta (F5) e tente de novo.");
            var limite = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < limite)
            {
                await Task.Delay(200);
                var raw = await core.ExecuteScriptAsync("window.__tiMercadoResp");
                if (raw is null or "null") continue;
                var json = JsonSerializer.Deserialize<string>(raw);
                if (!string.IsNullOrEmpty(json)) return (json, null);
            }
            return (null, "O mercado não respondeu a tempo.");
        }
        catch (Exception ex) { return (null, ex.Message); }
        finally { _mercadoLock.Release(); }
    }

    /// <summary>Nick da conta logada na página do jogo (para puxar o Tracker no Mercado PvP).</summary>
    public async Task<string?> LerNickAsync()
    {
        if (_core is not { } core) return null;
        try { return JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("(()=>{try{return JSON.parse(localStorage.getItem('sessao')||'{}').nick||null}catch{return null}})()")); }
        catch { return null; }
    }

    /// <summary>Abre o anúncio na tela de Mercado do próprio jogo (o mesmo que clicar num link de anúncio no chat). Não compra.</summary>
    public async Task<string?> AbrirAnuncioAsync(long id)
    {
        if (_core is not { } core) return "A página do jogo desta conta não está aberta.";
        var r = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync($$"""
            (() => {
              const lista = document.querySelector('#chat-msgs');
              if (!lista) return 'semchat';
              const b = document.createElement('button');
              b.type = 'button'; b.className = 'm-anuncio-link'; b.dataset.anuncio = '{{id}}'; b.style.display = 'none';
              lista.appendChild(b); b.click(); b.remove();
              return 'ok';
            })()
            """));
        return r == "ok" ? null : "O jogo desta conta ainda não carregou o chat. Espere a página abrir por completo.";
    }
}
