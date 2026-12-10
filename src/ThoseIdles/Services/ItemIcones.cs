using System.Net.Http;
using System.Text.Json;

namespace ThoseIdles.Services;

/// <summary>
/// Os ícones dos itens, do próprio catálogo do jogo (assets/items.json + assets/items-icons.json), baixado uma vez por sessão.
/// Os drops especiais (fragmentos, Boss Token) têm ícone fixo, como no jogo.
/// </summary>
public static class ItemIcones
{
    private const string Base = "https://pokeidle.io/";
    private static Dictionary<string, string>? _porNome;
    private static Dictionary<int, string>? _porId;
    private static Task? _carregando;

    /// <summary>Ícones fixos dos drops especiais (não estão no items-icons.json; o jogo usa estes).</summary>
    private static readonly Dictionary<int, string> Fixos = new()
    {
        [70000] = Base + "img/itens/boss-token.png",
        [70011] = Base + "img/itens/fragmento-chave.png",
        [70012] = Base + "img/itens/fragmento-shiny-stone.png",
        [70013] = Base + "img/itens/fragmento-bicicleta.png",
        [70014] = Base + "img/itens/fragmento-mega.png",
        [70015] = Base + "img/itens/fragmento-mega-shiny.png",
        [70017] = Base + "img/itens/fragmento-ovo-shiny.png",
    };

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
        if (id != 0 && Fixos.TryGetValue(id, out var f)) return f;
        if (_porNome is null) { _ = CarregarAsync(); return null; }
        if (_porNome.TryGetValue(nome, out var u)) return u;
        return id != 0 && _porId!.TryGetValue(id, out var v) ? v : null;
    }
}
