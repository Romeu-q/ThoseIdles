using System.ComponentModel;
using System.Windows;
using ThoseIdles.Services;
using ThoseIdles.ViewModels;

namespace ThoseIdles;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Func<Task> _shutdown;
    private bool _closingDone;

    public MainWindow(MainViewModel vm, AppSettings settings, Func<Task> shutdown)
    {
        _settings = settings;
        _shutdown = shutdown;
        InitializeComponent();
        DataContext = vm;
        RestorePlacement();
        // Minimizada, nenhuma conta precisa ser desenhada (as flags do WebView2 impedem o Chromium de perceber sozinho).
        StateChanged += (_, _) => vm.SetMinimized(WindowState == WindowState.Minimized);
        _vm = vm;
        vm.IniciarFundo();
        CriarIconeDaBandeja();
        ThoseIdles.Views.DeckHost.Registrar(DeckPainel, DeckAbas, DeckArea, DeckFechar);
        PaginaFechar.Click += (_, _) => PaginaPainel.Visibility = Visibility.Collapsed;
        // O jogo (WebView2) desenha por cima de tudo: esconde a grade enquanto uma página ou o Deck está aberto.
        void Grade() => GradeHost.Visibility = PaginaPainel.IsVisible || DeckPainel.IsVisible || ConfigPainel.IsVisible ? Visibility.Hidden : Visibility.Visible;
        PaginaPainel.IsVisibleChanged += (_, _) => Grade();
        DeckPainel.IsVisibleChanged += (_, _) => Grade();
        ConfigPainel.IsVisibleChanged += (_, _) => Grade();
        // Atalhos que não são comando: Ctrl+K (ferramentas) e Ctrl+Espaço (abre a ilha).
        PreviewKeyDown += (_, e) =>
        {
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            if (e.Key == System.Windows.Input.Key.K) { AbrirFerramentas(); e.Handled = true; }
            else if (e.Key == System.Windows.Input.Key.Space) { Ilha.Abrir(); e.Handled = true; }
        };
        // Canais, Objetivos, Montador PvP, Gacha de ovo e Mercado PvP abrem numa janela flutuante (uma por página),
        // sem cobrir o jogo. Clicar de novo traz a janela já aberta para a frente.
        vm.AbrirPagina += qual =>
        {
            if (qual is null) return;
            // Já aberta (ou ESCONDIDA pelo garimpador/sniper, que seguem olhando): mostra e traz para a frente.
            if (_flutuantes.TryGetValue(qual, out var aberta)) { aberta.Show(); if (aberta.WindowState == WindowState.Minimized) aberta.WindowState = WindowState.Normal; aberta.Activate(); return; }
            object? conteudo = qual switch
            {
                "canais" => new ThoseIdles.Views.CanaisView(vm),
                "lives" => new ThoseIdles.Views.LivesView { DataContext = vm },
                "objetivos" => new ThoseIdles.Views.ObjetivosView(vm.Settings, vm.SalvarConfig),
                "pvp" => new ThoseIdles.Views.MontadorPvpView(),
                "ovo" => new ThoseIdles.Views.PaginaWebView("GachaOvo.html"),
                "mercado" => new ThoseIdles.Views.PaginaWebView("MercadoPvp.html"),
                _ => null,
            };
            if (conteudo is null) return;
            var titulo = qual switch { "canais" => "Canais e metas", "lives" => "Lives abertas", "pvp" => "Montador de time PvP", "ovo" => "Gacha de ovo shiny", "mercado" => "Mercado PvP (só consulta)", _ => "Objetivos" };
            var web = qual is "pvp" or "ovo" or "mercado";
            var janela = new Window
            {
                Title = "ThoseIdles — " + titulo,
                Content = conteudo,
                Width = web ? 1100 : 760, Height = web ? 760 : 620, MinWidth = 360, MinHeight = 240,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this, ShowInTaskbar = true,
                Background = (System.Windows.Media.Brush)FindResource("Background"),
                Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary"),
            };
            janela.Closed += (_, _) => _flutuantes.Remove(qual);
            // Com o garimpador ligado, fechar o Mercado só esconde a janela: ele continua olhando os anúncios.
            if (qual == "mercado")
                janela.Closing += (_, e) =>
                {
                    if (ForceExit || !ThoseIdles.Views.PaginaWebView.GarimpoLigado) return;
                    e.Cancel = true;
                    janela.Hide();
                    _vm.Notice = "Garimpador segue ligado em segundo plano (Mercado PvP escondido).";
                };
            _flutuantes[qual] = janela;
            janela.Show();
        };
        // Garimpador: som, aviso na ilha e notificação do Windows.
        ThoseIdles.Views.PaginaWebView.Garimpo += (anuncio, titulo, texto) => Dispatcher.Invoke(() =>
        {
            try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
            _vm.Notice = $"🔔 {titulo} — {texto}";
            _ultimoAnuncio = anuncio;
            try { _tray?.ShowBalloonTip(8000, titulo, texto + "\nClique para abrir o anúncio.", System.Windows.Forms.ToolTipIcon.Info); } catch { }
        });
        // Clicar na notificação abre o anúncio na tela de Mercado do jogo (a compra continua sendo sua).
        if (_tray is not null)
            _tray.BalloonTipClicked += async (_, _) =>
            {
                if (_ultimoAnuncio <= 0 || ThoseIdles.Views.PaginaWebView.VerAnuncio is not { } ver) return;
                Mostrar();
                var erro = await Dispatcher.Invoke(() => ver(_ultimoAnuncio));
                if (erro is not null) _vm.Notice = $"Não abriu o anúncio: {erro}";
            };
        // Garimpador ligado da última vez: abre o Mercado escondido para ele voltar a olhar.
        Loaded += async (_, _) =>
        {
            if (!_settings.GarimpadorAoIniciar) return;
            await Task.Delay(TimeSpan.FromSeconds(20)); // deixa as contas conectarem primeiro
            if (_flutuantes.ContainsKey("mercado")) return;
            vm.AbrirMercadoCommand.Execute(null);
            Activate(); // a janela do app volta para a frente
            await Task.Delay(TimeSpan.FromSeconds(6)); // a página carrega e liga o garimpador
            if (_flutuantes.TryGetValue("mercado", out var m) && ThoseIdles.Views.PaginaWebView.GarimpoLigado) m.Hide();
        };
        ThoseIdles.Views.PaginaWebView.GarimpoEstadoMudou += ligado =>
        {
            if (_settings.GarimpadorAoIniciar == ligado) return;
            _settings.GarimpadorAoIniciar = ligado;
            Dispatcher.Invoke(() => _vm.SalvarConfig());
        };
        // "Minimizar para a bandeja": minimizar esconde no ícone perto do relógio.
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && _settings.MinimizeToTray && _tray is not null)
            {
                Hide();
                _vm.Escondida = true;
            }
        };
    }

    private readonly MainViewModel _vm;
    private readonly Dictionary<string, Window> _flutuantes = new();
    private System.Windows.Forms.NotifyIcon? _tray;
    private long _ultimoAnuncio;
    private bool _avisouBandeja;

    /// <summary>Fechar de verdade (atualização, "Sair" da bandeja), sem só esconder.</summary>
    public static bool ForceExit { get; set; }

    private void CriarIconeDaBandeja()
    {
        try
        {
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Abrir o ThoseIdles", null, (_, _) => Mostrar());
            menu.Items.Add("Relatório flutuante", null, (_, _) => Dispatcher.Invoke(() => _vm.FloatingReportCommand.Execute(null)));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Sair (fecha as contas)", null, (_, _) => Dispatcher.Invoke(() => { ForceExit = true; Mostrar(); Close(); }));
            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
                Text = "ThoseIdles",
                ContextMenuStrip = menu,
                Visible = true,
            };
            _tray.DoubleClick += (_, _) => Mostrar();
            Closed += (_, _) => { if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); } };
        }
        catch (Exception ex) { LoggingService.Log.Info($"Ícone da bandeja não foi criado: {ex.Message}"); }
    }

    private void Mostrar()
    {
        Dispatcher.Invoke(() =>
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            _vm.Escondida = false;
            _vm.SetMinimized(false);
        });
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Barra de título escura (Windows 10 20H1+ / 11). Falha silenciosa em versões sem suporte.
        BarraEscura(this);
    }

    /// <summary>
    /// Barra de título escura com a cor do fundo do app (shadcn), borda neutra e cantos arredondados (Windows 11).
    /// Vale para qualquer janela; o App liga isto em TODAS as janelas (Cockpit da Rotom, Hub, login, páginas).
    /// </summary>
    internal static void BarraEscura(Window w)
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            var on = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
            var legenda = 0x000A0A0A; // COLORREF (0x00BBGGRR) de #0A0A0A (Background)
            DwmSetWindowAttribute(hwnd, 35, ref legenda, sizeof(int));
            var borda = 0x002A2A2A;   // #2A2A2A (BorderSubtle)
            DwmSetWindowAttribute(hwnd, 34, ref borda, sizeof(int));
            var texto = 0x00FAFAFA;   // #FAFAFA (TextPrimary)
            DwmSetWindowAttribute(hwnd, 36, ref texto, sizeof(int));
            var cantos = 2;           // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref cantos, sizeof(int));
        }
        catch { }
    }

    /// <summary>Liga a barra escura e o fundo do tema em toda janela que o app abrir (uma vez, no início).</summary>
    internal static void EstilizarTodasAsJanelas()
    {
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is not Window w) return;
            BarraEscura(w);
            if (w.Background is null || w.Background is System.Windows.Media.SolidColorBrush { Color: { R: 255, G: 255, B: 255 } })
                if (Application.Current?.TryFindResource("Background") is System.Windows.Media.Brush fundo) w.Background = fundo;
        }));
    }

    private void RestorePlacement()
    {
        var w = _settings.Window;
        Width = Math.Max(MinWidth, w.Width);
        Height = Math.Max(MinHeight, w.Height);
        if (w.Left is double left && w.Top is double top && double.IsFinite(left) && double.IsFinite(top))
        {
            // Só restaura posição se ela ainda cair dentro da área virtual da tela.
            var vsLeft = SystemParameters.VirtualScreenLeft;
            var vsTop = SystemParameters.VirtualScreenTop;
            if (left >= vsLeft - 50 && top >= vsTop - 50 &&
                left < vsLeft + SystemParameters.VirtualScreenWidth - 100 &&
                top < vsTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = left;
                Top = top;
            }
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        if (w.Maximized) WindowState = WindowState.Maximized;
    }

    private void SavePlacement()
    {
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (r.IsEmpty || !double.IsFinite(r.Left) || !double.IsFinite(r.Width)) return;
        _settings.Window.Left = r.Left;
        _settings.Window.Top = r.Top;
        _settings.Window.Width = r.Width;
        _settings.Window.Height = r.Height;
        _settings.Window.Maximized = WindowState == WindowState.Maximized;
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_closingDone)
        {
            base.OnClosing(e);
            return;
        }
        // "Continuar rodando ao fechar": o X só esconde (ícone perto do relógio); contas e lives seguem.
        if (!ForceExit && _settings.RunInBackground && _tray is not null)
        {
            e.Cancel = true;
            SavePlacement();
            Hide();
            _vm.Escondida = true;
            _vm.SetMinimized(true);
            if (!_avisouBandeja)
            {
                _avisouBandeja = true;
                _tray.ShowBalloonTip(4000, "ThoseIdles segue rodando", "As contas e as lives continuam. Clique duas vezes no ícone para abrir; para fechar de vez, botão direito → Sair.", System.Windows.Forms.ToolTipIcon.Info);
            }
            return;
        }
        // Encerramento assíncrono: fecha os WebView2 e espera o navegador sair antes de deixar a janela fechar.
        e.Cancel = true;
        SavePlacement();
        IsEnabled = false;
        try
        {
            await _shutdown();
        }
        catch (Exception ex)
        {
            LoggingService.Log.Error("Erro no encerramento", ex);
        }
        _closingDone = true;
        // Fora do OnClosing atual: se o encerramento terminou de forma síncrona (nenhuma conta
        // aberta), chamar Close() aqui dentro lançaria InvalidOperationException e a janela travaria.
        await Dispatcher.InvokeAsync(Close, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnSplitCommitted(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.SaveSettings();
    }

    private void OnDismissNotice(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.Notice = "";
    }

    private void OnFerramentas(object sender, RoutedEventArgs e) => AbrirFerramentas();

    private void AbrirFerramentas()
    {
        if (FerramentasBotao.ContextMenu is not { } menu) return;
        menu.PlacementTarget = FerramentasBotao;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Pílula da doca: mostra a conta grande (abre se estiver fechada).</summary>
    private void OnPilulaConta(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ThoseIdles.ViewModels.AccountViewModel a)
        {
            PaginaPainel.Visibility = Visibility.Collapsed;
            _vm.MostrarConta(a.Slot);
        }
    }

    private void OnContaClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ThoseIdles.ViewModels.AccountViewModel a)
        {
            PaginaPainel.Visibility = Visibility.Collapsed;
            if (a.IsRunning) _vm.AbrirConta(a.Slot); else a.ToggleOpenCommand.Execute(null);
        }
    }
}
