using System.Windows.Input;
using System.Windows.Threading;
using ThoseIdles.Mvvm;

namespace ThoseIdles.ViewModels;

/// <summary>
/// A interface nova: uma conta grande por vez, as pílulas das contas embaixo e a "ilha" no topo (o resumo da conta à
/// vista e os avisos curtos, que somem sozinhos). Aqui ficam a troca de conta (clique, Ctrl+1..4, Ctrl+Tab, roda do
/// mouse na ilha), os avisos da ilha e o relógio de 5 s que atualiza os números das pílulas, da ilha e dos cartões.
/// </summary>
public sealed partial class MainViewModel
{
    private DispatcherTimer? _relogioIlha;
    private DispatcherTimer? _fimDoEvento;
    private string _eventoIlha = "";
    private bool _resumoCompacto = true;

    /// <summary>A conta à vista (a grande).</summary>
    public AccountViewModel FocusedAccount => Accounts[Math.Clamp(_focusedSlot, 1, Accounts.Count) - 1];

    /// <summary>As contas que o usuário escolheu usar, na ordem (as pílulas).</summary>
    public IReadOnlyList<AccountViewModel> ContasEmUso => Accounts.Where(a => a.Slot <= VisibleAccounts).ToList();

    /// <summary>Aviso curto na ilha (shiny, compra, erro…). Vazio = a ilha mostra a conta à vista.</summary>
    public string EventoIlha
    {
        get => _eventoIlha;
        private set { if (Set(ref _eventoIlha, value)) OnPropertyChanged(nameof(TemEventoIlha)); }
    }
    public bool TemEventoIlha => _eventoIlha.Length > 0;

    /// <summary>O último aviso inteiro (a ilha mostra encurtado; aberta, mostra este).</summary>
    public string UltimoAviso { get; private set; } = "";

    /// <summary>O Resumo em cartões pequenos (padrão). Falso = o Resumo detalhado de antes.</summary>
    public bool ResumoCompacto
    {
        get => _resumoCompacto;
        set { if (Set(ref _resumoCompacto, value)) OnPropertyChanged(nameof(MostrarResumoDetalhado)); }
    }
    /// <summary>O Painel = os cartões de todas as contas (substituiu a visão geral e o resumo detalhado).</summary>
    public bool MostrarResumoDetalhado => IsSummaryMode;
    public bool MostrarResumoCompacto => false;

    /// <summary>Grade com todas as contas (falso = uma conta grande).</summary>
    public bool ModoGrade => !_isSoloMode;

