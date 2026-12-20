using System.Windows;
using System.Windows.Media.Animation;

namespace ThoseIdles.Views;

/// <summary>
/// Transições suaves das telas do próprio app: com <c>v:Transicoes.Aparecer="True"</c>, o elemento surge com um fade
/// (e um leve deslize) toda vez que fica visível. Não serve para a página do jogo: o WebView2 é uma janela nativa e
/// não aceita opacidade — para as contas, a transição é a do <see cref="SessionLayoutPanel"/>.
/// Respeita as animações do Windows (desligadas lá, desligadas aqui).
/// </summary>
public static class Transicoes
{
    public static readonly DependencyProperty AparecerProperty = DependencyProperty.RegisterAttached(
        "Aparecer", typeof(bool), typeof(Transicoes), new PropertyMetadata(false, OnAparecerMudou));

    public static bool GetAparecer(DependencyObject d) => (bool)d.GetValue(AparecerProperty);
    public static void SetAparecer(DependencyObject d, bool v) => d.SetValue(AparecerProperty, v);

    private static readonly Duration Duracao = new(TimeSpan.FromMilliseconds(180));

    private static void OnAparecerMudou(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el) return;
        el.IsVisibleChanged -= OnVisivel;
        if (e.NewValue is true) el.IsVisibleChanged += OnVisivel;
    }

    private static void OnVisivel(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement el || e.NewValue is not true) return;
        if (!SessionLayoutPanel.Animar || !SystemParameters.ClientAreaAnimation) return;
        var facil = new CubicEase { EasingMode = EasingMode.EaseOut };
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Duracao) { EasingFunction = facil });
        var desloca = el.RenderTransform as System.Windows.Media.TranslateTransform;
        if (desloca is null || desloca.IsFrozen)
        {
            desloca = new System.Windows.Media.TranslateTransform();
            el.RenderTransform = desloca;
        }
        desloca.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(6, 0, Duracao) { EasingFunction = facil });
    }

    private static bool PodeAnimar => SessionLayoutPanel.Animar && SystemParameters.ClientAreaAnimation;

    // ---------- Entrada em cascata: o elemento sobe, cresce e aparece com mola (atraso = Ordem × 80 ms) ----------
    public static readonly DependencyProperty EntradaProperty = DependencyProperty.RegisterAttached(
        "Entrada", typeof(int), typeof(Transicoes), new PropertyMetadata(-1, OnEntradaMudou));
    public static int GetEntrada(DependencyObject d) => (int)d.GetValue(EntradaProperty);
    public static void SetEntrada(DependencyObject d, int v) => d.SetValue(EntradaProperty, v);

    private static void OnEntradaMudou(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el) return;
        el.IsVisibleChanged -= OnEntradaVisivel;
        if ((int)e.NewValue >= 0) el.IsVisibleChanged += OnEntradaVisivel;
    }

    private static void OnEntradaVisivel(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement el || e.NewValue is not true || !PodeAnimar) return;
        var atraso = TimeSpan.FromMilliseconds(Math.Clamp(GetEntrada(el), 0, 8) * 80);
        var (escala, desloca) = Transformacoes(el);
        var dur = TimeSpan.FromMilliseconds(650);
        var mola = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 };
        el.Opacity = 0;
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = atraso, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        desloca.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(36, 0, dur) { BeginTime = atraso, EasingFunction = mola });
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(0.9, 1, dur) { BeginTime = atraso, EasingFunction = mola });
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(0.9, 1, dur) { BeginTime = atraso, EasingFunction = mola });
    }

    // ---------- Flutuar ao passar o mouse: sobe e cresce um pouco, com mola ----------
    public static readonly DependencyProperty FlutuarProperty = DependencyProperty.RegisterAttached(
        "Flutuar", typeof(bool), typeof(Transicoes), new PropertyMetadata(false, OnFlutuarMudou));
    public static bool GetFlutuar(DependencyObject d) => (bool)d.GetValue(FlutuarProperty);
    public static void SetFlutuar(DependencyObject d, bool v) => d.SetValue(FlutuarProperty, v);

    private static void OnFlutuarMudou(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el) return;
        el.MouseEnter -= Entrou; el.MouseLeave -= Saiu;
        if (e.NewValue is true) { el.MouseEnter += Entrou; el.MouseLeave += Saiu; }
    }

    private static void Entrou(object s, System.Windows.Input.MouseEventArgs e) => Flutuar((FrameworkElement)s, true);
    private static void Saiu(object s, System.Windows.Input.MouseEventArgs e) => Flutuar((FrameworkElement)s, false);

    private static void Flutuar(FrameworkElement el, bool cima)
    {
        if (!PodeAnimar) return;
        var (escala, desloca) = Transformacoes(el);
        var dur = TimeSpan.FromMilliseconds(cima ? 420 : 300);
        IEasingFunction f = cima ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.9 } : new CubicEase { EasingMode = EasingMode.EaseOut };
        desloca.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(cima ? -5 : 0, dur) { EasingFunction = f }, HandoffBehavior.SnapshotAndReplace);
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(cima ? 1.018 : 1, dur) { EasingFunction = f }, HandoffBehavior.SnapshotAndReplace);
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(cima ? 1.018 : 1, dur) { EasingFunction = f }, HandoffBehavior.SnapshotAndReplace);
    }

    // ---------- Pular quando o número muda (use com NotifyOnTargetUpdated=True no Binding) ----------
    public static readonly DependencyProperty PularProperty = DependencyProperty.RegisterAttached(
        "Pular", typeof(bool), typeof(Transicoes), new PropertyMetadata(false, OnPularMudou));
    public static bool GetPular(DependencyObject d) => (bool)d.GetValue(PularProperty);
    public static void SetPular(DependencyObject d, bool v) => d.SetValue(PularProperty, v);

    private static void OnPularMudou(DependencyObject d, DependencyPropertyChangedEventArgs e) => Religar(d);

    private static void Religar(DependencyObject d)
    {
        if (d is not FrameworkElement el) return;
        System.Windows.Data.Binding.RemoveTargetUpdatedHandler(el, Pulou);
        if (GetPular(el) || GetContar(el)) System.Windows.Data.Binding.AddTargetUpdatedHandler(el, Pulou);
    }

    private static void Pulou(object? sender, System.Windows.Data.DataTransferEventArgs e)
    {
        if (sender is not FrameworkElement el) return;
        // Só quando o texto MUDOU de verdade (o relógio de 1 s reenvia o mesmo valor o tempo todo).
        if (el is System.Windows.Controls.TextBlock tb0)
        {
            var atual = tb0.Text ?? "";
            var antes = (string?)tb0.GetValue(UltimoVistoProperty);
            tb0.SetValue(UltimoVistoProperty, atual);
            if (antes is null || antes == atual) { if (antes is null) tb0.SetValue(UltimoTextoProperty, atual); return; }
        }
        if (!el.IsVisible || !PodeAnimar) { el.SetValue(UltimoTextoProperty, (el as System.Windows.Controls.TextBlock)?.Text); return; }
        if (GetContar(el) && el is System.Windows.Controls.TextBlock tc) Contar(tc);
        if (!GetPular(el)) return;
        var (escala, _) = Transformacoes(el);
        var a = new DoubleAnimation(1.14, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 6 } };
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, a);
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, a);
        Brilhar(el);
    }
    private static readonly DependencyProperty UltimoVistoProperty = DependencyProperty.RegisterAttached(
        "UltimoVisto", typeof(string), typeof(Transicoes), new PropertyMetadata(null));

    /// <summary>Um brilho rápido (halo da cor do texto) que some em ~0,7 s.</summary>
    private static void Brilhar(FrameworkElement el)
    {
        var cor = (el as System.Windows.Controls.TextBlock)?.Foreground is System.Windows.Media.SolidColorBrush b ? b.Color : System.Windows.Media.Colors.White;
        var halo = new System.Windows.Media.Effects.DropShadowEffect { Color = cor, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.9 };
        el.Effect = halo;
        var some = new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        some.Completed += (_, _) => { if (ReferenceEquals(el.Effect, halo)) el.Effect = null; };
        halo.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, some);
    }

    // ---------- Contar: o número "corre" do valor antigo até o novo (109M → 112M), mantendo o formato ----------
    public static readonly DependencyProperty ContarProperty = DependencyProperty.RegisterAttached(
        "Contar", typeof(bool), typeof(Transicoes), new PropertyMetadata(false, (d, _) => Religar(d)));
    public static bool GetContar(DependencyObject d) => (bool)d.GetValue(ContarProperty);
    public static void SetContar(DependencyObject d, bool v) => d.SetValue(ContarProperty, v);

    private static readonly DependencyProperty UltimoTextoProperty = DependencyProperty.RegisterAttached(
        "UltimoTexto", typeof(string), typeof(Transicoes), new PropertyMetadata(null));
    private static readonly System.Globalization.CultureInfo Pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
    private static readonly System.Text.RegularExpressions.Regex Numero = new(@"^(?<pre>[^\d]*)(?<num>\d[\d.]*(?:,\d+)?)(?<suf>.*)$");

    private static void Contar(System.Windows.Controls.TextBlock tb)
    {
        var novo = tb.Text ?? "";
        var antigo = (string?)tb.GetValue(UltimoTextoProperty);
        tb.SetValue(UltimoTextoProperty, novo);
        if (antigo is null || antigo == novo) return;
        var mA = Numero.Match(antigo); var mN = Numero.Match(novo);
        if (!mA.Success || !mN.Success || mA.Groups["suf"].Value != mN.Groups["suf"].Value || mA.Groups["pre"].Value != mN.Groups["pre"].Value) return;
        if (!double.TryParse(mA.Groups["num"].Value, System.Globalization.NumberStyles.Number, Pt, out var de)
            || !double.TryParse(mN.Groups["num"].Value, System.Globalization.NumberStyles.Number, Pt, out var para)) return;
        var txtNum = mN.Groups["num"].Value;
        var casas = txtNum.Contains(',') ? txtNum.Length - txtNum.IndexOf(',') - 1 : 0;
        var milhar = txtNum.Contains('.');
        var pre = mN.Groups["pre"].Value; var suf = mN.Groups["suf"].Value;
        var inicio = DateTime.UtcNow; var dur = TimeSpan.FromMilliseconds(600);
        EventHandler? passo = null;
        passo = (_, _) =>
        {
            var t = Math.Min(1, (DateTime.UtcNow - inicio).TotalMilliseconds / dur.TotalMilliseconds);
            var f = 1 - Math.Pow(1 - t, 3);
            var v = de + (para - de) * f;
            var fmt = (milhar ? "N" : "F") + casas;
            tb.SetCurrentValue(System.Windows.Controls.TextBlock.TextProperty, t >= 1 ? novo : pre + v.ToString(fmt, Pt) + suf);
            if (t >= 1) System.Windows.Media.CompositionTarget.Rendering -= passo;
        };
        System.Windows.Media.CompositionTarget.Rendering += passo;
    }

    // ---------- Mola nos botões: afunda ao apertar e volta com elástico (todos os botões do app) ----------
    private static bool _molaLigada;
    public static void LigarMolaNosBotoes()
    {
        if (_molaLigada) return;
        _molaLigada = true;
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ButtonBase), UIElement.PreviewMouseLeftButtonDownEvent,
            new System.Windows.Input.MouseButtonEventHandler((s, _) => Apertar(s as FrameworkElement, true)), true);
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ButtonBase), UIElement.PreviewMouseLeftButtonUpEvent,
            new System.Windows.Input.MouseButtonEventHandler((s, _) => Apertar(s as FrameworkElement, false)), true);
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ButtonBase), UIElement.MouseLeaveEvent,
            new System.Windows.Input.MouseEventHandler((s, _) => Apertar(s as FrameworkElement, false)), true);
    }

    private static void Apertar(FrameworkElement? el, bool baixo)
    {
        if (el is null || !PodeAnimar) return;
        // Só mexe em botões sem transformação própria (ou com a nossa).
        if (!(el.RenderTransform is null || el.RenderTransform == System.Windows.Media.Transform.Identity
              || el.RenderTransform is System.Windows.Media.TransformGroup { Children.Count: 2 })) return;
        var (escala, _) = Transformacoes(el);
        if (baixo)
        {
            var a = new DoubleAnimation(0.93, TimeSpan.FromMilliseconds(90)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, a, HandoffBehavior.SnapshotAndReplace);
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, a, HandoffBehavior.SnapshotAndReplace);
        }
        else if (escala.ScaleX < 0.999)
        {
            var a = new DoubleAnimation(1, TimeSpan.FromMilliseconds(550)) { EasingFunction = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 5 } };
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, a, HandoffBehavior.SnapshotAndReplace);
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, a, HandoffBehavior.SnapshotAndReplace);
        }
    }

    /// <summary>Garante um RenderTransform (escala + deslocamento) próprio no elemento, centrado.</summary>
    private static (System.Windows.Media.ScaleTransform, System.Windows.Media.TranslateTransform) Transformacoes(FrameworkElement el)
    {
        if (el.RenderTransform is System.Windows.Media.TransformGroup g && !g.IsFrozen && g.Children.Count == 2
            && g.Children[0] is System.Windows.Media.ScaleTransform s0 && g.Children[1] is System.Windows.Media.TranslateTransform t0)
            return (s0, t0);
        var s = new System.Windows.Media.ScaleTransform(); var t = new System.Windows.Media.TranslateTransform();
        el.RenderTransform = new System.Windows.Media.TransformGroup { Children = { s, t } };
        if (el.RenderTransformOrigin == default) el.RenderTransformOrigin = new Point(0.5, 0.5);
        return (s, t);
    }
}
