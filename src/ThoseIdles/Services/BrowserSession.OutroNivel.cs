using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace ThoseIdles.Services;

/// <summary>
/// "Como ficaria no nível X": stats, HP de combate, Poder no PvE e no PvP com as fórmulas do próprio jogo
/// (shared/ginasios.mjs e o que ele importa). A página não pode avaliar esses módulos (CSP), então o app baixa
/// os .mjs, junta num script só e executa na página. Só calcula; não muda nada no pokémon.
/// </summary>
public sealed partial class BrowserSession
{
    private static readonly SemaphoreSlim NivelLock = new(1, 1);
    private static string? _nivelBundle;
    private static DateTime _nivelBundleEm;

    private static readonly Regex ImportRe = new(@"import\s*\{([^}]*)\}\s*from\s*'\./([\w-]+\.mjs)';?", RegexOptions.Compiled);
    private static readonly Regex ExportNomeRe = new(@"^export\s+(?:const|let|class|function\*?|async\s+function)\s+(\w+)", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex ExportRe = new(@"^export\s+", RegexOptions.Compiled | RegexOptions.Multiline);

    private static async Task<string> NivelBundleAsync()
    {
        await NivelLock.WaitAsync();
        try
        {
            if (_nivelBundle is not null && DateTime.UtcNow - _nivelBundleEm < TimeSpan.FromHours(1)) return _nivelBundle;
            var feitos = new Dictionary<string, string?>();
            var ordem = new List<string>();
            async Task Visitar(string nome)
            {
                if (feitos.ContainsKey(nome)) return;
                feitos[nome] = null;
                var src = await PrecHttp.GetStringAsync("https://pokeidle.io/shared/" + nome);
                var deps = new List<string>();
                src = ImportRe.Replace(src, m =>
                {
                    deps.Add(m.Groups[2].Value);
                    var partes = m.Groups[1].Value.Split(',').Select(p => Regex.Replace(p.Trim(), @"^(\w+)\s+as\s+(\w+)$", "$1: $2")).Where(p => p.Length > 0);
                    return $"const {{ {string.Join(", ", partes)} }} = __M[{JsonSerializer.Serialize(m.Groups[2].Value)}];";
                });
                var nomes = ExportNomeRe.Matches(src).Select(m => m.Groups[1].Value).ToList();
                src = ExportRe.Replace(src, " ");
                foreach (var d in deps) await Visitar(d);
                feitos[nome] = $"(() => {{\n{src}\n__M[{JsonSerializer.Serialize(nome)}] = {{ {string.Join(", ", nomes)} }};\n}})();\n";
                ordem.Add(nome);
            }
            await Visitar("ginasios.mjs");
            try { await Visitar("megas.mjs"); } catch { } // Megas não estão nos creatures*.json
            var sb = new StringBuilder("(() => { const __M = {};\n");
            foreach (var n in ordem) sb.Append(feitos[n]);
            sb.Append("window.__tiGin = __M['ginasios.mjs']; const esp = new Map();\n");
            foreach (var f in new[] { "creatures", "creatures-novos", "creatures-formas" })
            {
                string json;
                try { json = await PrecHttp.GetStringAsync($"https://pokeidle.io/assets/{f}.json"); using (JsonDocument.Parse(json)) { } }
                catch { continue; }
                sb.Append("{ const j = ").Append(json).Append("; for (const e of (Array.isArray(j) ? j : (j.creatures || Object.values(j)))) if (e && e.pokeId != null && !esp.has(e.pokeId)) esp.set(e.pokeId, e); }\n");
            }
            // Megas não estão nos creatures*.json: o próprio jogo as monta (bases, tipos e golpes da Mega).
            sb.Append("try { const MM = __M['megas.mjs']; if (MM && MM.criarEspeciesMega) for (const m of MM.criarEspeciesMega([...esp.values()])) if (!esp.has(m.pokeId)) esp.set(m.pokeId, m); } catch (err) { console.warn(err); }\n");
            sb.Append("window.__tiEsp = esp; window.__tiEspDe = (id) => esp.get(Number(id)) || null; return 'ok'; })()");
            _nivelBundleEm = DateTime.UtcNow;
            return _nivelBundle = sb.ToString();
        }
        finally { NivelLock.Release(); }
    }

    private async Task OutroNivelAsync(CoreWebView2 core, int id, JsonElement pk, int nivel)
    {
        string resp;
        try
        {
            if (await core.ExecuteScriptAsync("!!(window.__tiGin && window.__tiEspDe)") != "true")
                await core.ExecuteScriptAsync(await NivelBundleAsync());
            var pkJson = pk.GetRawText();
            resp = await core.ExecuteScriptAsync($$"""
                (() => { try {
                  const G = window.__tiGin, pk = {{pkJson}}, alvo = {{nivel}};
                  const e = window.__tiEspDe(pk.speciesId); if (!e) return { erro: 'espécie não encontrada' };
                  const um = (n) => { const p = { ...pk, level: n }, st = G.statsNoNivel(p, e, n);
                    return { nivel: n, st, hp: G.hpDeCombateGinasio(st.hp), pve: G.poderNoNivel(p, e, n), pvp: G.poderNoGinasio(p, e), nivelPvp: G.nivelNoGinasio(n) }; };
                  const atual = um(Number(pk.level)), novo = um(alvo);
                  // O HP de combate vem pronto do servidor (pk.maxHp, o que a ficha mostra); em outro nível
                  // ele escala com o status de HP, como faz a calculadora do jogo.
                  const mhp = Number(pk.maxHp);
                  if (mhp > 0 && atual.st && novo.st && atual.st.hp > 0) { atual.hp = mhp; novo.hp = Math.round(mhp * novo.st.hp / atual.st.hp); }
                  return { atual, novo };
                } catch (err) { return { erro: String(err && err.message || err).slice(0, 120) }; } })()
                """);
        }
        catch (Exception ex)
        {
            LoggingService.Log.Info($"[conta{Slot}] Outro nível: {ex.Message}");
            resp = JsonSerializer.Serialize(new { erro = "não consegui baixar as fórmulas do jogo" });
        }
        try { await core.ExecuteScriptAsync($"window.__tiPrecResp && window.__tiPrecResp({id}, {resp})"); } catch { }
    }
}
