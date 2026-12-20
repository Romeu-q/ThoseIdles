using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using ThoseIdles.ViewModels;

namespace ThoseIdles.Views;

/// <summary>
/// A "Dynamic Island": pílula preta no topo, no centro. Fechada, mostra a conta à vista (● nick · Nv · XP/h) ou um aviso
/// curto, e a largura acompanha o conteúdo com uma animação de mola. Clicada, abre (Popup, que fica por cima do jogo)
/// com os números e as ações da conta. A roda do mouse em cima dela troca de conta.
/// </summary>
public partial class IlhaDinamica : UserControl
{
    private MainViewModel? _vm;
    private static readonly IEasingFunction Mola = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };

    public IlhaDinamica()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar();
        Conteudo.SizeChanged += (_, _) => AjustarLargura();
        Aberta.Closed += (_, _) => _fechouEm = DateTime.UtcNow;
        Loaded += (_, _) => AjustarLargura();
    }

    private static bool Animar => SessionLayoutPanel.Animar && SystemParameters.ClientAreaAnimation;

    private AccountViewModel? _conta;

    private void Ligar()
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVm;
        _vm = DataContext as MainViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnVm;
        LigarConta();
        TrocarCamada();
    }

    /// <summary>Acompanha a conta à vista: o texto dela muda a largura da pílula.</summary>
    private void LigarConta()
    {
        if (_conta is not null) _conta.PropertyChanged -= OnConta;
        _conta = _vm?.FocusedAccount;
        if (_conta is not null) _conta.PropertyChanged += OnConta;
        AjustarDepois();
    }

    private void OnConta(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AccountViewModel.LinhaCurta) or nameof(AccountViewModel.DisplayName) or nameof(AccountViewModel.HistoricoXp))
            AjustarDepois();
    }

    private void OnVm(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.TemEventoIlha) or nameof(MainViewModel.EventoIlha)) { if (e.PropertyName == nameof(MainViewModel.TemEventoIlha)) TrocarCamada(); AjustarDepois(); }
        if (e.PropertyName is nameof(MainViewModel.FocusedAccount)) { MaisPainel.Visibility = Visibility.Collapsed; LigarConta(); }
    }

    /// <summary>Mede depois que os bindings atualizaram o texto.</summary>
    private void AjustarDepois() => Dispatcher.BeginInvoke(AjustarLargura, System.Windows.Threading.DispatcherPriority.Loaded);

    /// <summary>Troca "conta" ↔ "aviso" com um fade cruzado.</summary>
    private void TrocarCamada()
    {
        var evento = _vm?.TemEventoIlha == true;
        var entra = evento ? (FrameworkElement)Evento : Normal;
        var sai = evento ? (FrameworkElement)Normal : Evento;
        sai.Visibility = Visibility.Collapsed;
        entra.Visibility = Visibility.Visible;
        AjustarDepois();
        if (Animar) entra.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        if (evento && Animar)
        {
            // Um "pulo" pequeno para chamar a atenção.
            var t = new System.Windows.Media.ScaleTransform(1, 1);
            Pilula.RenderTransformOrigin = new Point(0.5, 0.5);
            Pilula.RenderTransform = t;
            var a = new DoubleAnimation(1.06, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = Mola };
            t.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, a);
            t.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, a);
        }
    }

    /// <summary>A largura da pílula segue o conteúdo, animada (a largura "Auto" não anima sozinha no WPF).</summary>
    private void AjustarLargura()
    {
        // Mede a camada visível sem limite de largura (a pílula atual corta o conteúdo, e o Grid mediria só o que cabe).
        var camada = Evento.Visibility == Visibility.Visible ? (FrameworkElement)Evento : Normal;
        camada.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var alvo = Math.Clamp(camada.DesiredSize.Width + Pilula.Padding.Left + Pilula.Padding.Right + 4, 180, 680);
        var atual = double.IsNaN(Pilula.Width) ? Pilula.ActualWidth : Pilula.Width;
        if (Math.Abs(alvo - atual) < 1) return;
        if (!Animar || atual < 1) { Pilula.BeginAnimation(WidthProperty, null); Pilula.Width = alvo; return; }
        Pilula.BeginAnimation(WidthProperty, new DoubleAnimation(atual, alvo, TimeSpan.FromMilliseconds(300)) { EasingFunction = Mola }, HandoffBehavior.SnapshotAndReplace);
    }

    private DateTime _fechouEm;

    private void OnPilulaClick(object sender, MouseButtonEventArgs e)
    {
        // O Popup fecha sozinho no clique fora (que pode ser na própria pílula): não reabrir logo em seguida.
        if (DateTime.UtcNow - _fechouEm < TimeSpan.FromMilliseconds(250)) return;
        MaisPainel.Visibility = Visibility.Collapsed;
        Aberta.IsOpen = !Aberta.IsOpen;
    }

    private void OnPilulaRoda(object sender, MouseWheelEventArgs e)
    {
        _vm?.TrocarConta(e.Delta > 0 ? -1 : 1);
        e.Handled = true;
    }

    /// <summary>Abre crescendo a partir da pílula (escala com mola), como a ilha do celular.</summary>
    private void OnAbertaOpened(object? sender, EventArgs e)
    {
        if (!Animar) return;
        var dur = TimeSpan.FromMilliseconds(320);
        Escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(0.55, 1, dur) { EasingFunction = Mola });
        Escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(0.25, 1, dur) { EasingFunction = Mola });
        Painel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    /// <summary>Ações que levam a outra tela fecham a ilha.</summary>
    private void OnAcao(object sender, RoutedEventArgs e) => Aberta.IsOpen = false;

    private void OnMais(object sender, RoutedEventArgs e) =>
        MaisPainel.Visibility = MaisPainel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void OnNomeBoxVisivel(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true) Dispatcher.BeginInvoke(() => { NomeBox.Focus(); NomeBox.SelectAll(); });
    }

    /// <summary>Abre a ilha pelo teclado (Ctrl+Espaço).</summary>
    public void Abrir() { MaisPainel.Visibility = Visibility.Collapsed; Aberta.IsOpen = true; }
}
