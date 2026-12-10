using System.Windows;
using System.Windows.Media;

namespace ThoseIdles.Launcher.Views;

/// <summary>
/// Tema claro/escuro do Launcher, combinando com a identidade visual do ThoseIdles v1.3 (xadrez azul, madeira e vãos vinho).
/// </summary>
public static class LauncherTheme
{
    private static readonly (string Key, Color Light, Color Dark)[] Solids =
    {
        ("Madeira", (Color)ColorConverter.ConvertFromString("#27272A"), (Color)ColorConverter.ConvertFromString("#27272A")),
        ("HeaderBg", (Color)ColorConverter.ConvertFromString("#18181B"), (Color)ColorConverter.ConvertFromString("#18181B")),
        ("CardBg", (Color)ColorConverter.ConvertFromString("#18181B"), (Color)ColorConverter.ConvertFromString("#0F0F12")),
        ("PanelBg", (Color)ColorConverter.ConvertFromString("#18181B"), (Color)ColorConverter.ConvertFromString("#09090B")),
    };

    private static readonly (Color A, Color B) CheckerLight =
        ((Color)ColorConverter.ConvertFromString("#09090B"), (Color)ColorConverter.ConvertFromString("#09090B"));
    private static readonly (Color A, Color B) CheckerDark =
        ((Color)ColorConverter.ConvertFromString("#09090B"), (Color)ColorConverter.ConvertFromString("#09090B"));

    private static readonly string[] WoodLight = { "#27272A", "#27272A", "#27272A", "#27272A", "#27272A", "#27272A", "#27272A" };
    private static readonly string[] WoodDark = { "#0F0F12", "#0F0F12", "#18181B", "#18181B", "#18181B", "#18181B", "#18181B" };

    public static void Apply(bool dark)
    {
        var res = Application.Current?.Resources;
        if (res is null) return;

        foreach (var (key, light, d) in Solids)
        {
            var col = dark ? d : light;
            if (res[key] is SolidColorBrush b && !b.IsFrozen) b.Color = col;
            else res[key] = new SolidColorBrush(col);
        }

        var (a, bb) = dark ? CheckerDark : CheckerLight;
        if (res["WindowBg"] is DrawingBrush db && !db.IsFrozen && db.Drawing is DrawingGroup g && g.Children.Count >= 2
            && g.Children[0] is GeometryDrawing g0 && g.Children[1] is GeometryDrawing g1
            && g0.Brush is SolidColorBrush b0 && !b0.IsFrozen && g1.Brush is SolidColorBrush b1 && !b1.IsFrozen)
        {
            b0.Color = a;
            b1.Color = bb;
        }
        else
        {
            res["WindowBg"] = CreateChecker(a, bb);
        }

        var stops = (dark ? WoodDark : WoodLight).Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray();
        if (res["BarBg"] is LinearGradientBrush lg && !lg.IsFrozen && lg.GradientStops.Count == stops.Length && !lg.GradientStops.IsFrozen)
        {
            for (var i = 0; i < stops.Length; i++) lg.GradientStops[i].Color = stops[i];
        }
        else
        {
            res["BarBg"] = CreateWood(stops);
        }
    }

    private static DrawingBrush CreateChecker(Color a, Color b)
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(a), null, Geometry.Parse("M0,0 H64 V64 H0 Z")));
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(b), null, Geometry.Parse("M0,0 H32 V32 H0 Z M32,32 H64 V64 H32 Z")));
        return new DrawingBrush(g)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 64, 64),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None,
        };
    }

    private static LinearGradientBrush CreateWood(Color[] colors)
    {
        double[] offs = { 0, 0.14, 0.14, 0.80, 0.80, 0.90, 0.90 };
        var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (var i = 0; i < colors.Length; i++) lg.GradientStops.Add(new GradientStop(colors[i], offs[i]));
        return lg;
    }
}
