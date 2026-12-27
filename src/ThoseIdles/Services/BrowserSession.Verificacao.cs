namespace ThoseIdles.Services;

/// <summary>
/// Verificação de humano do jogo ("captcha.pedir"): enquanto a pessoa não responde, o servidor suspende as ações da conta.
/// O app NÃO responde ao desafio: para as automações, abre a página do jogo (o modo econômico não tem como mostrá-lo) e avisa.
/// </summary>
public sealed partial class BrowserSession
{
    private DateTime _verificacaoDesde;
    private bool _verificacaoVista;

    /// <summary>O jogo está esperando a pessoa responder a verificação nesta conta.</summary>
    public bool VerificacaoPendente { get; private set; }

    private void MarcarVerificacao(bool vista)
    {
        _verificacaoVista |= vista;
        if (VerificacaoPendente) return;
        VerificacaoPendente = true;
        _verificacaoDesde = DateTime.UtcNow;
        if (TopCatchLigado) AlternarTopCatch();
        LoggingService.Log.Warn($"[conta{Slot}] Verificação de humano pendente: automações desta conta paradas até você responder no jogo.");
        OnPropertyChanged(nameof(VerificacaoPendente));
    }

    private void OnVerificacaoPedida(object? sender, EventArgs e) => _dispatcher.BeginInvoke(async () =>
    {
        if (sender != _eco) return;
        MarcarVerificacao(vista: false);
        try { await ExitEconomyAsync(); }
        catch (Exception ex) { LoggingService.Log.Error($"[conta{Slot}] Não foi possível abrir o jogo para a verificação", ex); }
    });

    /// <summary>Olha na página do jogo se a janela da verificação está aberta. Só lê; nunca clica nela.</summary>
    public async Task AtualizarVerificacaoAsync()
    {
        if (_core is not { } core) return;
        bool aberta;
        try { aberta = await core.ExecuteScriptAsync("!!document.querySelector('#desafio-humano')") == "true"; }
        catch { return; }
        if (aberta) { MarcarVerificacao(vista: true); return; }
        // Fechou depois de vista = respondida. Se a página nunca a mostrou, espera 5 min com o jogo conectado.
        if (!VerificacaoPendente || Status != SessionStatus.Connected) return;
        if (!_verificacaoVista && DateTime.UtcNow - _verificacaoDesde < TimeSpan.FromMinutes(5)) return;
        VerificacaoPendente = _verificacaoVista = false;
        LoggingService.Log.Info($"[conta{Slot}] Verificação de humano concluída.");
        OnPropertyChanged(nameof(VerificacaoPendente));
    }
}
