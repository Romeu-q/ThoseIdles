using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ThoseIdles.Services;
using ThoseIdles.ViewModels;

namespace ThoseIdles.Views;

/// <summary>
/// O topo do Resumo em forma de painel: "Tudo rodando" com os números grandes (contas, Twitch, Kick, shinies), e embaixo
/// três colunas — o cartão de cada conta (shinies, drops, mochila), o Monitor (CPU e RAM em arco, e para onde vai a memória)
/// e o Farming (pontos das lives e quem está tocando). Montado em código e refeito a cada atualização do Resumo.
/// </summary>
public sealed class ResumoPainel : UserControl
{
    private static readonly Brush Card = Cor("#18181B"), Borda = Cor("#27272A"), Fraco = Cor("#A1A1AA"), MaisFraco = Cor("#71717A"),
        Texto = Cor("#FAFAFA"), Verde = Cor("#22C55E"), Roxo = Cor("#8B5CF6"), Azul = Cor("#3B82F6"), Twitch = Cor("#9146FF"), Kick = Cor("#53FC18"),
        Chip = Cor("#27272A");

    public void Atualizar(MainViewModel vm, SummarySnapshot snap)
    {
        var abertas = vm.Accounts.Where(a => a.Slot <= vm.VisibleAccounts && a.Session.IsRunning).ToList();
        var lives = vm.Accounts.SelectMany(a => a.Session.Lives).ToList();
        var tw = lives.Where(l => !l.IsKick).ToList();
        var kk = lives.Where(l => l.IsKick).ToList();

        var raiz = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };

        // ---------------------------------------------------------------- topo: "Tudo rodando" + números
        var tudoOk = snap.Alertas.Count == 0 && abertas.Count > 0;
        var topo = new StackPanel();
        topo.Children.Add(new TextBlock { Text = abertas.Count == 0 ? "Nenhuma conta aberta" : tudoOk ? "Tudo rodando" : "Precisa de atenção", FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = Texto });
        topo.Children.Add(new TextBlock { Text = $"{abertas.Count} conta{S(abertas.Count)} aberta{S(abertas.Count)} · {lives.Count} live{S(lives.Count)} tocando", Foreground = Fraco, FontSize = 13, Margin = new Thickness(0, 4, 0, 16) });
        var nums = new WrapPanel();
        nums.Children.Add(Numero("Contas", abertas.Count.ToString(), $"de {vm.VisibleAccounts} abertas", Verde));
        nums.Children.Add(Numero("Twitch", tw.Count.ToString(), $"lives · {tw.Sum(l => l.Pontos ?? 0):N0} pts", Twitch));
        nums.Children.Add(Numero("Kick", kk.Count.ToString(), $"lives · {kk.Sum(l => l.Pontos ?? 0):N0} pts", Kick));
        nums.Children.Add(Numero("Shinies", snap.Totais.Shiny, "nesta sessão", Cor("#F0B429")));
        nums.Children.Add(Numero("Avisos", snap.Alertas.Count.ToString(), snap.Alertas.Count == 0 ? "tudo certo" : "veja abaixo", snap.Alertas.Count == 0 ? MaisFraco : Cor("#EF4444")));
        topo.Children.Add(nums);
        raiz.Children.Add(Caixa(topo, new Thickness(24, 22, 24, 22), Cor("#111113")));

