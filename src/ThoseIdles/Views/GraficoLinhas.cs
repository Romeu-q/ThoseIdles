using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ThoseIdles.Services;
using ThoseIdles.ViewModels;

namespace ThoseIdles.Views;

/// <summary>
/// Gráfico de linhas do painel (uma linha por conta, cor fixa da conta), desenhado direto e leve.
/// Um eixo só; grade discreta; linhas de 2 px com o ponto de "agora" anelado pela cor do fundo; nome da conta na ponta
/// de cada linha quando cabe (até 4 séries). Passar o mouse mostra a linha-guia e a dica com o valor de cada conta.
/// As amostras são de 30 s, alinhadas pela direita (a última = agora).
/// </summary>
public sealed class GraficoLinhas : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(nameof(Series), typeof(IReadOnlyList<SerieGrafico>), typeof(GraficoLinhas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty UnidadeProperty = DependencyProperty.Register(nameof(Unidade), typeof(string), typeof(GraficoLinhas),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<SerieGrafico>? Series { get => (IReadOnlyList<SerieGrafico>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    /// <summary>"XP/h", "ouro/h" — vai na dica.</summary>
    public string Unidade { get => (string)GetValue(UnidadeProperty); set => SetValue(UnidadeProperty, value); }

    private const double Esq = 46, Dir = 74, Topo = 8, Baixo = 22, PassoSeg = 30;
    private static readonly Brush Fundo = Cong(Color.FromRgb(0x12, 0x13, 0x16));
    private static readonly Brush Tinta = Cong(Color.FromRgb(0x9B, 0xA1, 0xA9));
    private static readonly Brush TintaForte = Cong(Color.FromRgb(0xEC, 0xED, 0xEF));
    private static readonly Pen Grade = CongPen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 1);
    private static readonly Pen Guia = CongPen(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), 1);
    private static readonly Typeface Fonte = new("Segoe UI");
    private Point? _mouse;

    public GraficoLinhas()
    {
        Cursor = Cursors.Cross;
        MouseMove += (_, e) => { _mouse = e.GetPosition(this); InvalidateVisual(); };
        MouseLeave += (_, _) => { _mouse = null; InvalidateVisual(); };
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // área de mouse
        var series = (Series ?? Array.Empty<SerieGrafico>()).Where(s => s.Valores.Count > 0).ToList();
        var n = series.Count == 0 ? 0 : series.Max(s => s.Valores.Count);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (n < 2)
        {
            Texto(dc, "Coletando dados… o gráfico começa em 1 minuto.", new Point(w / 2, h / 2), Tinta, 12, dpi, centro: true);
            return;
        }
        var px = new Rect(Esq, Topo, Math.Max(10, w - Esq - Dir), Math.Max(10, h - Topo - Baixo));
        var max = series.SelectMany(s => s.Valores).DefaultIfEmpty(0).Max();
        var (topoEixo, passo) = Escala(max);

        // Grade horizontal + rótulos do eixo (recessivos).
        for (var v = 0.0; v <= topoEixo + 1e-9; v += passo)
        {
            var y = px.Bottom - v / topoEixo * px.Height;
            dc.DrawLine(Grade, new Point(px.Left, y), new Point(px.Right, y));
            Texto(dc, SummaryBuilder.Curto(v), new Point(px.Left - 6, y - 7), Tinta, 10.5, dpi, direita: true);
        }
        // Eixo X: minutos atrás.
        var totalMin = (n - 1) * PassoSeg / 60.0;
        Texto(dc, $"−{totalMin:0} min", new Point(px.Left, px.Bottom + 5), Tinta, 10.5, dpi);
        Texto(dc, "agora", new Point(px.Right, px.Bottom + 5), Tinta, 10.5, dpi, direita: true);

        double X(int i) => px.Left + (double)i / (n - 1) * px.Width;
        double Y(double v) => px.Bottom - Math.Min(v, topoEixo) / topoEixo * px.Height;

        // Linhas (alinhadas pela direita: a última amostra de cada uma = agora).
        var pontas = new List<(SerieGrafico S, Point P)>();
        foreach (var s in series)
        {
            var off = n - s.Valores.Count;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(X(off), Y(s.Valores[0])), false, false);
                for (var i = 1; i < s.Valores.Count; i++) c.LineTo(new Point(X(off + i), Y(s.Valores[i])), true, true);
            }
            g.Freeze();
            var pen = new Pen(s.Cor, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, g);
            pontas.Add((s, new Point(X(n - 1), Y(s.Valores[^1]))));
        }
        // Pontos de "agora" com anel da cor do fundo, e o nome na ponta (afastando rótulos que se encostariam).
        var ocupados = new List<double>();
        foreach (var (s, p) in pontas.OrderBy(t => t.P.Y))
        {
            dc.DrawEllipse(s.Cor, new Pen(Fundo, 2), p, 4, 4);
            var y = p.Y - 7;
            foreach (var o in ocupados) if (Math.Abs(o - y) < 14) y = o + 14;
            ocupados.Add(y);
            Texto(dc, Curto(s.Nome, 10), new Point(p.X + 8, y), TintaForte, 11, dpi);
        }

        // Hover: linha-guia na amostra mais perto + dica com o valor de cada conta.
        if (_mouse is { } m && px.Contains(m))
        {
            var idx = (int)Math.Round((m.X - px.Left) / px.Width * (n - 1));
            idx = Math.Clamp(idx, 0, n - 1);
            var gx = X(idx);
            dc.DrawLine(Guia, new Point(gx, px.Top), new Point(gx, px.Bottom));
            var linhas = new List<(Brush Cor, string Nome, double V)>();
            foreach (var s in series)
            {
                var j = idx - (n - s.Valores.Count);
                if (j < 0) continue;
                linhas.Add((s.Cor, s.Nome, s.Valores[j]));
                dc.DrawEllipse(s.Cor, new Pen(Fundo, 2), new Point(gx, Y(s.Valores[j])), 4, 4);
            }
            var atras = (n - 1 - idx) * PassoSeg / 60.0;
            var titulo = idx == n - 1 ? "agora" : $"há {atras.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"))} min";
            var larg = 180.0; var alt = 24 + linhas.Count * 18;
            var bx = gx + 12 + larg > w ? gx - 12 - larg : gx + 12;
            var by = Math.Clamp(m.Y - alt / 2, 0, Math.Max(0, h - alt));
            dc.DrawRoundedRectangle(Cong(Color.FromRgb(0x1B, 0x1D, 0x21)), CongPen(Color.FromRgb(0x2A, 0x2D, 0x33), 1), new Rect(bx, by, larg, alt), 8, 8);
            Texto(dc, titulo, new Point(bx + 10, by + 5), Tinta, 10.5, dpi);
            var ly = by + 22;
            foreach (var (cor, nome, v) in linhas.OrderByDescending(l => l.V))
            {
                dc.DrawRoundedRectangle(cor, null, new Rect(bx + 10, ly + 4, 8, 8), 2, 2);
                Texto(dc, Curto(nome, 14), new Point(bx + 24, ly), TintaForte, 11.5, dpi);
                Texto(dc, $"{SummaryBuilder.Curto(v)} {Unidade}", new Point(bx + larg - 10, ly), TintaForte, 11.5, dpi, direita: true);
                ly += 18;
            }
        }
    }

    /// <summary>Topo "redondo" do eixo e o passo da grade (3 a 5 linhas).</summary>
    private static (double Topo, double Passo) Escala(double max)
    {
        if (max <= 0) return (1, 0.25);
        var bruto = max / 4;
        var mag = Math.Pow(10, Math.Floor(Math.Log10(bruto)));
        var passo = new[] { 1, 2, 2.5, 5, 10 }.Select(f => f * mag).First(p => p >= bruto);
        return (Math.Ceiling(max / passo) * passo, passo);
    }

    private static string Curto(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static void Texto(DrawingContext dc, string t, Point p, Brush cor, double tam, double dpi, bool direita = false, bool centro = false)
    {
        var ft = new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Fonte, tam, cor, dpi);
        var x = direita ? p.X - ft.Width : centro ? p.X - ft.Width / 2 : p.X;
        var y = centro ? p.Y - ft.Height / 2 : p.Y;
        dc.DrawText(ft, new Point(x, y));
    }

    private static Brush Cong(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static Pen CongPen(Color c, double w) { var p = new Pen(Cong(c), w); p.Freeze(); return p; }
}
