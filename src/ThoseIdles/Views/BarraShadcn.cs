using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ThoseIdles.Views;

/// <summary>
/// Barra de progresso no estilo shadcn: trilho arredondado com a própria cor a 20% e o indicador cheio.
/// Ao mudar o valor, o indicador anda com mola (passa um pouco e volta); ao aparecer, enche a partir do zero.
/// Respeita "Reduzir animações" e as animações do Windows.
/// </summary>
public sealed class BarraShadcn : FrameworkElement
{
    public static readonly DependencyProperty ValorProperty = DependencyProperty.Register(nameof(Valor), typeof(double), typeof(BarraShadcn),
        new FrameworkPropertyMetadata(0.0, (d, e) => ((BarraShadcn)d).Animar((double)e.OldValue, (double)e.NewValue)));
    public static readonly DependencyProperty CorProperty = DependencyProperty.Register(nameof(Cor), typeof(Brush), typeof(BarraShadcn),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xEA, 0xB6, 0x5D)), FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty MostradoProperty = DependencyProperty.Register("Mostrado", typeof(double), typeof(BarraShadcn),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>De 0 a 1.</summary>
    public double Valor { get => (double)GetValue(ValorProperty); set => SetValue(ValorProperty, value); }
    public Brush Cor { get => (Brush)GetValue(CorProperty); set => SetValue(CorProperty, value); }

    public BarraShadcn()
    {
        Height = 8;
        SnapsToDevicePixels = true;
        Loaded += (_, _) => Animar(0, Valor, entrada: true);
    }

    private static bool PodeAnimar => SessionLayoutPanel.Animar && SystemParameters.ClientAreaAnimation;

    private void Animar(double de, double para, bool entrada = false)
    {
        para = Math.Clamp(double.IsNaN(para) ? 0 : para, 0, 1);
        if (!PodeAnimar || !IsLoaded && !entrada) { BeginAnimation(MostradoProperty, null); SetValue(MostradoProperty, para); return; }
        if (!entrada && Math.Abs(para - (double)GetValue(MostradoProperty)) < 0.0005) return;
        var inicio = entrada ? 0 : (double)GetValue(MostradoProperty);
        // Entrada: enche com um balanço elástico; mudança: mola curta (passa um pouco e assenta).
        IEasingFunction facil = entrada
            ? new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 5 }
            : new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 };
        BeginAnimation(MostradoProperty, new DoubleAnimation(inicio, para, TimeSpan.FromMilliseconds(entrada ? 1100 : 700)) { EasingFunction = facil },
            HandoffBehavior.SnapshotAndReplace);
    }

    private Brush? _corDoTrilho, _trilho;

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var r = h / 2;
        if (!ReferenceEquals(_corDoTrilho, Cor)) { _corDoTrilho = Cor; _trilho = Cor.Clone(); _trilho.Opacity = 0.2; _trilho.Freeze(); }
        var trilho = _trilho!;
        dc.DrawRoundedRectangle(trilho, null, new Rect(0, 0, w, h), r, r);
        var m = (double)GetValue(MostradoProperty);
        if (m <= 0.0001) return;
        // A mola pode passar de 1 por um instante: deixa encostar no fim sem sair do trilho.
        var largura = Math.Clamp(m, 0, 1.0) * w;
        largura = Math.Max(largura, h);
        dc.DrawRoundedRectangle(Cor, null, new Rect(0, 0, largura, h), r, r);
    }
}
