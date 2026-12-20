using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using ThoseIdles.Services;
using ThoseIdles.ViewModels;

namespace ThoseIdles.Views;

/// <summary>Canais: as lives de todas as contas, com a Meta (o bônus que a live resgata sozinha) e os pontos.</summary>
public sealed class CanaisView : UserControl
{
    private readonly MainViewModel _vm;
    private readonly StackPanel _lista = new();

    public CanaisView(MainViewModel vm)
    {
        _vm = vm;
        var raiz = new StackPanel { Margin = new Thickness(28, 22, 28, 22), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var tit = new StackPanel { Orientation = Orientation.Horizontal };
        tit.Children.Add(new TextBlock { Text = "Canais", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = CartaoConta.Texto });
        raiz.Children.Add(tit);
        raiz.Children.Add(new TextBlock { Text = "Escolha a meta de cada live: quando os pontos do canal chegam no preço, o ThoseIdles resgata o bônus sozinho.", Foreground = CartaoConta.Fraco, FontSize = 13, Margin = new Thickness(0, 4, 0, 16), TextWrapping = TextWrapping.Wrap });
        raiz.Children.Add(CartaoConta.Caixa(_lista, new Thickness(0)));
        raiz.Children.Add(new TextBlock
        {
            Text = "Tocando: a live está aberta numa janela oculta e juntando pontos. Baú: o bônus de +50 pontos que a Twitch solta a cada ~15 min (o app pega sozinho).\n" +
                   "Resgatar sozinho pode contrariar os termos de uso da Twitch/Kick: o risco é da sua conta.",
            Foreground = CartaoConta.MaisFraco, FontSize = 12, Margin = new Thickness(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap,
        });
        // Ao lado: o histórico dos resgates.
        var hist = new StackPanel();
        var col = new StackPanel { Margin = new Thickness(0, 22, 28, 22), Width = 340, VerticalAlignment = VerticalAlignment.Top };
        col.Children.Add(new TextBlock { Text = "Resgates e baús", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = CartaoConta.Texto });
        col.Children.Add(new TextBlock { Text = "Bônus que o app tentou resgatar (e o resultado) e baús coletados, desde que abriu.", Foreground = CartaoConta.Fraco, FontSize = 12, Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap });
        col.Children.Add(CartaoConta.Caixa(hist, new Thickness(12, 8, 12, 8)));
        void Hist()
        {
            hist.Children.Clear();
            if (ResgateLog.Itens.Count == 0) hist.Children.Add(new TextBlock { Text = "Nenhuma tentativa ainda.", Foreground = CartaoConta.MaisFraco, FontSize = 12, Margin = new Thickness(0, 6, 0, 6) });
            foreach (var i in ResgateLog.Itens.Take(60))
            {
                var b = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
                var l1 = new DockPanel();
                var hora = new TextBlock { Text = i.Em.ToString("HH:mm"), Foreground = CartaoConta.MaisFraco, FontSize = 11 };
                DockPanel.SetDock(hora, Dock.Right); l1.Children.Add(hora);
                l1.Children.Add(new TextBlock { Text = $"{(i.Ok ? "✅" : "⚠️")} {i.Canal} · {(i.Kick ? "Kick" : "Twitch")}", Foreground = CartaoConta.Texto, FontSize = 12.5, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis });
                b.Children.Add(l1);
                b.Children.Add(new TextBlock { Text = i.Bonus, Foreground = CartaoConta.Fraco, FontSize = 11.5 });
                b.Children.Add(new TextBlock { Text = i.Resultado, Foreground = i.Ok ? CartaoConta.Verde : CartaoConta.Tk("Warning", "#E8B65D"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
                hist.Children.Add(new Border { Child = b, BorderBrush = CartaoConta.Borda, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 4) });
            }
        }
        Hist();
        System.Collections.Specialized.NotifyCollectionChangedEventHandler h = (_, _) => Dispatcher.BeginInvoke(Hist);
        ResgateLog.Itens.CollectionChanged += h;
        Unloaded += (_, _) => ResgateLog.Itens.CollectionChanged -= h;
        var duas = new DockPanel();
        DockPanel.SetDock(col, Dock.Right);
        duas.Children.Add(col); duas.Children.Add(raiz);
        Content = new ScrollViewer { Content = duas, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        foreach (var a in vm.Accounts) a.Session.Lives.CollectionChanged += (_, _) => Dispatcher.BeginInvoke(Montar);
        Montar();
    }

    private void Montar()
    {
        _lista.Children.Clear();
        var cab = Linha(new TextBlock { Text = "Canal", Foreground = CartaoConta.MaisFraco, FontSize = 12 },
                        new TextBlock { Text = "Meta", Foreground = CartaoConta.MaisFraco, FontSize = 12 },
                        new TextBlock { Text = "Pontos", Foreground = CartaoConta.MaisFraco, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right });
        _lista.Children.Add(cab);
        var algum = false;
        foreach (var a in _vm.Accounts)
            foreach (var l in a.Session.Lives.ToList())
            {
                algum = true;
                var canal = new DockPanel();
                var av = new Grid { Width = 32, Height = 32, Margin = new Thickness(0, 0, 12, 0) };
                av.Children.Add(new Ellipse { Fill = CartaoConta.Chip });
                var nome = l.IsKick ? l.Channel[BrowserSession.KickPrefix.Length..] : l.Channel;
                av.Children.Add(new TextBlock { Text = nome[..Math.Min(2, nome.Length)].ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = CartaoConta.Texto, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                av.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = l.IsKick ? CartaoConta.Tk("Kick", "#53E36D") : CartaoConta.Tk("Twitch", "#A970FF"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
                canal.Children.Add(av);
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                tx.Children.Add(new TextBlock { Text = $"{nome}  ·  {(l.IsKick ? "Kick" : "Twitch")}", Foreground = CartaoConta.Texto, FontSize = 13.5, FontWeight = FontWeights.Medium });
                var st = new TextBlock { Foreground = CartaoConta.MaisFraco, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
                st.SetBinding(TextBlock.TextProperty, new Binding(nameof(LiveTab.Status)) { Source = l });
                tx.Children.Add(st);
                canal.Children.Add(tx);

                var combo = new ComboBox { Width = 300, Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
                var sessao = a.Session;
                var montando = false;
                // Só as recompensas que o canal tem (lidas na página da live); antes de ler, só "Sem meta".
                void MontarCombo()
                {
                    montando = true;
                    combo.Items.Clear();
                    var rec = l.Recompensas;
                    combo.Items.Add(new ComboBoxItem { Content = rec is null ? "Sem meta (lendo as recompensas do canal…)" : rec.Count == 0 ? "Sem meta (o canal não tem bônus do PokeIdle)" : "Sem meta", Tag = null });
                    foreach (var b in BonusMeta.Todos.Where(b => rec?.Contains(b.Chave) == true))
                        combo.Items.Add(new ComboBoxItem { Content = l.IsKick ? $"Bônus +15% {b.Palavra}{(b.Horas > 1 ? $" ({b.Horas}h)" : "")}" : $"Bônus +15% {b.Palavra}{(b.Horas > 1 ? $" ({b.Horas}h)" : "")} — {b.CustoTwitch:N0}", Tag = b.Chave });
                    combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == l.Meta) ?? combo.Items[0];
                    montando = false;
                }
                MontarCombo();
                System.ComponentModel.PropertyChangedEventHandler aoMudar = (_, e) => { if (e.PropertyName is nameof(LiveTab.Recompensas) or nameof(LiveTab.Meta)) combo.Dispatcher.BeginInvoke(MontarCombo); };
                l.PropertyChanged += aoMudar;
                combo.Unloaded += (_, _) => l.PropertyChanged -= aoMudar;
                combo.SelectionChanged += (_, _) => { if (!montando && combo.SelectedItem is ComboBoxItem it && (string?)it.Tag != l.Meta) sessao.SetLiveMeta(l, (string?)it.Tag); };

                var pts = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = CartaoConta.Texto, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                pts.SetBinding(TextBlock.TextProperty, new Binding(nameof(LiveTab.Pontos)) { Source = l, StringFormat = "{0:N0}", TargetNullValue = "—", ConverterCulture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR") });
                _lista.Children.Add(Linha(canal, combo, pts));
            }
        if (!algum) _lista.Children.Add(new TextBlock { Text = "Nenhuma live aberta. Abra lives pela faixa de cada conta (📺).", Foreground = CartaoConta.MaisFraco, Margin = new Thickness(16, 14, 16, 14) });
    }

    private static Border Linha(FrameworkElement a, FrameworkElement b, FrameworkElement c)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        Grid.SetColumn(b, 1); Grid.SetColumn(c, 2);
        b.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(a); g.Children.Add(b); g.Children.Add(c);
        return new Border { Child = g, Padding = new Thickness(16, 10, 16, 10), BorderBrush = CartaoConta.Borda, BorderThickness = new Thickness(0, 0, 0, 1) };
    }
}

/// <summary>Objetivos: tarefas diárias e semanais do jogador (marcar como feito), que voltam sozinhas na virada do dia / da semana.</summary>
public sealed class ObjetivosView : UserControl
{
    private readonly AppSettings _settings;
    private readonly Action _salvar;
    private bool _semanal;
    private readonly StackPanel _lista = new();
    private readonly Button _bDia = new(), _bSem = new();

    public static readonly string[] PadraoDiarias = { "Resgatar o passe de batalha", "Roletada grátis do Prey", "Votar no IdleHub", "Conferir poções, Auto Revive e voltar à hunt", "Capturar espécies novas para o Top Catch" };
    public static readonly string[] PadraoSemanais = { "Inscrição do Raid", "Inscrição do Showdown", "Gastar os Boss Tokens", "Conferir o Mercado" };

    public ObjetivosView(AppSettings settings, Action salvar)
    {
        _settings = settings; _salvar = salvar;
        if (_settings.Objetivos.Count == 0)
        {
            foreach (var t in PadraoDiarias) _settings.Objetivos.Add(new Objetivo { Texto = t });
            foreach (var t in PadraoSemanais) _settings.Objetivos.Add(new Objetivo { Texto = t, Semanal = true });
        }
        var raiz = new StackPanel { Margin = new Thickness(28, 22, 28, 22), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        raiz.Children.Add(new TextBlock { Text = "Objetivos", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = CartaoConta.Texto });
        raiz.Children.Add(new TextBlock { Text = "Diárias e semanais do jogo. As marcadas voltam sozinhas na virada do dia (00:00) e da semana (segunda-feira).", Foreground = CartaoConta.Fraco, FontSize = 13, Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap });
        var abas = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        abas.ColumnDefinitions.Add(new ColumnDefinition()); abas.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var (b, sem, col) in new[] { (_bDia, false, 0), (_bSem, true, 1) })
        {
            b.Style = (Style)Application.Current.Resources["BarButton"];
            b.Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 0 ? 4 : 0, 0);
            b.Click += (_, _) => { _semanal = sem; Montar(); };
            Grid.SetColumn(b, col); abas.Children.Add(b);
        }
        raiz.Children.Add(abas);
        raiz.Children.Add(CartaoConta.Caixa(_lista, new Thickness(14, 6, 14, 10)));
        Content = new ScrollViewer { Content = raiz, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Montar();
    }

    private static DateTime InicioDaSemana() { var d = DateTime.Today; return d.AddDays(-(((int)d.DayOfWeek + 6) % 7)); }
    private static bool Feito(Objetivo o) => o.FeitoEm is { } f && f >= (o.Semanal ? InicioDaSemana() : DateTime.Today);

    private void Montar()
    {
        var dia = _settings.Objetivos.Where(o => !o.Semanal).ToList();
        var sem = _settings.Objetivos.Where(o => o.Semanal).ToList();
        _bDia.Content = $"Diárias  {dia.Count(Feito)}/{dia.Count}";
        _bSem.Content = $"Semanais  {sem.Count(Feito)}/{sem.Count}";
        _bDia.Background = !_semanal ? CartaoConta.Tk("SurfaceHover", "#2E2E2E") : Brushes.Transparent;
        _bSem.Background = _semanal ? CartaoConta.Tk("SurfaceHover", "#2E2E2E") : Brushes.Transparent;
        _lista.Children.Clear();
        foreach (var o in _semanal ? sem : dia)
        {
            var d = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var apagar = new Button { Content = "✕", Width = 22, Height = 22, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = CartaoConta.MaisFraco, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Remover" };
            apagar.Click += (_, _) => { _settings.Objetivos.Remove(o); _salvar(); Montar(); };
            DockPanel.SetDock(apagar, Dock.Right); d.Children.Add(apagar);
            var cb = new CheckBox { IsChecked = Feito(o), Margin = new Thickness(0, 2, 10, 0), Template = Caixinha(), VerticalAlignment = VerticalAlignment.Center };
            cb.Click += (_, _) => { o.FeitoEm = cb.IsChecked == true ? DateTime.Now : null; _salvar(); Montar(); };
            d.Children.Add(cb);
            d.Children.Add(new TextBlock { Text = o.Texto, Foreground = Feito(o) ? CartaoConta.MaisFraco : CartaoConta.Texto, TextDecorations = Feito(o) ? TextDecorations.Strikethrough : null, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            _lista.Children.Add(d);
        }
        var novo = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var caixa = new TextBox { FontSize = 13 };
        var add = new Button { Content = "+ Adicionar tarefa", Style = (Style)Application.Current.Resources["BarButton"], Margin = new Thickness(8, 0, 0, 0) };
        void Adicionar() { if (caixa.Text.Trim() is { Length: > 0 } t) { _settings.Objetivos.Add(new Objetivo { Texto = t, Semanal = _semanal }); _salvar(); Montar(); } }
        add.Click += (_, _) => Adicionar();
        caixa.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Adicionar(); };
        DockPanel.SetDock(add, Dock.Right); novo.Children.Add(add); novo.Children.Add(caixa);
        _lista.Children.Add(novo);
    }

    /// <summary>Caixinha de marcar quadrada (o estilo padrão de CheckBox do app é o interruptor).</summary>
    private static ControlTemplate Caixinha()
    {
        var t = new ControlTemplate(typeof(CheckBox));
        var borda = new FrameworkElementFactory(typeof(Border));
        borda.SetValue(Border.WidthProperty, 18.0); borda.SetValue(Border.HeightProperty, 18.0);
        borda.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        borda.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
        borda.SetValue(Border.BorderBrushProperty, CartaoConta.Tk("TextMuted", "#737373"));
        borda.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        borda.Name = "bx";
        var marca = new FrameworkElementFactory(typeof(TextBlock));
        marca.SetValue(TextBlock.TextProperty, "\uE73E"); marca.SetValue(TextBlock.FontSizeProperty, 11.0);
        marca.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"));
        marca.SetValue(TextBlock.ForegroundProperty, CartaoConta.Tk("PrimaryForeground", "#171717"));
        marca.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); marca.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        marca.SetValue(VisibilityProperty, Visibility.Hidden); marca.Name = "mk";
        borda.AppendChild(marca);
        t.VisualTree = borda;
        var tr = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
        tr.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible, "mk"));
        tr.Setters.Add(new Setter(Border.BackgroundProperty, CartaoConta.Tk("Primary", "#FAFAFA"), "bx"));
        tr.Setters.Add(new Setter(Border.BorderBrushProperty, CartaoConta.Tk("Primary", "#FAFAFA"), "bx"));
        t.Triggers.Add(tr);
        return t;
    }
}