    private void IniciarIlha()
    {
        ThoseIdles.Views.SessionLayoutPanel.Animar = !_settings.ReduzirAnimacoes;
        if (!_settings.InterfaceIlha)
        {
            // Primeira vez na interface nova: uma conta grande (as outras seguem rodando, ocultas).
            _settings.InterfaceIlha = true;
            _isSoloMode = true;
            _settings.SoloMode = true;
            if (_focusedSlot < 1 || _focusedSlot > VisibleAccounts) { _focusedSlot = 1; _settings.FocusedSlot = 1; }
            ApplyRoles();
            SaveSettingsSoon();
        }
        PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(FocusedIndex):
                    OnPropertyChanged(nameof(FocusedAccount));
                    foreach (var a in Accounts) a.AvisarAtiva();
                    break;
                case nameof(VisibleAccounts):
                    OnPropertyChanged(nameof(ContasEmUso));
                    OnPropertyChanged(nameof(PodeAdicionarConta));
                    break;
                case nameof(IsSummaryMode):
                case nameof(ResumoCompacto):
                    OnPropertyChanged(nameof(MostrarResumoCompacto));
                    OnPropertyChanged(nameof(MostrarResumoDetalhado));
                    if (MostrarResumoCompacto) AtualizarPainel();
                    if (MostrarResumoDetalhado) AtualizarNumerosDasContas();
                    OnPropertyChanged(nameof(TelaContas));
                    break;
                case nameof(ShowSettings):
                    OnPropertyChanged(nameof(TelaContas));
                    break;
                case nameof(IsSoloMode):
                    OnPropertyChanged(nameof(ModoGrade));
                    break;
            }
        };
        if (System.Windows.Application.Current is null) return; // testes sem UI
        _relogioIlha = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _relogioIlha.Tick += (_, _) => AtualizarNumerosDasContas();
        _relogioIlha.Start();
        AtualizarNumerosDasContas();
    }

    private void AtualizarNumerosDasContas()
    {
        foreach (var a in Accounts)
        {
            try
            {
                if (a.AtualizarNumeros() is { } evento) MostrarNaIlha(evento);
            }
            catch (Exception ex) { Services.LoggingService.Log.Info($"Números da conta {a.Slot}: {ex.Message}"); }
        }
        // Cartões do -RAM (tela de cartões ou conta no -RAM): tudo da sessão, a cada 1 s.
        if (MostrarResumoDetalhado || Accounts.Any(a => a.MostrarCartaoLeve))
        {
            try
            {
                // O resumo completo (saldo, bolas, bônus, metas, avisos) a cada 3 s; os números do cartão a cada 1 s.
                if (_snapCartoes is null || _tickPainel % 3 == 0)
                    _snapCartoes = Services.SummaryBuilder.Build(Accounts.Select(a => a.Session), Services.DailyTotals.Instance, VisibleAccounts);
                foreach (var a in ContasEmUso)
                    a.AtualizarDetalhes(_snapCartoes.Cartoes.FirstOrDefault(c => c.Slot == a.Slot), _snapCartoes.Alertas);
            }
            catch (Exception ex) { Services.LoggingService.Log.Info($"Cartões -RAM: {ex.Message}"); }
        }
        // O painel (gráficos, tabela, feed) segue a cada 5 s.
        if (++_tickPainel % 5 == 0 || _tickPainel == 1) AtualizarPainel();
    }
    private int _tickPainel;
    private Services.SummarySnapshot? _snapCartoes;

    /// <summary>Mostra um aviso na ilha por alguns segundos (mais tempo para texto longo).</summary>
    public void MostrarNaIlha(string texto)
    {
        UltimoAviso = texto;
        OnPropertyChanged(nameof(UltimoAviso));
        var curto = texto.ReplaceLineEndings(" ");
        EventoIlha = curto.Length > 90 ? curto[..88] + "…" : curto;
        if (System.Windows.Application.Current is null) return;
        _fimDoEvento ??= new DispatcherTimer(DispatcherPriority.Background);
        _fimDoEvento.Stop();
        _fimDoEvento.Interval = TimeSpan.FromSeconds(Math.Clamp(3 + curto.Length / 15.0, 4, 9));
        _fimDoEvento.Tick -= FimDoEvento;
        _fimDoEvento.Tick += FimDoEvento;
        _fimDoEvento.Start();
    }

    private void FimDoEvento(object? sender, EventArgs e)
    {
        _fimDoEvento?.Stop();
        EventoIlha = "";
    }

    public ICommand DispensarEventoCommand => _dispensarEvento ??= new RelayCommand(() => { _fimDoEvento?.Stop(); EventoIlha = ""; Notice = ""; });
    private ICommand? _dispensarEvento;

    /// <summary>Mostra a conta grande (parâmetro: número da conta). Na grade, volta para a conta grande.</summary>
    public ICommand MostrarContaCommand => _mostrarConta ??= new RelayCommand(p =>
    {
        if (p is AccountViewModel conta) p = conta.Slot;
        if (p is null || !int.TryParse(p.ToString(), out var slot)) return;
        MostrarConta(slot);
    });
    private ICommand? _mostrarConta;

    public void MostrarConta(int slot)
    {
        if (slot < 1 || slot > Math.Min(Accounts.Count, VisibleAccounts)) return;
        if (IsSummaryMode) IsSummaryMode = false;
        if (ShowSettings) ShowSettings = false;
        ShowSoloCommand.Execute(slot);
        var a = Accounts[slot - 1];
        if (!a.IsRunning) a.ToggleOpenCommand.Execute(null);
        else if (a.Session.IsEconomy && !a.JogarLeve) _ = a.Session.ExitEconomyAsync();
    }

    /// <summary>Próxima / anterior conta em uso (Ctrl+Tab, Ctrl+Shift+Tab, roda do mouse na ilha).</summary>
    public void TrocarConta(int passo)
    {
        var n = Math.Min(Accounts.Count, VisibleAccounts);
        if (n <= 1) return;
        var atual = Math.Clamp(_focusedSlot, 1, n);
        var prox = ((atual - 1 + passo) % n + n) % n + 1;
        if (IsSummaryMode) IsSummaryMode = false;
        ShowSoloCommand.Execute(prox);
    }

    public ICommand ProximaContaCommand => _proxima ??= new RelayCommand(() => TrocarConta(1));
    private ICommand? _proxima;
    public ICommand ContaAnteriorCommand => _anterior ??= new RelayCommand(() => TrocarConta(-1));
    private ICommand? _anterior;

    /// <summary>Alterna entre a conta grande e a grade com todas (Ctrl+G).</summary>
    public ICommand AlternarGradeCommand => _alternarGrade ??= new RelayCommand(() =>
    {
        if (IsSummaryMode) IsSummaryMode = false;
        if (_isSoloMode) { IsFocusMode = false; IsSoloMode = false; }
        else IsSoloMode = true;
    });
    private ICommand? _alternarGrade;

    /// <summary>Modo -RAM: todas as contas abertas no modo leve e os cartões pequenos na tela. De novo: volta aos jogos.</summary>
    public ICommand ModoRamCommand => _modoRam ??= new AsyncCommand(async () =>
    {
        ResumoCompacto = false; // a tela de cartões do -RAM (substitui o resumo detalhado)
        if (ShowSettings) ShowSettings = false;
        await EconomySummaryAsync();
    });
    private ICommand? _modoRam;

    /// <summary>Barra lateral → Modo -RAM: liga o -RAM (se ainda não está) e mostra os cartões. Não desliga (isso é no botão da tela).</summary>
    public ICommand IrParaModoRamCommand => _irModoRam ??= new AsyncCommand(async () =>
    {
        if (ShowSettings) ShowSettings = false;
        ResumoCompacto = false;
        if (EconomySummaryActive) IsSummaryMode = true;
        else await EconomySummaryAsync();
    });
    private ICommand? _irModoRam;

    /// <summary>Os cartões pequenos sem mexer no modo das contas.</summary>
    public ICommand VerCartoesCommand => _verCartoes ??= new RelayCommand(() =>
    {
        if (ShowSettings) ShowSettings = false;
        if (IsSummaryMode && _resumoCompacto) { IsSummaryMode = false; return; }
        ResumoCompacto = true;
        IsSummaryMode = true;
    });
    private ICommand? _verCartoes;

    /// <summary>Barra lateral: true = mostra a conta (grade ou grande), sem painel nem configurações.</summary>
    public bool TelaContas => !IsSummaryMode && !ShowSettings;

    /// <summary>Barra lateral aberta (ícones + nomes) ou fina (só ícones). Guardado.</summary>
    public bool MenuLateralAberto
    {
        get => _settings.MenuLateralAberto;
        set { if (_settings.MenuLateralAberto == value) return; _settings.MenuLateralAberto = value; OnPropertyChanged(); SaveSettingsSoon(); }
    }
    public ICommand AlternarMenuLateralCommand => _alternarMenu ??= new RelayCommand(() => MenuLateralAberto = !MenuLateralAberto);
    private ICommand? _alternarMenu;

    /// <summary>Barra lateral → Painel (sempre mostra; não alterna).</summary>
    /// Todas as contas abertas vão para o modo leve (os números da sessão continuam: o contador é o mesmo nos dois modos).
    public ICommand IrParaPainelCommand => _irPainel ??= new RelayCommand(async () =>
    {
        if (ShowSettings) ShowSettings = false;
        ResumoCompacto = true;
        IsSummaryMode = true;
        foreach (var a in Accounts.Where(a => a.Slot <= VisibleAccounts && a.Session.IsRunning && !a.Session.IsEconomy).ToList())
        {
            var problema = await a.Session.EnterEconomyAsync();
            if (problema is not null) Notice = $"{a.DisplayName}: {problema}";
        }
    });
    private ICommand? _irPainel;

    /// <summary>Painel → "Resetar sessão": zera os números da sessão de todas as contas (o total do dia fica).</summary>
    public ICommand ResetarSessaoCommand => _resetarSessao ??= new RelayCommand(() =>
    {
        var r = System.Windows.MessageBox.Show(
            "Zerar os números da sessão de todas as contas?\n\nOuro, XP, abates, vendas, drops da sessão e taxas por hora recomeçam do zero. " +
            "Os drops da Outland guardados e o total do dia não mudam.",
            "Resetar sessão", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
        if (r != System.Windows.MessageBoxResult.Yes) return;
        foreach (var a in Accounts) a.Session.ResetarSessao();
        _snapCartoes = null;
        AtualizarNumerosDasContas();
        Notice = "Sessão zerada: os números recomeçam agora.";
    });
    private ICommand? _resetarSessao;

    /// <summary>Barra lateral → Contas (volta às contas no layout atual).</summary>
    public ICommand IrParaContasCommand => _irContas ??= new RelayCommand(() =>
    {
        if (ShowSettings) ShowSettings = false;
        if (IsSummaryMode) IsSummaryMode = false;
    });
    private ICommand? _irContas;

    /// <summary>O "+" da doca: usa mais uma conta (até 4); a nova abre e fica à vista.</summary>
    public ICommand AdicionarContaCommand => _adicionarConta ??= new RelayCommand(() =>
    {
        if (VisibleAccounts >= Services.AppSettings.AccountCount) return;
        VisibleAccounts++;
        MostrarConta(VisibleAccounts);
    });
    private ICommand? _adicionarConta;
    public bool PodeAdicionarConta => VisibleAccounts < Services.AppSettings.AccountCount;

    /// <summary>O Resumo detalhado de antes (gráficos, drops, capturas, Outland).</summary>
    public ICommand ResumoDetalhadoCommand => _resumoDetalhado ??= new RelayCommand(() =>
    {
        if (ShowSettings) ShowSettings = false;
        ResumoCompacto = false;
        IsSummaryMode = true;
    });
    private ICommand? _resumoDetalhado;
}
