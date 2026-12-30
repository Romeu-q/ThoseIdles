using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ThoseIdles.Services;

/// <summary>
/// Os números da conta para o RESUMO de todas as contas, nos dois modos:
///  · modo econômico: vêm do cliente leve (<see cref="EconomyClient"/>), que já lê tudo do servidor;
///  · com a página do jogo aberta: um script na página repassa ao app só as mensagens "welcome",
///    "estado" e "batalha" que o servidor já manda para ela (nada é enviado ao servidor), e o app as lê
///    com a MESMA lógica do modo econômico.
/// </summary>
public sealed partial class BrowserSession
{
    // UM contador de sessão por conta, nos dois modos: trocar entre o jogo aberto e o modo leve NÃO zera os números.
    // Só "Resetar sessão" (ResetarSessao) começa outro.
    private EconomySessionStats _pageStats = new();
    private readonly AccountGameState _pageGame = new();
    private bool _resumoLigado;
    private EconomySessionStats? _statsLigadas;

    /// <summary>As estatísticas da sessão da conta (as mesmas no modo leve e com a página do jogo aberta).</summary>
    public EconomySessionStats Stats => _pageStats;

    /// <summary>Liga o contador da sessão (total do dia, drops da Outland, vendas) uma vez por contador.</summary>
    private void LigarStats()
    {
        if (ReferenceEquals(_statsLigadas, _pageStats)) return;
        _statsLigadas = _pageStats;
        LigarTotalDoDia(_pageStats);
        LigarVendas(_pageGame, _pageStats);
        if (_eco is { } eco) LigarVendas(eco.Game, _pageStats);
    }

    /// <summary>Começa uma sessão nova (zera ouro, XP, abates, drops da sessão, vendas e taxas). Não mexe no total do dia.</summary>
    public void ResetarSessao()
    {
        _pageStats = new EconomySessionStats();
        if (_eco is { } eco) eco.Stats = _pageStats;
        LigarStats();
    }

    /// <summary>O estado da conta (nível, moedas, hunt, time…).</summary>
    public AccountGameState Game => _eco?.Game ?? _pageGame;

    private void LigarTotalDoDia(EconomySessionStats stats)
    {
        stats.Somou += soma => DailyTotals.Instance.Somar(Slot, soma);
        // Os drops da OUTLAND: a hunt de agora (do estado da conta, no modo em que ela estiver) diz se é de lá.
        stats.EmOutland = () => Game.HuntAtual is { Outland: true };
        stats.AoDropOutland = (nome, qtd, raro) => DropsOutlandSalvos.Instance.Somar(Slot, nome, qtd, raro);
    }

    /// <summary>Liga as vendas medidas no ouro da conta às estatísticas da sessão.</summary>
    private static void LigarVendas(AccountGameState game, EconomySessionStats stats) => game.AoVender = stats.SomarVenda;

    private static readonly Lazy<string> ContaRelayScript = new(() => ReadResource("ContaRelay.js"));

    private async Task EnableResumoRelayAsync(CoreWebView2 core)
    {
        if (ContaRelayScript.Value is not { Length: > 0 } script) return;
        if (!_resumoLigado) { _resumoLigado = true; LigarStats(); }
        await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
    }

    /// <summary>Uma mensagem do servidor repassada pela página ("welcome", "estado" ou "batalha").</summary>
    internal void FeedPageMessage(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out var tv)) return;
            switch (tv.GetString())
            {
                case "welcome":
                    _pageStats.LerWelcome(root);
                    _pageGame.Apply(root);
                    _ = SpeciesCatalog.EnsureLoadedAsync(); // para a nota das capturas
                    break;
                case "estado":
                    _pageStats.LerEstado(root);
                    _pageStats.LerBolas(root);
                    _pageGame.Apply(root);
                    break;
                case "pvpMensal":
                    ReceberPvpMensal(root);
                    break;
                case "batalha":
                    _pageStats.Somar(root);
                    _pageGame.Evento(root);
                    break;
            }
        }
        catch { }
    }
}
