using System.Net.Http;
using System.Text.Json;

namespace ThoseIdles.Services;

/// <summary>
/// Os ícones dos itens, do próprio catálogo do jogo (assets/items.json + assets/items-icons.json), baixado uma vez por sessão.
/// Também diz quais drops são os raros da Outland (chance baixa no loot: pedras de evolução, Old Amber, Ski Poles…).
/// </summary>
public static class ItemIcones
{
    private const string Base = "https://pokeidle.io/";
    private static Dictionary<string, string>? _porNome;
    private static Dictionary<int, string>? _porId;
    private static Task? _carregando;

    /// <summary>Drops raros da Outland (chance &lt; ~2,6% no loot das espécies da Outland, catálogo de dez/2026).</summary>
    private static readonly HashSet<string> RarosOutland = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ancient Stone", "Metal Stone", "Old Amber", "Darkness Stone", "Rock Stone", "Cocoon Stone", "Ski Poles", "Feather Stone",
        "Fire Stone", "Venom Stone", "Ice Stone", "Heart Stone", "Goggles", "Snow Skis", "Enigma Stone", "Punch Stone",
        "Scizor Claw", "Corrupted Scizor Claw", "Leaf Stone", "Water Stone", "Thunder Stone", "Earth Stone", "Crystal Stone",
    };

    public static bool EhRaroDaOutland(string? nome) => nome is not null && RarosOutland.Contains(nome);

    /// <summary>Começa a baixar o catálogo (sem esperar). Chame cedo; <see cref="Url"/> devolve null até chegar.</summary>
    public static Task CarregarAsync() => _carregando ??= Task.Run(async () =>
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ThoseIdles");
            using var itens = JsonDocument.Parse(await http.GetStringAsync(Base + "assets/items.json"));
            using var icones = JsonDocument.Parse(await http.GetStringAsync(Base + "assets/items-icons.json"));
            var porId = new Dictionary<int, string>();
            foreach (var p in icones.RootElement.EnumerateObject())
                if (int.TryParse(p.Name, out var id) && p.Value.GetString() is { Length: > 0 } rel)
                    porId[id] = rel.StartsWith('/') ? Base.TrimEnd('/') + rel : Base + "assets/" + rel;
            var porNome = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in itens.RootElement.GetProperty("items").EnumerateArray())
                if (it.TryGetProperty("id", out var i) && i.TryGetInt32(out var id) && it.TryGetProperty("name", out var n) && n.GetString() is { } nome && porId.TryGetValue(id, out var url))
                    porNome.TryAdd(nome, url);
            _porId = porId; _porNome = porNome;
            LoggingService.Log.Info($"Ícones de itens: {porNome.Count} itens do catálogo do jogo.");
        }
        catch (Exception ex)
        {
            LoggingService.Log.Info($"Ícones de itens indisponíveis: {ex.Message}");
            _carregando = null; // tenta de novo na próxima
        }
    });

    public static string? Url(string nome, int id = 0)
    {
        if (_porNome is null) { _ = CarregarAsync(); return null; }
        if (_porNome.TryGetValue(nome, out var u)) return u;
        return id != 0 && _porId!.TryGetValue(id, out var v) ? v : null;
    }
}
