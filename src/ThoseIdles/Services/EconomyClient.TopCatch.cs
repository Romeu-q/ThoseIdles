using System.Text.Json;

namespace ThoseIdles.Services;

/// <summary>
/// O que o bot do Top Catch precisa no modo econômico (sem a página do jogo): as espécies de cada hunt (do
/// "welcome"), a lista da semana ("topCatch") e os Pokémon caídos no campo. O campo só vem quando o bot pede
/// ("cliente.economia" com ativo = false, como a página faz com a tela ligada); ao desligar, volta ao normal.
/// </summary>
public sealed partial class EconomyClient
{
    public sealed record HuntEspecies(string Slug, string Nome, int Nivel, string Regiao, int[] Especies);
    public sealed record SemanaTopCatch(string Semana, HashSet<string> Chaves, bool Parcial, DateTime Em);
    public sealed record Caido(object Slot, string Nome);

    private sealed class Mob { public object Slot = 0; public string? Nome; public bool Morto; public DateTime Expira; }

    private readonly object _mobsLock = new();
    private readonly Dictionary<string, Mob> _mobs = new();
    private List<HuntEspecies> _huntsEsp = new();

    /// <summary>O bot pediu o campo ao servidor.</summary>
    public bool QuerCampo { get; private set; }
    public IReadOnlyList<HuntEspecies> HuntsEspecies => _huntsEsp;
    public SemanaTopCatch? TopCatch { get; private set; }

    /// <summary>Liga/desliga o envio do campo pelo servidor (vale também depois de reconectar).</summary>
    public async Task DefinirCampoAsync(bool ligar)
    {
        QuerCampo = ligar;
        lock (_mobsLock) _mobs.Clear();
        await EnviarAsync(new { t = "cliente.economia", ativo = !ligar });
    }

    /// <summary>Os caídos que ainda dá para capturar (com nome conhecido).</summary>
    public List<Caido> Caidos()
    {
        var agora = DateTime.UtcNow;
        lock (_mobsLock)
            return _mobs.Values.Where(m => m.Morto && m.Nome is not null && m.Expira > agora)
                .Select(m => new Caido(m.Slot, m.Nome!)).ToList();
    }

    private void LerHuntsTopCatch(JsonElement root)
    {
        if (!root.TryGetProperty("hunts", out var hs) || hs.ValueKind != JsonValueKind.Array) return;
        var lista = new List<HuntEspecies>();
        foreach (var h in hs.EnumerateArray())
        {
            if (h.ValueKind != JsonValueKind.Object) continue;
            var slug = Texto(h, "slug");
            if (string.IsNullOrEmpty(slug)) continue;
            var area = Texto(h, "area") ?? "";
            var regiao = Texto(h, "regiao") ?? Texto(h, "region") ?? area;
            // Outland não conta no Top Catch semanal.
            if (string.Equals(area, "outland", StringComparison.OrdinalIgnoreCase)
                || string.Equals(regiao, "outland", StringComparison.OrdinalIgnoreCase))
                continue;
            var esp = new List<int>();
            if (h.TryGetProperty("especies", out var es) && es.ValueKind == JsonValueKind.Array)
                foreach (var e in es.EnumerateArray())
                    if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("pokeId", out var pid) && pid.ValueKind == JsonValueKind.Number && pid.GetDouble() > 0)
                    {
                        var id = (int)pid.GetDouble();
                        if ((id >= 2001 && id < 2059) || (id >= 10501 && id < 10548)) continue; // espécie exclusiva da Outland
                        esp.Add(id);
                    }
            if (esp.Count == 0) continue;
            var nivel = h.TryGetProperty("nivel", out var nv) && nv.ValueKind == JsonValueKind.Number ? (int)nv.GetDouble()
                      : h.TryGetProperty("level", out var lv) && lv.ValueKind == JsonValueKind.Number ? (int)lv.GetDouble() : 0;
            lista.Add(new HuntEspecies(slug, Texto(h, "nome") ?? Texto(h, "name") ?? slug, nivel, regiao, esp.ToArray()));
        }
        if (lista.Count > 0) _huntsEsp = lista;
    }

    private void LerTopCatch(JsonElement m)
    {
        var chaves = new HashSet<string>();
        if (m.TryGetProperty("e", out var e) && e.ValueKind == JsonValueKind.Array)
            foreach (var x in e.EnumerateArray())
            {
                var k = x.ValueKind == JsonValueKind.Array && x.GetArrayLength() > 0 ? x[0] : x;
                chaves.Add(k.ValueKind == JsonValueKind.String ? k.GetString()! : k.GetRawText());
            }
        var semana = m.TryGetProperty("s", out var s) ? (s.ValueKind == JsonValueKind.String ? s.GetString()! : s.GetRawText()) : "";
        var parcial = m.TryGetProperty("parcial", out var p) && p.ValueKind == JsonValueKind.True;
        TopCatch = new SemanaTopCatch(semana, chaves, parcial, DateTime.UtcNow);
    }

    private void LerCampo(JsonElement m, bool inicio)
    {
        var agora = DateTime.UtcNow;
        lock (_mobsLock)
        {
            if (inicio) _mobs.Clear();
            if (m.TryGetProperty("mobs", out var mobs) && mobs.ValueKind == JsonValueKind.Array)
                foreach (var b in mobs.EnumerateArray())
                {
                    if (b.ValueKind != JsonValueKind.Object || !b.TryGetProperty("s", out var s)) continue;
                    var chave = s.GetRawText();
                    if (!_mobs.TryGetValue(chave, out var mob))
                        _mobs[chave] = mob = new Mob { Slot = s.ValueKind == JsonValueKind.Number ? s.GetDouble() % 1 == 0 ? (object)(long)s.GetDouble() : s.GetDouble() : s.GetString() ?? chave };
                    if (Texto(b, "n") is { } n) mob.Nome = n;
                    if (b.TryGetProperty("x", out var x)) mob.Morto = x.ValueKind is not (JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined) && !(x.ValueKind == JsonValueKind.Number && x.GetDouble() == 0);
                    if (b.TryGetProperty("xr", out var xr) && xr.ValueKind == JsonValueKind.Number) mob.Expira = agora.AddMilliseconds(xr.GetDouble());
                    if (b.TryGetProperty("ch", out var ch) && ch.ValueKind == JsonValueKind.True) mob.Nome = null; // chefe da Torre: não é caído
                }
            if (m.TryGetProperty("fora", out var fora) && fora.ValueKind == JsonValueKind.Array)
                foreach (var f in fora.EnumerateArray()) _mobs.Remove(f.GetRawText());
        }
    }

    private static string? Texto(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
