using System.Windows;
using System.Windows.Controls;

namespace ThoseIdles.Views;

/// <summary>
/// Grade dos cartões: quantas colunas couberem (cada uma com pelo menos <see cref="LarguraMinima"/>), até o número de
/// cartões; as colunas dividem a largura toda (os 4 cabem lado a lado numa tela comum). Linhas com a altura do maior.
/// </summary>
public sealed class GradeCartoes : Panel
{
    public static readonly DependencyProperty LarguraMinimaProperty = DependencyProperty.Register(nameof(LarguraMinima), typeof(double), typeof(GradeCartoes),
        new FrameworkPropertyMetadata(340.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty EspacoProperty = DependencyProperty.Register(nameof(Espaco), typeof(double), typeof(GradeCartoes),
        new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double LarguraMinima { get => (double)GetValue(LarguraMinimaProperty); set => SetValue(LarguraMinimaProperty, value); }
    public double Espaco { get => (double)GetValue(EspacoProperty); set => SetValue(EspacoProperty, value); }

    private int Colunas(double largura)
    {
        var n = Math.Max(1, InternalChildren.Count);
        if (double.IsInfinity(largura)) return n;
        var c = (int)Math.Floor((largura + Espaco) / (LarguraMinima + Espaco));
        return Math.Clamp(c, 1, n);
    }

    protected override Size MeasureOverride(Size disponivel)
    {
        var cols = Colunas(disponivel.Width);
        var w = double.IsInfinity(disponivel.Width) ? LarguraMinima : (disponivel.Width - Espaco * (cols - 1)) / cols;
        double total = 0, linha = 0; var i = 0;
        foreach (UIElement f in InternalChildren)
        {
            f.Measure(new Size(w, double.PositiveInfinity));
            linha = Math.Max(linha, f.DesiredSize.Height);
            if (++i % cols == 0) { total += linha + Espaco; linha = 0; }
        }
        if (i % cols != 0) total += linha; else if (total > 0) total -= Espaco;
        return new Size(double.IsInfinity(disponivel.Width) ? w * cols + Espaco * (cols - 1) : disponivel.Width, total);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var cols = Colunas(final.Width);
        var w = (final.Width - Espaco * (cols - 1)) / cols;
        var filhos = InternalChildren.Cast<UIElement>().ToList();
        double y = 0;
        for (var r = 0; r < filhos.Count; r += cols)
        {
            var linha = filhos.Skip(r).Take(cols).ToList();
            var h = linha.Max(f => f.DesiredSize.Height);
            for (var c = 0; c < linha.Count; c++) linha[c].Arrange(new Rect(c * (w + Espaco), y, w, h));
            y += h + Espaco;
        }
        return final;
    }
}