        // ---------------------------------------------------------------- três colunas
        var grade = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 240 });

        // Resumo das contas
        var colContas = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        var cabC = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var btnRel = new Button { Content = "▣ Relatório flutuante", Style = (Style)Application.Current.Resources["BarButton"], Command = vm.FloatingReportCommand, Margin = new Thickness(0) };
        DockPanel.SetDock(btnRel, Dock.Right);
        cabC.Children.Add(btnRel);
        cabC.Children.Add(Titulo("Resumo das contas", $"{abertas.Count} de {vm.VisibleAccounts} abertas"));
        colContas.Children.Add(cabC);
        var cartoes = new UniformGrid2(2);
        foreach (var row in snap.Linhas.Where(r => r.Slot <= vm.VisibleAccounts))
        {
            var p = new StackPanel();
            var cab = new DockPanel();
            var st = new TextBlock { Text = row.Status, Foreground = MaisFraco, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(st, Dock.Right);
            cab.Children.Add(st);
            var nome = new StackPanel { Orientation = Orientation.Horizontal };
            nome.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = row.Ativa ? Verde : MaisFraco, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            nome.Children.Add(new TextBlock { Text = row.Conta, FontWeight = FontWeights.SemiBold, FontSize = 13.5, Foreground = Texto });
            cab.Children.Add(nome);
            p.Children.Add(cab);

            var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var shVistos = snap.Shinies.Count(x => x.Conta == row.Conta);
            var shCapt = snap.Shinies.Count(x => x.Conta == row.Conta && x.Capturado);
            chips.Children.Add(Pilula($"👁 {shVistos} shiny vistos"));
            if (shCapt > 0) chips.Children.Add(Pilula($"✨ {shCapt} capturado{S(shCapt)}"));
            if (snap.Outland.FirstOrDefault(o => o.Conta == row.Conta) is { } outl && outl.Itens.Length > 0)
                foreach (var item in outl.Itens.Split(new[] { " · ", ", " }, StringSplitOptions.RemoveEmptyEntries).Take(4)) chips.Children.Add(Pilula(item));
            p.Children.Add(chips);

            p.Children.Add(Linha("Hunt", $"{row.Hunt} · {row.Area}"));
            p.Children.Add(Linha("Ouro/h · XP/h", $"{row.OuroH} · {row.XpH}"));
            if (snap.Cartoes.FirstOrDefault(c => c.Slot == row.Slot) is { } cartao)
                foreach (var l in cartao.Linhas.Take(3)) p.Children.Add(Linha(l.Rotulo, l.Valor));
            cartoes.Add(Caixa(p, new Thickness(14, 12, 14, 12)));
        }
        colContas.Children.Add(cartoes.Painel);
        Grid.SetColumn(colContas, 0);
        grade.Children.Add(colContas);

        // Monitor
        var colMon = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        colMon.Children.Add(Titulo("Monitor", "ao vivo · a cada 5 s"));
        var mon = new StackPanel();
        var arcos = new Grid();
        arcos.ColumnDefinitions.Add(new ColumnDefinition());
        arcos.ColumnDefinitions.Add(new ColumnDefinition());
        var ramPc = PcRam();
        var ram = vm.UltimaRam;
        var a1 = Arco(vm.CpuPercent / 100, Roxo, $"{vm.CpuPercent:0.0}%", "CPU", $"de {Environment.ProcessorCount} núcleos");
        var a2 = Arco(ramPc > 0 ? (double)ram / ramPc : 0, Azul, MemoryMonitor.Format(ram), "RAM", ramPc > 0 ? $"{100.0 * ram / ramPc:0.0}% de {MemoryMonitor.Format(ramPc)}" : "");
        Grid.SetColumn(a2, 1);
        arcos.Children.Add(a1); arcos.Children.Add(a2);
        mon.Children.Add(arcos);
        if (vm.UltimaMemoria is { } m)
        {
            long contas = m.Accounts.Sum(g => g.PrivateWorkingSet), livesMem = m.Lives.Sum(g => g.PrivateWorkingSet), app = Math.Max(0, ram - contas - livesMem);
            var partes = new[] { ("Contas", contas, Cor("#F0B429")), ("Lives", livesMem, Twitch), ("App e navegador", app, Cor("#52525B")) };
            var total = Math.Max(1, partes.Sum(x => x.Item2));
            mon.Children.Add(new TextBlock { Text = "Para onde vai a memória", Foreground = Fraco, FontSize = 12, Margin = new Thickness(0, 14, 0, 6) });
            var barra = new Grid { Height = 8 };
            foreach (var (_, v, c) in partes) barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(v, 1), GridUnitType.Star) });
            for (var i = 0; i < partes.Length; i++)
            {
                var r = new Border { Background = partes[i].Item3, CornerRadius = new CornerRadius(i == 0 ? 4 : 0, i == partes.Length - 1 ? 4 : 0, i == partes.Length - 1 ? 4 : 0, i == 0 ? 4 : 0), Margin = new Thickness(0, 0, i < partes.Length - 1 ? 2 : 0, 0) };
                Grid.SetColumn(r, i); barra.Children.Add(r);
            }
            mon.Children.Add(barra);
            foreach (var (n, v, c) in partes)
            {
                var d = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                var val = new TextBlock { Text = MemoryMonitor.Format(v), Foreground = Texto, FontSize = 12 };
                DockPanel.SetDock(val, Dock.Right); d.Children.Add(val);
                d.Children.Add(new Rectangle { Width = 8, Height = 8, Fill = c, RadiusX = 2, RadiusY = 2, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                d.Children.Add(new TextBlock { Text = n, Foreground = Fraco, FontSize = 12 });
                mon.Children.Add(d);
            }
        }
        colMon.Children.Add(Caixa(mon, new Thickness(16, 14, 16, 14)));
        Grid.SetColumn(colMon, 1);
        grade.Children.Add(colMon);

        // Farming
        var colFarm = new StackPanel();
        colFarm.Children.Add(Titulo("Farming", ""));
        var farm = new StackPanel();
        var hoje = new Grid();
        hoje.ColumnDefinitions.Add(new ColumnDefinition()); hoje.ColumnDefinitions.Add(new ColumnDefinition());
        var h1 = Mini("Twitch", $"{tw.Sum(l => l.Pontos ?? 0):N0}", $"pontos · {tw.Sum(l => l.Baus)} baús", Twitch);
        var h2 = Mini("Kick", $"{kk.Sum(l => l.Pontos ?? 0):N0}", "pontos", Kick);
        Grid.SetColumn(h2, 1);
        hoje.Children.Add(h1); hoje.Children.Add(h2);
        farm.Children.Add(hoje);
        farm.Children.Add(new TextBlock { Text = $"Lives agora  {lives.Count}", Foreground = Fraco, FontSize = 12, Margin = new Thickness(0, 14, 0, 4) });
        if (lives.Count == 0) farm.Children.Add(new TextBlock { Text = "Nenhuma live aberta.", Foreground = MaisFraco, FontSize = 12 });
        foreach (var l in lives)
        {
            var d = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var plat = new TextBlock { Text = l.IsKick ? "K" : "T", Foreground = l.IsKick ? Kick : Twitch, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(plat, Dock.Right); d.Children.Add(plat);
            var av = new Grid { Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0) };
            av.Children.Add(new Ellipse { Fill = Chip });
            var nomeCanal = l.IsKick ? l.Channel[BrowserSession.KickPrefix.Length..] : l.Channel;
            av.Children.Add(new TextBlock { Text = nomeCanal[..Math.Min(2, nomeCanal.Length)].ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Texto, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            av.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = l.Healthy == false ? Cor("#EF4444") : Verde, Stroke = Card, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
            d.Children.Add(av);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = nomeCanal, Foreground = Texto, FontSize = 13 });
            t.Children.Add(new TextBlock { Text = $"Tocando · {(l.Pontos is { } pp ? $"{pp:N0} pts" : "lendo pontos…")}{(l.PodeResgatar ? " · dá para resgatar" : "")}", Foreground = l.PodeResgatar ? Cor("#F0B429") : MaisFraco, FontSize = 11.5 });
            d.Children.Add(t);
            farm.Children.Add(d);
        }
        colFarm.Children.Add(Caixa(farm, new Thickness(16, 14, 16, 14)));
        Grid.SetColumn(colFarm, 2);
        grade.Children.Add(colFarm);

        raiz.Children.Add(grade);
        Content = raiz;
    }

    // ---------------------------------------------------------------- peças

    private static string S(int n) => n == 1 ? "" : "s";

    private static Brush Cor(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }

    private static Border Caixa(UIElement filho, Thickness pad, Brush? fundo = null) => new()
    {
        Background = fundo ?? Card, BorderBrush = Borda, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = pad, Child = filho,
    };

    private static FrameworkElement Titulo(string t, string sub)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        s.Children.Add(new TextBlock { Text = t, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Texto, VerticalAlignment = VerticalAlignment.Center });
        if (sub.Length > 0) s.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = MaisFraco, Margin = new Thickness(10, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return s;
    }

    private static Border Numero(string rotulo, string valor, string legenda, Brush cor)
    {
        var s = new StackPanel();
        var r = new StackPanel { Orientation = Orientation.Horizontal };
        r.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = cor, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        r.Children.Add(new TextBlock { Text = rotulo, Foreground = Fraco, FontSize = 12.5 });
        s.Children.Add(r);
        s.Children.Add(new TextBlock { Text = valor, FontSize = 28, FontWeight = FontWeights.SemiBold, Foreground = Texto, Margin = new Thickness(0, 8, 0, 2) });
        s.Children.Add(new TextBlock { Text = legenda, Foreground = MaisFraco, FontSize = 11.5 });
        var b = Caixa(s, new Thickness(16, 12, 16, 12), Cor("#18181B"));
        b.Width = 160; b.Margin = new Thickness(0, 0, 12, 0);
        return b;
    }

    private static FrameworkElement Mini(string rotulo, string valor, string legenda, Brush cor)
    {
        var s = new StackPanel();
        var r = new StackPanel { Orientation = Orientation.Horizontal };
        r.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = cor, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        r.Children.Add(new TextBlock { Text = rotulo, Foreground = Fraco, FontSize = 12 });
        s.Children.Add(r);
        s.Children.Add(new TextBlock { Text = valor, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Texto, Margin = new Thickness(0, 4, 0, 0) });
        s.Children.Add(new TextBlock { Text = legenda, Foreground = MaisFraco, FontSize = 11 });
        return s;
    }

    private static Border Pilula(string t) => new()
    {
        Background = Chip, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6),
        Child = new TextBlock { Text = t, FontSize = 11.5, Foreground = Texto },
    };

    private static FrameworkElement Linha(string rotulo, string valor)
    {
        var d = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
        var r = new TextBlock { Text = rotulo, Foreground = MaisFraco, FontSize = 11.5, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(r, Dock.Left);
        d.Children.Add(r);
        d.Children.Add(new TextBlock { Text = valor, Foreground = Fraco, FontSize = 11.5, TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = valor });
        return d;
    }

    /// <summary>Arco de 270° (como um medidor) com o valor no meio.</summary>
    private static FrameworkElement Arco(double frac, Brush cor, string valor, string rotulo, string legenda)
    {
        frac = double.IsFinite(frac) ? Math.Clamp(frac, 0, 1) : 0;
        const double R = 40, C = 50;
        Geometry Trecho(double f)
        {
            double ini = 135, fim = 135 + 270 * Math.Max(f, 0.001);
            Point P(double g) => new(C + R * Math.Cos(g * Math.PI / 180), C + R * Math.Sin(g * Math.PI / 180));
            var fig = new PathFigure { StartPoint = P(ini) };
            fig.Segments.Add(new ArcSegment(P(fim), new Size(R, R), 0, fim - ini > 180, SweepDirection.Clockwise, true));
            return new PathGeometry(new[] { fig });
        }
        var g = new Grid { Width = 100, Height = 100, HorizontalAlignment = HorizontalAlignment.Center };
        g.Children.Add(new System.Windows.Shapes.Path { Data = Trecho(1), Stroke = Chip, StrokeThickness = 7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        if (frac > 0) g.Children.Add(new System.Windows.Shapes.Path { Data = Trecho(frac), Stroke = cor, StrokeThickness = 7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        var meio = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        meio.Children.Add(new TextBlock { Text = valor, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Texto, HorizontalAlignment = HorizontalAlignment.Center });
        meio.Children.Add(new TextBlock { Text = rotulo, FontSize = 10.5, Foreground = Fraco, HorizontalAlignment = HorizontalAlignment.Center });
        g.Children.Add(meio);
        var s = new StackPanel { Margin = new Thickness(4) };
        s.Children.Add(g);
        s.Children.Add(new TextBlock { Text = legenda, FontSize = 11, Foreground = MaisFraco, HorizontalAlignment = HorizontalAlignment.Center });
        return Caixa(s, new Thickness(6, 10, 6, 8), Cor("#111113"));
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MemStatus { public uint Len, Load; public ulong Total, Avail, TotPage, AvPage, TotVirt, AvVirt, AvExt; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemStatus m);
    private static long PcRam()
    {
        var m = new MemStatus { Len = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemStatus>() };
        return GlobalMemoryStatusEx(ref m) ? (long)m.Total : 0;
    }

    /// <summary>Grade de N colunas com margens entre os cartões.</summary>
    private sealed class UniformGrid2
    {
        public readonly Grid Painel = new();
        private readonly int _cols;
        private int _n;
        public UniformGrid2(int cols) { _cols = cols; for (var i = 0; i < cols; i++) Painel.ColumnDefinitions.Add(new ColumnDefinition()); }
        public void Add(FrameworkElement e)
        {
            int r = _n / _cols, c = _n % _cols;
            if (Painel.RowDefinitions.Count <= r) Painel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            e.Margin = new Thickness(0, 0, c < _cols - 1 ? 12 : 0, 12);
            Grid.SetRow(e, r); Grid.SetColumn(e, c);
            Painel.Children.Add(e);
            _n++;
        }
    }
}
