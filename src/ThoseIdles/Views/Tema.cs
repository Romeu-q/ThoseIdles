using System.Windows;
using System.Windows.Media;

namespace ThoseIdles.Views;

/// <summary>
/// Claro/escuro do tema do PokeIdle. O "claro" é o do jogo (fundo em xadrez azul, madeira); o escuro mantém os vãos vinho, os
/// botões roxos e dourados e troca o xadrez por um fundo escuro e a madeira por um vinho fechado. Os pincéis do tema são
/// alterados no lugar quando dá (a troca é na hora); se o WPF os congelou, eles são substituídos e a troca completa vale ao reabrir.
/// </summary>
public static class Tema
{
    private static readonly (string Chave, Color Claro, Color Escuro)[] Solidos =
    {
        ("Madeira", (Color)ColorConverter.ConvertFromString("#25282D"), (Color)ColorConverter.ConvertFromString("#25282D")),
        ("HeaderBg", (Color)ColorConverter.ConvertFromString("#15171A"), (Color)ColorConverter.ConvertFromString("#15171A")),
        ("BannerBg", (Color)ColorConverter.ConvertFromString("#15171A"), (Color)ColorConverter.ConvertFromString("#15171A")),
    };

    // Fundo: xadrez azul do jogo (claro) ou um xadrez vinho quase preto (escuro).
    private static readonly (Color A, Color B) XadrezClaro = ((Color)ColorConverter.ConvertFromString("#3357E3"), (Color)ColorConverter.ConvertFromString("#4A6CF5"));
    private static readonly (Color A, Color B) XadrezEscuro = ((Color)ColorConverter.ConvertFromString("#0B0C0E"), (Color)ColorConverter.ConvertFromString("#0B0C0E"));

    // Madeira da barra de cima: faixa escura, madeira, faixa quente.
    private static readonly string[] MadeiraClara = { "#25282D", "#25282D", "#25282D", "#25282D", "#25282D", "#25282D", "#25282D" };
    private static readonly string[] MadeiraEscura = { "#0B0C0E", "#0B0C0E", "#15171A", "#15171A", "#25282D", "#25282D", "#15171A" };

    /// <summary>Aplica o tema. Devolve false se algum pincel estava congelado (a troca completa vale ao reabrir o app).</summary>
    public static bool Aplicar(bool escuro)
    {
        return true; // v1.7: tema único (escuro, estilo shadcn); as cores ficam no App.xaml.
        var res = Application.Current?.Resources;
        if (res is null) return true;
        var tudo = true;

        foreach (var (chave, claro, esc) in Solidos)
        {
            var cor = escuro ? esc : claro;
            if (res[chave] is SolidColorBrush b && !b.IsFrozen) b.Color = cor;
            else { res[chave] = new SolidColorBrush(cor); tudo = false; }
        }

        var (a, bb) = escuro ? XadrezEscuro : XadrezClaro;
        if (res["WindowBg"] is DrawingBrush db && !db.IsFrozen && db.Drawing is DrawingGroup g && g.Children.Count >= 2
            && g.Children[0] is GeometryDrawing g0 && g.Children[1] is GeometryDrawing g1
            && g0.Brush is SolidColorBrush b0 && !b0.IsFrozen && g1.Brush is SolidColorBrush b1 && !b1.IsFrozen)
        {
            b0.Color = a; b1.Color = bb;
        }
        else { res["WindowBg"] = Xadrez(a, bb); tudo = false; }

        var cores = (escuro ? MadeiraEscura : MadeiraClara).Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray();
        if (res["BarBg"] is LinearGradientBrush lg && !lg.IsFrozen && lg.GradientStops.Count == cores.Length && !lg.GradientStops.IsFrozen)
            for (var i = 0; i < cores.Length; i++) lg.GradientStops[i].Color = cores[i];
        else { res["BarBg"] = Madeira(cores); tudo = false; }
        return tudo;
    }

    private static DrawingBrush Xadrez(Color a, Color b)
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(a), null, Geometry.Parse("M0,0 H64 V64 H0 Z")));
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(b), null, Geometry.Parse("M0,0 H32 V32 H0 Z M32,32 H64 V64 H32 Z")));
        return new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 64, 64), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
    }

    private static LinearGradientBrush Madeira(Color[] c)
    {
        double[] offs = { 0, 0.14, 0.14, 0.80, 0.80, 0.90, 0.90 };
        var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (var i = 0; i < c.Length; i++) lg.GradientStops.Add(new GradientStop(c[i], offs[i]));
        return lg;
    }
}
