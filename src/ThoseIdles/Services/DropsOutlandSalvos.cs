using System.Text.Json;

namespace ThoseIdles.Services;

/// <summary>
/// Os drops da OUTLAND de cada conta, somados entre as sessões (sobrevivem a fechar e abrir o app) até o usuário zerar.
/// Grava a cada 30 s quando mudou e ao sair, em %LOCALAPPDATA%\ThoseIdles\drops-outland.json — só nome do item e quantidade.
/// </summary>
public sealed class DropsOutlandSalvos
{
    public sealed class Item { public long Qtd { get; set; } public bool Raro { get; set; } }
    private sealed class Arquivo
    {
        public DateTime Desde { get; set; } = DateTime.Now;
        public Dictionary<string, Dictionary<string, Item>> Contas { get; set; } = new();
    }

    public static DropsOutlandSalvos Instance { get; } = new();

    private readonly object _lock = new();
    private Arquivo _a = new();
    private bool _carregado, _sujo;
    private Timer? _timer;

    private static string Caminho => Path.Combine(AppPaths.Root, "drops-outland.json");

    private void Garantir()
    {
        if (_carregado) return;
        _carregado = true;
        try
        {
            if (File.Exists(Caminho) && JsonSerializer.Deserialize<Arquivo>(File.ReadAllText(Caminho)) is { } lido) _a = lido;
        }
        catch (Exception ex) { LoggingService.Log.Warn($"Drops da Outland ilegíveis ({ex.Message}); começando do zero."); }
    }

    public void Somar(int slot, string nome, long qtd, bool raro)
    {
        lock (_lock)
        {
            Garantir();
            var conta = _a.Contas.TryGetValue(slot.ToString(), out var c) ? c : _a.Contas[slot.ToString()] = new();
            var item = conta.TryGetValue(nome, out var i) ? i : conta[nome] = new Item();
            item.Qtd += qtd; item.Raro |= raro;
            _sujo = true;
            _timer ??= new Timer(_ => Gravar(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        }
    }

    /// <summary>Os drops guardados da conta: raros primeiro, depois do mais para o menos.</summary>
    public IReadOnlyList<(string Nome, long Qtd, bool Raro)> Da(int slot)
    {
        lock (_lock)
        {
            Garantir();
            if (!_a.Contas.TryGetValue(slot.ToString(), out var c)) return Array.Empty<(string, long, bool)>();
            return c.Where(kv => EconomySessionStats.EhDropDaOutland(kv.Key)) // só os exclusivos (limpa o que entrou antes do filtro)
                .Select(kv => (kv.Key, kv.Value.Qtd, kv.Value.Raro))
                .OrderByDescending(x => x.Raro).ThenByDescending(x => x.Qtd).ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    public DateTime Desde { get { lock (_lock) { Garantir(); return _a.Desde; } } }

    /// <summary>Zera os drops guardados de uma conta.</summary>
    public void Zerar(int slot)
    {
        lock (_lock) { Garantir(); if (_a.Contas.Remove(slot.ToString())) _sujo = true; }
        Gravar();
    }

    public void Gravar()
    {
        string json;
        lock (_lock)
        {
            if (!_sujo) return;
            _sujo = false;
            json = JsonSerializer.Serialize(_a);
        }
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            var tmp = Caminho + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, Caminho, true);
        }
        catch (Exception ex) { LoggingService.Log.Warn($"Não deu para gravar os drops da Outland: {ex.Message}"); }
    }

    /// <summary>Só para o autoteste: recomeça do zero.</summary>
    internal void Reiniciar() { lock (_lock) { _a = new Arquivo(); _carregado = true; _sujo = false; } }
}
