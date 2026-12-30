using System.Text.Json;

namespace ThoseIdles.Services;

/// <summary>
/// A conta no ranking MENSAL do PvP (o da premiação do 1º ao 2000º), como o jogo mostra em PvP → Mês.
/// <see cref="Vaga"/> é a colocação que vale prêmio; null = fora dela, e <see cref="Motivo"/> diz por quê.
/// </summary>
public sealed record PvpMensal(string Mes, long Pontos, int? Vaga, int Validas, int PartidasMin, string? Motivo, long Premio)
{
    /// <summary>Lê a resposta "pvpMensal" do servidor. null se veio sem dados.</summary>
    public static PvpMensal? Ler(JsonElement r)
    {
        if (r.TryGetProperty("erro", out var erro) && erro.ValueKind is not (JsonValueKind.Null or JsonValueKind.False)) return null;
        if (!r.TryGetProperty("mes", out var mes) || mes.ValueKind != JsonValueKind.String) return null;
        static long N(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (long)v.GetDouble() : 0;
        var eu = r.TryGetProperty("eu", out var e) ? e : default;
        var vaga = (int)N(eu, "vaga");
        var motivo = eu.ValueKind == JsonValueKind.Object && eu.TryGetProperty("motivo", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
        long premio = 0;
        if (vaga > 0 && r.TryGetProperty("faixas", out var fs) && fs.ValueKind == JsonValueKind.Array)
            foreach (var f in fs.EnumerateArray())
                if (vaga >= N(f, "de") && vaga <= N(f, "ate")) premio = N(f, "porPosicao");
        var min = (int)N(r, "partidasMin");
        return new PvpMensal(mes.GetString()!, N(eu, "pontos"), vaga > 0 ? vaga : null, (int)N(eu, "validas"), min > 0 ? min : 10, motivo, premio);
    }
}

public sealed partial class BrowserSession
{
    private static readonly TimeSpan PvpValidade = TimeSpan.FromMinutes(10), PvpEsperaResposta = TimeSpan.FromMinutes(2);
    private DateTime _pvpPedidoEm, _pvpRecebidoEm;

    /// <summary>A última colocação mensal que o jogo mandou (null = ainda não veio).</summary>
    public PvpMensal? PvpMes { get; private set; }

    private void ReceberPvpMensal(JsonElement root)
    {
        if (PvpMensal.Ler(root) is not { } p) return;
        PvpMes = p;
        _pvpRecebidoEm = DateTime.UtcNow;
    }

    /// <summary>
    /// Pede o ranking mensal ao jogo (a mesma consulta da tela PvP → Mês), no máximo a cada 10 min. Só leitura:
    /// não entra em fila nem mexe no time.
    /// </summary>
    public async Task AtualizarPvpMensalAsync()
    {
        var agora = DateTime.UtcNow;
        if (!IsRunning || !Game.Recebeu || VerificacaoPendente) return;
        if (agora - _pvpRecebidoEm < PvpValidade || agora - _pvpPedidoEm < PvpEsperaResposta) return;
        _pvpPedidoEm = agora;
        if (_eco is { } eco) await eco.EnviarAsync(new { t = "pvp.mensal", pagina = 0 });
        else if (_core is { } core) await core.ExecuteScriptAsync("window.__tiRelayPvp && window.__tiRelayPvp()");
    }
}
