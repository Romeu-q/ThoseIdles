using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Web.WebView2.Wpf;

namespace ThoseIdles.Views;

/// <summary>
/// O Deck (PokéIdle Hub, Tracker PvP e Tools) dentro da própria janela do ThoseIdles: em vez de abrir outra janela, a página
/// entra num painel com abas por cima da área das contas (as contas seguem rodando atrás). Cada página continua tendo o seu
/// objeto Window (nunca mostrado) para o resto do código: fechar a aba fecha esse Window, e o código dele limpa tudo.
/// </summary>
public static class DeckHost
{
    private static Grid? _area;          // onde as páginas ficam (uma visível por vez)
    private static StackPanel? _abas;    // as abas do topo do painel
    private static FrameworkElement? _painel;
    private static readonly List<(Window Win, WebView2 View, Border Aba)> _itens = new();

    public static bool Ativo => _area is not null;

    /// <summary>A janela principal registra o painel (chamado uma vez).</summary>
    public static void Registrar(FrameworkElement painel, StackPanel abas, Grid area, Button fecharTudo)
    {
        _painel = painel; _abas = abas; _area = area;
        fecharTudo.Click += (_, _) => { foreach (var i in _itens.ToList()) i.Win.Close(); };
        Atualizar();
    }

    /// <summary>Mostra a página do Deck no painel. Devolve false se não há painel (aí o chamador mostra a janela como antes).</summary>
    public static bool Mostrar(Window win, WebView2 wv)
    {
        if (_area is null || _abas is null) return false;
        win.Content = null;
        _area.Children.Add(wv);

        var texto = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis };
        texto.SetBinding(TextBlock.TextProperty, new Binding(nameof(Window.Title)) { Source = win });
        var fechar = new Button { Content = "✕", FontSize = 10, Width = 20, Height = 20, Margin = new Thickness(8, 0, 0, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.Gray, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Fechar" };
        fechar.Click += (_, _) => win.Close();
        var conteudo = new StackPanel { Orientation = Orientation.Horizontal };
        conteudo.Children.Add(texto); conteudo.Children.Add(fechar);
        var aba = new Border { Child = conteudo, Padding = new Thickness(12, 5, 6, 5), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 0), Cursor = System.Windows.Input.Cursors.Hand };
        aba.MouseLeftButtonUp += (_, _) => Selecionar(win);
        _abas.Children.Add(aba);
        _itens.Add((win, wv, aba));

        win.Closed += (_, _) =>
        {
            var i = _itens.FindIndex(x => x.Win == win);
            if (i < 0) return;
            _area.Children.Remove(_itens[i].View);
            _abas.Children.Remove(_itens[i].Aba);
            _itens.RemoveAt(i);
            Atualizar(_itens.LastOrDefault().Win);
        };
        Atualizar(win);
        return true;
    }

    /// <summary>Traz a página para a frente (no lugar do Activate() da janela antiga).</summary>
    public static void Selecionar(Window? win)
    {
        if (win is null) return;
        if (_itens.Any(x => x.Win == win)) Atualizar(win); else win.Activate();
    }

    private static Window? _atual;
    private static void Atualizar(Window? atual = null)
    {
        if (atual is not null) _atual = atual;
        if (_itens.All(x => x.Win != _atual)) _atual = _itens.LastOrDefault().Win;
        foreach (var (w, v, a) in _itens)
        {
            var sel = w == _atual;
            v.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
            a.Background = sel ? new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2A)) : Brushes.Transparent;
        }
        if (_painel is not null) _painel.Visibility = _itens.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
