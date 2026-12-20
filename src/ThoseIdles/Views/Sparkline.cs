using System.Windows;
using System.Windows.Media;

namespace ThoseIdles.Views;

/// <summary>
/// Mini-gráfico de linha (XP/h, ouro/h) desenhado direto, sem biblioteca: uma linha e uma área suave embaixo.
/// Leve de propósito — fica em cada pílula, cartão e na ilha, e redesenha só quando chega uma amostra nova (30 s).
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValoresProperty = DependencyProperty.Register(nameof(Valores), typeof(IReadOnlyList<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CorProperty = DependencyProperty.Register(nameof(Cor), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.MediumPurple, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Valores { get => (IReadOnlyList<double>?)GetValue(ValoresProperty); set => SetValue(ValoresProperty, value); }
    public Brush Cor { get => (Brush)GetValue(CorProperty); set => SetValue(CorProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var v = Valores;
        var w = ActualWidth; var h = ActualHeight;
        if (w < 4 || h < 4) return;
        if (v is null || v.Count < 2)
        {
            // Sem amostras ainda: uma linha tracejada discreta no meio.
            var p = new Pen(Cor, 1) { DashStyle = DashStyles.Dot };
            p.Freeze();
            dc.PushOpacity(0.35);
            dc.DrawLine(p, new Point(0, h / 2), new Point(w, h / 2));
            dc.Pop();
            return;
        }
        double min = v.Min(), max = v.Max();
        if (max - min < 1e-9) { min -= 1; max += 1; }
        var pts = new Point[v.Count];
        for (var i = 0; i < v.Count; i++)
            pts[i] = new Point(i * (w - 2) / (v.Count - 1) + 1, h - 2 - (v[i] - min) / (max - min) * (h - 4));

        var linha = new StreamGeometry();
        using (var g = linha.Open())
        {
            g.BeginFigure(pts[0], false, false);
            g.PolyLineTo(pts.Skip(1).ToList(), true, true);
        }
        linha.Freeze();
        var area = new StreamGeometry();
        using (var g = area.Open())
        {
            g.BeginFigure(new Point(pts[0].X, h), true, true);
            g.PolyLineTo(pts.Append(new Point(pts[^1].X, h)).ToList(), false, true);
        }
        area.Freeze();

        var cor = (Cor as SolidColorBrush)?.Color ?? Colors.MediumPurple;
        var fundo = new LinearGradientBrush(Color.FromArgb(0x55, cor.R, cor.G, cor.B), Color.FromArgb(0x00, cor.R, cor.G, cor.B), 90);
        fundo.Freeze();
        dc.DrawGeometry(fundo, null, area);
        var pen = new Pen(Cor, 1.5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, linha);
        dc.DrawEllipse(Cor, null, pts[^1], 2, 2);
    }
}
