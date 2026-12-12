using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;

namespace ThoseIdles.Services;

/// <summary>Rank PvP da temporada atual de um jogador, como o PokeIdle Tracker mostra.</summary>
public sealed record PvpRank(int Pontos, int Pico, int Vitorias, int Derrotas, int Sequencia, string Tier, string Rotulo, string? Divisao, int? Posicao)
{
    /// <summary>"Challenger", "Ouro II"... (o rótulo do Tracker com a primeira letra maiúscula e a divisão, se houver).</summary>
    public string Nome => (Rotulo.Length > 0 ? char.ToUpper(Rotulo[0]) + Rotulo[1..] : Tier) + (string.IsNullOrEmpty(Divisao) ? "" : " " + Divisao);
}

/// <summary>
/// Lê os pontos e o rank PvP de cada conta no Tracker público (pokeidle.io/tracker/api/jogador?nick=...), a mesma fonte
/// que o Mercado e o Montador já usam. Guarda por nick e só pergunta de novo depois de <see cref="Validade"/>, então o
/// Resumo pode pedir a cada segundo sem gerar tráfego.
/// </summary>
public static class PvpRankService
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan EsperaErro = TimeSpan.FromMinutes(2);
    private static readonly HttpClient Http = Criar();
    private static readonly ConcurrentDictionary<string, Entrada> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Text.RegularExpressions.Regex NickValido = new("^[A-Za-z0-9_]{3,20}$");

    private sealed class Entrada { public PvpRank? Rank; public bool SemRank; public DateTime Em; public bool Buscando; }

    private static HttpClient Criar()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("ThoseIdles");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return h;
    }

    /// <summary>O último rank conhecido (ou null) e se o Tracker disse que o jogador não tem partidas na temporada. Dispara
    /// a busca em segundo plano quando não há dado ou ele venceu.</summary>
    public static (PvpRank? Rank, bool SemRank) Obter(string? nick)
    {
        if (string.IsNullOrWhiteSpace(nick) || !NickValido.IsMatch(nick)) return (null, false);
        var e = Cache.GetOrAdd(nick, _ => new Entrada { Em = DateTime.MinValue });
        var venceu = DateTime.UtcNow - e.Em > (e.Rank is null && !e.SemRank ? EsperaErro : Validade);
        if (venceu && !e.Buscando) { e.Buscando = true; _ = Buscar(nick, e); }
        return (e.Rank, e.SemRank);
    }

    private static async Task Buscar(string nick, Entrada e)
    {
        try
        {
            using var resp = await Http.GetAsync("https://pokeidle.io/tracker/api/jogador?nick=" + Uri.EscapeDataString(nick));
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) { e.Rank = null; e.SemRank = true; return; }
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStreamAsync());
            if (!doc.RootElement.TryGetProperty("rank", out var r) || r.ValueKind != JsonValueKind.Object) { e.Rank = null; e.SemRank = true; return; }
            static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
            static string? S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int? pos = r.TryGetProperty("posicao", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : null;
            var div = r.TryGetProperty("divisao", out var d) ? d.ValueKind switch { JsonValueKind.String => d.GetString(), JsonValueKind.Number => d.GetRawText(), _ => null } : null;
            e.Rank = new PvpRank(I(r, "pontos"), I(r, "pico"), I(r, "vitorias"), I(r, "derrotas"), I(r, "sequencia"),
                S(r, "tierId") ?? "", S(r, "rotulo") ?? S(r, "tierId") ?? "", div, pos);
            e.SemRank = false;
        }
        catch (Exception ex)
        {
            LoggingService.Log.Warn($"Rank PvP de {nick}: o Tracker não respondeu ({ex.Message}).");
        }
        finally { e.Em = DateTime.UtcNow; e.Buscando = false; }
    }
}
