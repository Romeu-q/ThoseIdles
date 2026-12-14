using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ThoseIdles.Services;

namespace ThoseIdles.Views;

/// <summary>
/// O cartão de uma conta (o mesmo no Resumo e no Relatório flutuante): status, shinies vistos/capturados, drops raros,
/// mochila (pokébolas, poções e reviver com quantidade), o Pokémon em campo e a hunt; no modo completo, também o Treinador
/// (XP, ouro e abates, com o ritmo por hora), o tempo de sessão e o lucro.
/// </summary>
public static class CartaoConta
{
    internal static readonly Brush Card = Cor("#15171A"), Borda = Cor("#25282D"), Fraco = Cor("#9BA1A9"), MaisFraco = Cor("#7A8088"),
        Texto = Cor("#ECEDEF"), Verde = Cor("#4CC38A"), Chip = Cor("#25282D"), Ouro = Cor("#F0B429");

    private static FrameworkElement CaixaRarosOutland(IReadOnlyList<(string Nome, int Id, int Qtd)> raros)
    {
        var caixa = new Border
        {
            Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#1D1910"), (Color)ColorConverter.ConvertFromString("#15171A"), 90),
            BorderBrush = Cor("#6B5228"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 2, 0, 8),
        };
        var pilha = new StackPanel();
        var titulo = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var total = new TextBlock { Text = raros.Count == 0 ? "" : $"{N(raros.Sum(r => r.Qtd))} no total", Foreground = MaisFraco, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(total, Dock.Right); titulo.Children.Add(total);
        titulo.Children.Add(new TextBlock { Text = "💎 Drops raros", Foreground = Cor("#E2BC7C"), FontWeight = FontWeights.SemiBold, FontSize = 12.5 });
        pilha.Children.Add(titulo);
        if (raros.Count == 0)
            pilha.Children.Add(new TextBlock { Text = "Nenhum ainda nesta sessão — eles aparecem aqui assim que caírem.", Foreground = MaisFraco, FontSize = 11 });
        var grade = new WrapPanel();
        foreach (var r in raros)
        {
            var tile = new Border { Background = Cor("#25282D"), CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 4, 8, 4), Margin = new Thickness(0, 0, 6, 6), ToolTip = $"{r.Nome}: {N(r.Qtd)}" };
            var linha = new StackPanel { Orientation = Orientation.Horizontal };
            var icone = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(6), Background = Cor("#15171A"), Margin = new Thickness(0, 0, 7, 0) };
            if (ItemIcones.Url(r.Nome, r.Id) is { } url)
            {
                try
                {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit(); bmp.UriSource = new Uri(url); bmp.DecodePixelWidth = 64; bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bmp.EndInit();
                    var img = new Image { Source = bmp, Width = 26, Height = 26, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
                    icone.Child = img;
                }
                catch { icone.Child = new TextBlock { Text = r.Id == 70018 ? "🦴" : "💎", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }
            }
            else icone.Child = new TextBlock { Text = r.Id == 70018 ? "🦴" : "💎", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            linha.Children.Add(icone);
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(new TextBlock { Text = $"×{N(r.Qtd)}", Foreground = Texto, FontWeight = FontWeights.Bold, FontSize = 13 });
            txt.Children.Add(new TextBlock { Text = r.Nome, Foreground = Fraco, FontSize = 10.5 });
            linha.Children.Add(txt);
            tile.Child = linha;
            grade.Children.Add(tile);
        }
        pilha.Children.Add(grade);
        caixa.Child = pilha;
        return caixa;
    }

    public static Brush Cor(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }

    private static string N(double v) => v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    public static FrameworkElement Montar(BrowserSession s, bool completo, Action<int>? abrir = null)
    {
        var st = s.Stats; var g = s.Game;
        var nome = string.IsNullOrWhiteSpace(s.Account.DisplayName) ? $"Conta {s.Slot}" : s.Account.DisplayName;
        var conectada = s.IsRunning && g.Recebeu;
        var raiz = new StackPanel();

        // Cabeçalho
        var cab = new DockPanel();
        var estado = new TextBlock { Text = !s.IsRunning ? "Fechada" : !g.Recebeu ? "Esperando o login" : s.IsEconomy ? "PokeIdle · modo leve" : "PokeIdle · conectada", Foreground = MaisFraco, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(estado, Dock.Right); cab.Children.Add(estado);
        var t = new StackPanel { Orientation = Orientation.Horizontal };
        t.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = conectada ? Verde : MaisFraco, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        var tNome = new TextBlock { Text = nome, FontWeight = FontWeights.SemiBold, FontSize = completo ? 16 : 13.5, Foreground = Texto };
        if (abrir is not null && s.IsRunning)
        {
            tNome.Cursor = System.Windows.Input.Cursors.Hand;
            tNome.ToolTip = "Abrir o jogo desta conta (as outras seguem no modo leve)";
            tNome.MouseEnter += (_, _) => tNome.TextDecorations = TextDecorations.Underline;
            tNome.MouseLeave += (_, _) => tNome.TextDecorations = null;
            tNome.MouseLeftButtonUp += (_, _) => abrir(s.Slot);
        }
        t.Children.Add(tNome);
        cab.Children.Add(t);
        raiz.Children.Add(cab);

        // Rank PvP da temporada (Tracker público). No cartão grande ele vai para a coluna do treinador.
        var (rank, semRank) = PvpRankService.Obter(g.Nick);
        if (!completo && (rank is not null || semRank)) raiz.Children.Add(LinhaPvp(rank));

        // Shinies e drops raros
        var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        chips.Children.Add(Pilula($"👁 {st.ShiniesVistos} shiny vistos"));
        if (st.ShiniesCapturados > 0) chips.Children.Add(Pilula($"✨ {st.ShiniesCapturados} capturado{(st.ShiniesCapturados == 1 ? "" : "s")}"));
        var drops = st.Drops(false);
        chips.Children.Add(Pilula($"🎯 {N(st.Capturas)} capturas"));
        chips.Children.Add(Pilula($"📦 {N(drops.Sum(d => d.Qtd))} drops"));
        raiz.Children.Add(chips);
        // Bônus de XP: o total e cada parcela com ícone e porcentagem.
        if (g.BonusXp() is { } bx)
        {
            static string P(double m) => $"+{Math.Round((m - 1) * 100):0}%";
            var linhaB = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var rotB = new TextBlock { Text = "Bônus XP", Foreground = MaisFraco, FontSize = 11.5, Margin = new Thickness(0, 4, 10, 0) };
            DockPanel.SetDock(rotB, Dock.Left); linhaB.Children.Add(rotB);
            var wb = new WrapPanel();
            var total = Pilula(Math.Abs(bx.Treinador - bx.Pokemon) < 1e-6 ? $"Total {P(bx.Treinador)}" : $"Total {P(bx.Treinador)} treinador · {P(bx.Pokemon)} Pokémon", true);
            total.Background = Cor("#4A3A1C"); total.ToolTip = "Bônus de XP que o servidor aplica agora (as parcelas se multiplicam)";
            wb.Children.Add(total);
            foreach (var pt in bx.Partes)
            {
                var (icone, nomeB) = IconeBonus(pt.Id);
                var val = Math.Abs(pt.Treinador - pt.Pokemon) < 1e-6 ? P(pt.Treinador) : pt.Pokemon == 1 ? $"{P(pt.Treinador)} treinador" : pt.Treinador == 1 ? $"{P(pt.Pokemon)} Pokémon" : $"{P(pt.Treinador)}/{P(pt.Pokemon)}";
                var chip = Pilula($"{icone} {nomeB} {val}");
                chip.ToolTip = pt.Resta is { } r ? $"{nomeB}: acaba em {(r.TotalHours >= 24 ? $"{r.TotalDays:0.#} dias" : r.TotalHours >= 1 ? $"{(int)r.TotalHours} h {r.Minutes:00} min" : $"{r.Minutes} min")}" : nomeB;
                wb.Children.Add(chip);
            }
            linhaB.Children.Add(wb);
            raiz.Children.Add(linhaB);
        }
        // Caixa dos drops raros da Outland, com o ícone de cada item
        var rarosSessao = st.RarosComId();
        if (rarosSessao.Count > 0 || g.HuntAtual is { Outland: true })
            raiz.Children.Add(CaixaRarosOutland(rarosSessao));
        var semRaro = drops.Count(d => !d.Raro);
        if (semRaro > 0) raiz.Children.Add(new TextBlock { Text = $"+{semRaro} drop{(semRaro == 1 ? "" : "s")} comum{(semRaro == 1 ? "" : "ns")}: {string.Join(", ", drops.Where(d => !d.Raro).Take(5).Select(d => $"{d.Nome} {N(d.Qtd)}"))}", Foreground = MaisFraco, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 0, 0, 6) });

        // Mochila
        var moch = new WrapPanel();
        foreach (var b in g.CatalogoBolas) { var q = g.Balls(b.Id); if (q > 0) moch.Children.Add(Pilula($"{Curto(b.Nome)} {N(q)}", true)); }
        var nomes = g.CatalogoMarket.ToDictionary(i => i.Id, i => i.Nome);
        foreach (var id in g.PotionIds.Concat(g.ReviveIds).Distinct()) { var q = g.Items(id); if (q > 0) moch.Children.Add(Pilula($"{Curto(nomes.GetValueOrDefault(id, $"item {id}"))} {N(q)}", true)); }
        if (moch.Children.Count > 0)
        {
            var linha = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            var rot = new TextBlock { Text = "Mochila", Foreground = MaisFraco, FontSize = 11.5, Margin = new Thickness(0, 4, 10, 0) };
            DockPanel.SetDock(rot, Dock.Left); linha.Children.Add(rot); linha.Children.Add(moch);
            raiz.Children.Add(linha);
        }

        // Pokémon em campo e hunt
        if (g.Ativo is { } p)
        {
            var sep = new Border { Height = 1, Background = Borda, Margin = new Thickness(0, 10, 0, 8) };
            raiz.Children.Add(sep);
            var (_, xhT, _) = st.PorHoraNaHunt();
            var hT = Math.Max((DateTime.UtcNow - st.Inicio).TotalHours, 1e-6);
            Barra(raiz, "Pokémon", $"{p.Nome} · nível {N(p.Level)}", p.Xp, p.XpNivel, p.XpProximo, st.XpPokemonPorHora(), p.Level + 1, Verde);
            Barra(raiz, "Jogador", $"Treinador · nível {N(g.Level)}", g.Xp, g.XpNivel, g.XpProximo, xhT > 0 ? xhT : st.XpTreinador / hT, g.Level + 1, Cor("#D6A65A"));
            var hunt = g.HuntAtual is { } h ? $"{h.Nome} · nível {N(h.Nivel)}{(h.Outland ? " · Outland" : "")}" : g.NoSafari ? "Safari" : g.NoCentro ? "No Centro Pokémon" : "—";
            raiz.Children.Add(Linha("Caçando", hunt, false));

            // Melhor lugar para farmar (o mesmo ranking da aba Caçar)
            if (completo && s.PrecisaDoRanking()) _ = s.AtualizarRankingAsync();
            var top = s.MelhoresHunts.FirstOrDefault();
            var aqui = top is not null && top.Slug == g.HuntSlug;
            var txt = top is null ? (s.RankingCalculando ? "calculando…" : string.IsNullOrEmpty(s.RankingStatus) ? "ainda sem cálculo" : s.RankingStatus)
                : $"{top.Nome}{(top.Outland ? " · Outland" : "")} · nível {top.Nivel} · {top.XpH} XP/h{(aqui ? "  ✓ você já está aqui" : "")}";
            var melhor = new Border
            {
                Background = Cor(aqui ? "#0F2A1A" : "#1A1814"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 8, 0, 0),
            };
            var linhaM = new DockPanel();
            if (top is not null && !aqui && s.IsRunning)
            {
                var ir = new Button { Content = "▶ Ir pra hunt", Padding = new Thickness(10, 1, 10, 1), Margin = new Thickness(8, 0, 0, 0), Style = (Style)Application.Current.FindResource("PrimaryButton"), Effect = null, MinHeight = 24, Cursor = System.Windows.Input.Cursors.Hand, FontSize = 11.5, ToolTip = $"Levar esta conta para {top.Nome}" };
                var slug = top.Slug;
                ir.Click += async (_, _) => { ir.IsEnabled = false; ir.Content = "indo…"; try { await s.IrCacarAsync(slug); } finally { ir.Content = "▶ Ir pra hunt"; ir.IsEnabled = true; } };
                DockPanel.SetDock(ir, Dock.Right); linhaM.Children.Add(ir);
            }
            linhaM.Children.Add(new TextBlock { Text = $"📍 Melhor lugar pra farmar: {txt}", FontSize = 11.5, Foreground = aqui ? Verde : Cor("#E2BC7C"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            melhor.Child = linhaM;
            raiz.Children.Add(melhor);
        }

        // Bot do Top Catch: liga e desliga (funciona com a página do jogo e no modo econômico).
        if (s.IsRunning || s.IsEconomy)
        {
            var linhaTc = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var bt = new Button
            {
                Content = s.TopCatchLigado ? "■ Desligar bot do Top Catch" : "▶ Ligar bot do Top Catch",
                Padding = new Thickness(10, 1, 10, 1), MinHeight = 24, FontSize = 11.5, Effect = null, Cursor = System.Windows.Input.Cursors.Hand,
                Style = (Style)Application.Current.FindResource(s.TopCatchLigado ? "PrimaryButton" : typeof(Button)),
                ToolTip = "Leva a conta às hunts com espécies que faltam no Top Catch da semana e joga a bola nos caídos delas.",
            };
            bt.Click += (_, _) =>
            {
                s.AlternarTopCatch();
                bt.Content = s.TopCatchLigado ? "■ Desligar bot do Top Catch" : "▶ Ligar bot do Top Catch";
                bt.Style = (Style)Application.Current.FindResource(s.TopCatchLigado ? "PrimaryButton" : typeof(Button));
            };
            DockPanel.SetDock(bt, Dock.Left); linhaTc.Children.Add(bt);
            linhaTc.Children.Add(new TextBlock { Text = s.TopCatchStatus, Margin = new Thickness(10, 0, 0, 0), FontSize = 11, Foreground = s.TopCatchLigado ? Verde : MaisFraco, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = s.TopCatchStatus });
            raiz.Children.Add(linhaTc);
        }

        if (!completo) return Caixa(raiz, new Thickness(14, 12, 14, 12));

        // Treinador, tempo e lucro (o cartão grande do Resumo)
        var (oh, xh, ah) = st.PorHoraNaHunt();
        var horas = Math.Max((DateTime.UtcNow - st.Inicio).TotalHours, 1e-6);
        var trein = new StackPanel();
        var cabT = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var bon = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in g.BonusAtivos().Take(4)) bon.Children.Add(Pilula(b.Nome));
        DockPanel.SetDock(bon, Dock.Right); cabT.Children.Add(bon);
        cabT.Children.Add(new TextBlock { Text = "Treinador", FontWeight = FontWeights.SemiBold, FontSize = 13.5, Foreground = Texto, VerticalAlignment = VerticalAlignment.Center });
        trein.Children.Add(cabT);
        trein.Children.Add(Grande("XP treinador", N(g.Xp), $"{N(xh > 0 ? xh : st.XpTreinador / horas)}/h"));
        trein.Children.Add(Grande("Gold", N(g.Gold), $"{N(oh > 0 ? oh : st.Ouro / horas)}/h"));
        trein.Children.Add(Grande("Pokémon abatidos", N(st.Abates), $"{N(ah > 0 ? ah : st.Abates / horas)}/h"));
        if (rank is not null || semRank) trein.Children.Add(GrandePvp(rank));

        var tempo = DateTime.UtcNow - st.Inicio;
        var rodape = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        rodape.ColumnDefinitions.Add(new ColumnDefinition()); rodape.ColumnDefinitions.Add(new ColumnDefinition());
        var c1 = Caixa(Rotulado("⏱ Tempo", $"{(int)tempo.TotalHours}:{tempo.Minutes:00}:{tempo.Seconds:00}", Texto), new Thickness(14, 10, 14, 10), Cor("#0F1113"));
        var c2 = Caixa(Rotulado("🏆 Lucro da sessão", N(st.Ouro), Verde), new Thickness(14, 10, 14, 10), Cor("#0F1113"));
        c1.Margin = new Thickness(0, 0, 6, 0); c2.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(c2, 1);
        rodape.Children.Add(c1); rodape.Children.Add(c2);

        var duas = new Grid();
        duas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        duas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var esq = Caixa(raiz, new Thickness(16, 14, 16, 14)); esq.Margin = new Thickness(0, 0, 10, 0);
        var dir = new StackPanel();
        dir.Children.Add(Caixa(trein, new Thickness(16, 12, 16, 12)));
        dir.Children.Add(rodape);
        Grid.SetColumn(dir, 1);
        duas.Children.Add(esq); duas.Children.Add(dir);
        return duas;
    }

    /// <summary>Cor do selo de cada faixa do PvP (pelo id do Tracker; o que não reconhecer fica neutro).</summary>
    private static Brush CorTier(string tier)
    {
        var t = tier.ToLowerInvariant();
        return Cor(t.Contains("challeng") ? "#F0CB86" : t.Contains("mestre") || t.Contains("master") ? "#C9A0F0" : t.Contains("diam") ? "#86B8F2"
            : t.Contains("plat") ? "#7FD1C7" : t.Contains("ouro") || t.Contains("gold") ? "#E9C46A" : t.Contains("prata") || t.Contains("silver") ? "#C3C7CE"
            : t.Contains("bronze") ? "#C98A5A" : "#9BA1A9");
    }

    private static string DicaPvp(PvpRank r) =>
        $"Temporada atual do PvP (PokeIdle Tracker)\n{r.Nome}: {N(r.Pontos)} pontos (pico {N(r.Pico)})" +
        (r.Posicao is { } p ? $"\n{p}º no ranking" : "") +
        $"\n{N(r.Vitorias)} vitórias, {N(r.Derrotas)} derrotas ({(r.Vitorias + r.Derrotas > 0 ? (double)r.Vitorias / (r.Vitorias + r.Derrotas) : 0):P0})" +
        (r.Sequencia > 1 ? $"\nSequência de {r.Sequencia} vitórias" : "") + "\nAtualiza a cada 5 minutos.";

    private static Border SeloTier(PvpRank r)
    {
        var cor = CorTier(r.Tier + " " + r.Rotulo);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = cor, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = r.Nome, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = cor });
        return new Border { Background = Cor("#121417"), BorderBrush = Borda, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2, 9, 2), Child = sp, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
    }

    /// <summary>Linha compacta: "PvP  ● Challenger   8.086 pts  1º".</summary>
    private static FrameworkElement LinhaPvp(PvpRank? r)
    {
        var d = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var rot = new TextBlock { Text = "PvP", Foreground = MaisFraco, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(rot, Dock.Left); d.Children.Add(rot);
        if (r is null) { d.Children.Add(new TextBlock { Text = "sem partidas nesta temporada", Foreground = MaisFraco, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }); return d; }
        var dir = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        dir.Children.Add(new TextBlock { Text = $"{N(r.Pontos)} pts", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Texto, VerticalAlignment = VerticalAlignment.Center });
        if (r.Posicao is { } p) dir.Children.Add(new TextBlock { Text = $"{p}º", FontSize = 12, Foreground = Cor("#E2BC7C"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(dir, Dock.Right); d.Children.Add(dir);
        d.Children.Add(SeloTier(r));
        d.ToolTip = DicaPvp(r);
        return d;
    }

    /// <summary>Linha grande da coluna do treinador: pontos em destaque; faixa, posição e vitórias em volta.</summary>
    private static FrameworkElement GrandePvp(PvpRank? r)
    {
        var d = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var dir = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        dir.Children.Add(new TextBlock { Text = r is null ? "—" : N(r.Pontos), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Texto, HorizontalAlignment = HorizontalAlignment.Right });
        dir.Children.Add(new TextBlock
        {
            Text = r is null ? "sem partidas nesta temporada" : $"{(r.Posicao is { } p ? $"{p}º no ranking, " : "")}{N(r.Vitorias)} V / {N(r.Derrotas)} D",
            FontSize = 11, Foreground = MaisFraco, HorizontalAlignment = HorizontalAlignment.Right,
        });
        DockPanel.SetDock(dir, Dock.Right); d.Children.Add(dir);
        var esq = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        esq.Children.Add(new TextBlock { Text = "Pontos PvP", Foreground = Fraco, FontSize = 12.5 });
        if (r is not null) { var selo = SeloTier(r); selo.Margin = new Thickness(0, 4, 0, 0); esq.Children.Add(selo); d.ToolTip = DicaPvp(r); }
        d.Children.Add(esq);
        return new Border { BorderBrush = Borda, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 0, 6), Child = d };
    }

    /// <summary>Barra de XP com "faltam X XP · ~tempo para o nível N" embaixo.</summary>
    private static void Barra(StackPanel raiz, string rotulo, string valor, long? xp, long? ini, long? prox, double? porHora, long proxNivel, Brush cor)
    {
        raiz.Children.Add(Linha(rotulo, valor, true));
        double frac = 0; long falta = 0;
        if (xp is { } x && ini is { } a && prox is { } b && b > a) { frac = Math.Clamp((double)(x - a) / (b - a), 0, 1); falta = Math.Max(0, b - x); }
        var barra = new Grid { Height = 6, Margin = new Thickness(0, 5, 0, 3) };
        barra.Children.Add(new Border { Background = Chip, CornerRadius = new CornerRadius(3) });
        var cheio = new Grid(); cheio.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(frac, 0.001), GridUnitType.Star) }); cheio.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - frac, 0.001), GridUnitType.Star) });
        cheio.Children.Add(new Border { Background = cor, CornerRadius = new CornerRadius(3) });
        barra.Children.Add(cheio);
        raiz.Children.Add(barra);
        var resto = falta <= 0 ? "sem dados de XP ainda" : $"{frac:P0} · faltam {N(falta)} XP pro nível {N(proxNivel)}" + (porHora is > 0 ? $" · ~{Tempo(falta / porHora.Value)}" : "");
        raiz.Children.Add(new TextBlock { Text = resto, Foreground = MaisFraco, FontSize = 11, Margin = new Thickness(0, 0, 0, 8) });
    }

    private static string Tempo(double horas) => horas < 1 ? $"{Math.Max(1, (int)(horas * 60))} min" : horas < 48 ? $"{(int)horas} h {(int)(horas % 1 * 60):00} min" : $"{horas / 24:0.#} dias";

    private static (string Icone, string Nome) IconeBonus(string id) => id switch
    {
        "vip" => ("👑", "VIP"), "boostXp" => ("⚡", "XP Boost"), "boostPokexp" => ("🧪", "Boost Pokémon"),
        "guildBoost" => ("🛡", "Boost Guild"), "guild" => ("🏆", "Ranking Guild"), "twitch" => ("🟣", "Twitch"),
        "kick" => ("🟢", "Kick"), "atrasados" => ("🐢", "Atrasados"), "sacrificio" => ("🔥", "Sacrifício"),
        "evento" => ("🎉", "Evento"), "raid" => ("💥", "Raid"), "outros" => ("✨", "Outro bônus"), _ => ("✨", id),
    };

    private static string Curto(string nome) => nome.Replace("Poké Ball", "Poké").Replace(" Ball", "").Replace("Potion", "Pot.").Trim();

    internal static Border Caixa(UIElement filho, Thickness pad, Brush? fundo = null) => new()
    {
        Background = fundo ?? Card, BorderBrush = Borda, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = pad, Child = filho,
    };

    internal static Border Pilula(string t, bool forte = false) => new()
    {
        Background = Chip, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6),
        Child = new TextBlock { Text = t, FontSize = 11.5, Foreground = Texto, FontWeight = forte ? FontWeights.SemiBold : FontWeights.Normal },
    };

    private static FrameworkElement Linha(string rotulo, string valor, bool forte)
    {
        var d = new DockPanel();
        var v = new TextBlock { Text = valor, Foreground = forte ? Texto : Fraco, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        DockPanel.SetDock(v, Dock.Right); d.Children.Add(v);
        d.Children.Add(new TextBlock { Text = rotulo, Foreground = forte ? Texto : MaisFraco, FontSize = 12, FontWeight = forte ? FontWeights.SemiBold : FontWeights.Normal });
        return d;
    }

    private static FrameworkElement Grande(string rotulo, string valor, string porHora)
    {
        var d = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var dir = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        dir.Children.Add(new TextBlock { Text = valor, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Texto, HorizontalAlignment = HorizontalAlignment.Right });
        dir.Children.Add(new TextBlock { Text = porHora, FontSize = 11, Foreground = MaisFraco, HorizontalAlignment = HorizontalAlignment.Right });
        DockPanel.SetDock(dir, Dock.Right); d.Children.Add(dir);
        d.Children.Add(new TextBlock { Text = rotulo, Foreground = Fraco, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        return new Border { BorderBrush = Borda, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 0, 6), Child = d };
    }

    private static FrameworkElement Rotulado(string rotulo, string valor, Brush cor)
    {
        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = rotulo, Foreground = Fraco, FontSize = 12 });
        s.Children.Add(new TextBlock { Text = valor, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = cor, Margin = new Thickness(0, 2, 0, 0) });
        return s;
    }
}
