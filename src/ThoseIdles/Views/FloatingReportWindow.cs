using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ThoseIdles.Services;
using ThoseIdles.ViewModels;

namespace ThoseIdles.Views;

/// <summary>
/// Relatório flutuante: janelinha por cima de tudo com os números de todas as contas (status, hunt, ouro/h, XP/h,
/// shinies e o cartão de cada conta), as lives da Twitch/Kick com os pontos e a RAM. Atualiza a cada 5 s.
/// "▭" vira uma faixa mini (uma linha por conta); "📌" liga/desliga ficar por cima.
/// </summary>
public sealed class FloatingReportWindow : Window
{
    private static FloatingReportWindow? _instance;

    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly StackPanel _corpo = new();
    private readonly TextBlock _titulo = new() { FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private bool _mini;

    private static readonly Brush Fundo = Cor("#18181B"), Cartao = Cor("#09090B"), Borda = Cor("#27272A"), Texto = Cor("#F2F2F5"), Fraco = Cor("#9AA0AC");

    public static void Toggle(MainViewModel vm)
    {
        if (_instance is { } w) { w.Close(); return; }
        _instance = new FloatingReportWindow(vm);
        _instance.Show();
    }

    private FloatingReportWindow(MainViewModel vm)
    {
        _vm = vm;
        Title = "ThoseIdles — Relatório";
        Width = 560; Height = 520; MinWidth = 260; MinHeight = 60;
        Topmost = true;
        WindowStyle = WindowStyle.ToolWindow;
        Background = Fundo;
        Foreground = Texto;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 16; Top = area.Top + 16;

        var mini = Botao("▭", "Faixa mini / relatório completo", () => { _mini = !_mini; Height = _mini ? 40 + 22 * _vm.Accounts.Count(a => a.Session.IsRunning) : 520; Atualizar(); });
        var fixar = Botao("📌", "Fixar por cima de tudo (liga/desliga)", () => Topmost = !Topmost);
        var topo = new DockPanel { Margin = new Thickness(10, 6, 6, 6) };
        DockPanel.SetDock(fixar, Dock.Right); DockPanel.SetDock(mini, Dock.Right);
        topo.Children.Add(fixar); topo.Children.Add(mini); topo.Children.Add(_titulo);

        var raiz = new DockPanel();
        DockPanel.SetDock(topo, Dock.Top);
        raiz.Children.Add(topo);
        raiz.Children.Add(new ScrollViewer { Content = _corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 0, 8, 8) });
        Content = raiz;

        _timer.Tick += (_, _) => Atualizar();
        Loaded += (_, _) => { Atualizar(); _timer.Start(); };
        Closed += (_, _) => { _timer.Stop(); if (_instance == this) _instance = null; };
    }

    private void Atualizar()
    {
        try
        {
            var abertas = _vm.Accounts.Where(a => a.Session.IsRunning).ToList();
            _titulo.Text = $"Relatório · {abertas.Count} de {_vm.Accounts.Count} online";
            _corpo.Children.Clear();

            if (_mini)
            {
                foreach (var a in abertas)
                {
                    var g = a.Session.Game; var st = a.Session.Stats;
                    var (o, x, _) = st.PorHoraNaHunt();
                    _corpo.Children.Add(Linha($"● {a.DisplayName}", $"{g.HuntAtual?.Nome ?? "—"} · {SummaryBuilder.Curto(o)} ouro/h · {SummaryBuilder.Curto(x)} XP/h", Cor(SummaryBuilder.Cores[(a.Session.Slot - 1) % 4])));
                }
                return;
            }

            // Cabeçalho: contas, RAM, Twitch e Kick.
            var cab = new StackPanel();
            cab.Children.Add(Linha($"{abertas.Count} contas abertas", _vm.MemoryText));
            foreach (var (nome, kick, cor) in new[] { ("Twitch", false, "#9146FF"), ("Kick", true, "#53FC18") })
            {
                var lives = _vm.Accounts.SelectMany(a => a.Session.Lives).Where(l => l.IsKick == kick).ToList();
                if (lives.Count == 0) continue;
                var pts = lives.Sum(l => l.Pontos ?? 0);
                cab.Children.Add(Linha($"● {nome}", $"{lives.Count} lives · {pts:N0} pontos · {string.Join(", ", lives.Select(l => l.Rotulo))}", Cor(cor)));
            }
            _corpo.Children.Add(Caixa(cab));

            var snap = SummaryBuilder.Build(_vm.Accounts.Select(a => a.Session), DailyTotals.Instance, _vm.VisibleAccounts);
            var grade = new WrapPanel();
            foreach (var row in snap.Linhas.Where(r => _vm.Accounts.FirstOrDefault(a => a.Session.Slot == r.Slot)?.Session.IsRunning == true))
            {
                var p = new StackPanel { Width = 250 };
                var cabC = new DockPanel();
                var status = new TextBlock { Text = row.Status, Foreground = Cor(row.StatusCor), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(status, Dock.Right);
                cabC.Children.Add(status);
                cabC.Children.Add(new TextBlock { Text = $"● {row.Conta}", Foreground = Cor(row.Cor), FontWeight = FontWeights.SemiBold });
                p.Children.Add(cabC);
                p.Children.Add(Linha("Hunt", $"{row.Hunt} · {row.Area}"));
                p.Children.Add(Linha("Ouro/h · XP/h", $"{row.OuroH} · {row.XpH}"));
                p.Children.Add(Linha("Abates/h · capturas", $"{row.AbatesH} · {row.Capturas}"));
                p.Children.Add(Linha("Shiny", row.Shiny));
                if (snap.Cartoes.FirstOrDefault(c => c.Slot == row.Slot) is { } cartao)
                    foreach (var l in cartao.Linhas) p.Children.Add(Linha(l.Rotulo, l.Valor, Cor(l.Cor)));
                if (snap.Outland.FirstOrDefault(o => o.Conta == row.Conta) is { } outl && outl.Itens.Length > 0)
                    p.Children.Add(Linha("Drops Outland", outl.Itens, Cor("#B58CFF")));
                grade.Children.Add(Caixa(p, new Thickness(0, 6, 6, 0)));
            }
            _corpo.Children.Add(grade);
        }
        catch (Exception ex) { LoggingService.Log.Info($"Relatório flutuante: {ex.Message}"); }
    }

    private static Brush Cor(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }

    private static FrameworkElement Linha(string rotulo, string valor, Brush? corRotulo = null)
    {
        var d = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        var r = new TextBlock { Text = rotulo, Foreground = corRotulo ?? Fraco, FontSize = 11.5, Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(r, Dock.Left);
        d.Children.Add(r);
        d.Children.Add(new TextBlock { Text = valor, Foreground = Texto, FontSize = 11.5, TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = valor });
        return d;
    }

    private static Border Caixa(UIElement filho, Thickness? margem = null) => new()
    {
        Background = Cartao, BorderBrush = Borda, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(10, 8, 10, 8), Margin = margem ?? new Thickness(0, 0, 0, 2), Child = filho,
    };

    private static Button Botao(string texto, string dica, Action acao)
    {
        var b = new Button { Content = texto, ToolTip = dica, Width = 28, Height = 24, Margin = new Thickness(4, 0, 0, 0), Background = Brushes.Transparent, Foreground = Texto, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
        b.Click += (_, _) => acao();
        return b;
    }
}
