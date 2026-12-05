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
}
