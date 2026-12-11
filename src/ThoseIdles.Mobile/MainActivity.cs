using System.Text.Json;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using ThoseIdles.Services;

namespace ThoseIdles.Mobile;

/// <summary>
/// Tela principal: a página oficial do jogo (layout mobile) da conta escolhida nas abas de cima.
/// Só a conta da tela usa a página; as outras — e todas quando o app sai da tela — ficam no modo
/// econômico do <see cref="EcoService"/>. A sessão passa de um para o outro, nunca os dois juntos.
/// </summary>
[Activity(Label = "@string/app_name", MainLauncher = true, LaunchMode = LaunchMode.SingleTask, Theme = "@android:style/Theme.Material.NoActionBar",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode,
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class MainActivity : Activity
{
    public const string Origem = "https://pokeidle.io";
    private const string UrlJogo = Origem + "/app";
    private const string UrlPonte = Origem + "/robots.txt"; // mesma origem, leve: para mexer no localStorage antes do jogo

    private WebView _web = null!;
    private LinearLayout _abas = null!;
    private TextView _status = null!;
    private TextView _alerta = null!;
    private int? _naPagina;        // conta cuja página está aberta agora
    private bool _trocando;
    private string? _injetarNaPonte;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        AppPaths.Root = FilesDir!.AbsolutePath;
        try { LoggingService.Initialize(System.IO.Path.Combine(AppPaths.Root, "logs")); } catch { }
        Window!.SetStatusBarColor(Cor("#09090B"));
        Window.SetNavigationBarColor(Cor("#09090B"));
        EcoService.CriarCanal(this);

        var raiz = new LinearLayout(this) { Orientation = Orientation.Vertical };
        raiz.SetBackgroundColor(Cor("#09090B"));

        var topo = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        topo.SetPadding(Dp(6), Dp(6), Dp(6), Dp(4));
        topo.SetGravity(GravityFlags.CenterVertical);
        _abas = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var rolagem = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        rolagem.AddView(_abas);
        topo.AddView(rolagem, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        var engrenagem = Botao("⚙", "#27272A");
        engrenagem.Click += (_, _) => Permissoes.Mostrar(this, AtualizarAlerta);
        topo.AddView(engrenagem);
        raiz.AddView(topo);

        _alerta = new TextView(this) { Visibility = ViewStates.Gone, TextSize = 13 };
        _alerta.SetTextColor(Cor("#FBBF24"));
        _alerta.SetBackgroundColor(Cor("#422006"));
        _alerta.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
        _alerta.Click += (_, _) => Permissoes.Mostrar(this, AtualizarAlerta);
        raiz.AddView(_alerta);

        _status = new TextView(this) { TextSize = 12 };
        _status.SetTextColor(Cor("#A1A1AA"));
        _status.SetPadding(Dp(10), 0, Dp(10), Dp(4));
        raiz.AddView(_status);

        _web = new WebView(this);
        var s = _web.Settings;
        s.JavaScriptEnabled = true;
        s.DomStorageEnabled = true;
        s.DatabaseEnabled = true;
        s.MediaPlaybackRequiresUserGesture = false;
        s.SetSupportZoom(false);
        ContaStore.UserAgent = s.UserAgentString ?? "";
        _web.SetBackgroundColor(Cor("#09090B"));
        _web.SetWebViewClient(new Cliente(this));
        _web.SetWebChromeClient(new WebChromeClient());
        raiz.AddView(_web, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));

        // Android 15 desenha o app por baixo da barra de status e da de navegação: deixa o espaço delas
        // (e o do teclado, para o chat do jogo não ficar escondido).
        raiz.SetOnApplyWindowInsetsListener(new Recuos());
        SetContentView(raiz);
        EcoService.Mudou += () => RunOnUiThread(PintarAbas);
        PintarAbas();

        if (!Permissoes.TudoOk(this)) Permissoes.Mostrar(this, AtualizarAlerta);
    }

    protected override async void OnStart()
    {
        base.OnStart();
        AtualizarAlerta();
        // As outras contas logadas seguem caçando enquanto esta está na tela.
        foreach (var c in ContaStore.Todas.Where(c => c.Logada && c.Slot != ContaStore.ContaNaTela))
            EcoService.Ligar(this, c.Slot);
        if (_naPagina is null) await AbrirContaAsync(ContaStore.ContaNaTela);
    }

    protected override async void OnStop()
    {
        base.OnStop();
        // Fora da tela, a página para; a conta vai para o modo econômico.
        if (_naPagina is int slot) await SairDaPaginaAsync(slot);
    }

    public override void OnBackPressed()
    {
        if (_web.CanGoBack()) _web.GoBack();
        else MoveTaskToBack(true); // não fecha: as contas seguem caçando
    }

    // ------------------------------------------------------------------ contas

    private async Task AbrirContaAsync(int slot)
    {
        if (_trocando) return;
        _trocando = true;
        try
        {
            if (_naPagina is int atual && atual != slot) await SairDaPaginaAsync(atual);
            ContaStore.ContaNaTela = slot;
            await EcoService.DesligarAsync(slot);
            var conta = ContaStore.Get(slot);
            // Antes de o jogo carregar, a página recebe a sessão desta conta (ou nenhuma, para logar).
            _injetarNaPonte = conta.Logada && conta.SessaoJson is { } sj
                ? $"localStorage.clear();localStorage.setItem('sessao',{JsonSerializer.Serialize(sj)});"
                  + (conta.DeviceId is { } d ? $"localStorage.setItem('id-dispositivo',{JsonSerializer.Serialize(d)});" : "")
                : "localStorage.clear();";
            _naPagina = slot;
            _web.LoadUrl(UrlPonte);
            PintarAbas();
        }
        finally { _trocando = false; }
    }

    private async Task SairDaPaginaAsync(int slot)
    {
        var json = await AvaliarAsync("JSON.stringify({s:localStorage.getItem('sessao'),d:localStorage.getItem('id-dispositivo')})");
        GuardarSessao(slot, json);
        _naPagina = null;
        _web.LoadUrl("about:blank"); // fecha a conexão da página antes de ligar o modo econômico
        await Task.Delay(300);
        EcoService.Ligar(this, slot);
        PintarAbas();
    }

    private static void GuardarSessao(int slot, string? jsonDoJs)
    {
        try
        {
            var bruto = jsonDoJs is null ? null : JsonSerializer.Deserialize<string>(jsonDoJs);
            if (string.IsNullOrEmpty(bruto)) return;
            using var doc = JsonDocument.Parse(bruto);
            var sessao = doc.RootElement.TryGetProperty("s", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            var dev = doc.RootElement.TryGetProperty("d", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            if (string.IsNullOrEmpty(sessao)) return;
            using var sdoc = JsonDocument.Parse(sessao);
            var nick = sdoc.RootElement.TryGetProperty("nick", out var n) ? n.GetString() : null;
            var token = sdoc.RootElement.TryGetProperty("token", out var t) ? t.GetString() : null;
            if (string.IsNullOrEmpty(nick) || string.IsNullOrEmpty(token)) return;
            var conta = ContaStore.Get(slot);
            conta.Nick = nick; conta.Token = token; conta.DeviceId = dev; conta.SessaoJson = sessao;
            ContaStore.Salvar();
        }
        catch (Exception ex) { LoggingService.Log.Warn($"[conta{slot}] não deu para guardar a sessão: {ex.Message}"); }
    }

    private void Pronta(string? url)
    {
        if (url is null) return;
        if (url.StartsWith(UrlPonte) && _injetarNaPonte is { } js)
        {
            _injetarNaPonte = null;
            _web.EvaluateJavascript(js, new Retorno(_ => RunOnUiThread(() => _web.LoadUrl(UrlJogo))));
        }
        else if (url.StartsWith(UrlJogo) && _naPagina is int slot)
        {
            // Depois de logar, guarda a sessão (para o modo econômico) sem esperar sair da conta.
            _ = Task.Delay(4000).ContinueWith(_ => RunOnUiThread(async () =>
            {
                if (_naPagina != slot) return;
                GuardarSessao(slot, await AvaliarAsync("JSON.stringify({s:localStorage.getItem('sessao'),d:localStorage.getItem('id-dispositivo')})"));
                PintarAbas();
            }));
        }
    }

    private void PintarAbas()
    {
        _abas.RemoveAllViews();
        foreach (var c in ContaStore.Todas)
        {
            var eco = EcoService.Cliente(c.Slot);
            var ponto = _naPagina == c.Slot ? "●" : eco?.State == EconomyState.Connected ? "◆" : c.Logada ? "○" : "+";
            var texto = $"{ponto} {(c.Logada ? c.Nick : $"Conta {c.Slot}")}";
            var b = Botao(texto, c.Slot == ContaStore.ContaNaTela ? "#7C3AED" : "#18181B");
            var slot = c.Slot;
            b.Click += async (_, _) => { if (slot != ContaStore.ContaNaTela || _naPagina is null) await AbrirContaAsync(slot); };
            b.LongClick += (_, _) => MenuDaConta(slot);
            _abas.AddView(b);
        }
        var ligadas = ContaStore.Todas.Select(c => (c, e: EcoService.Cliente(c.Slot))).Where(x => x.e is not null).ToList();
        _status.Text = ligadas.Count == 0 ? "● na tela   ◆ caçando em segundo plano   (segure uma aba para opções)"
            : "Em segundo plano: " + string.Join(" · ", ligadas.Select(x =>
                $"{x.c.Nick}: {(x.e!.State == EconomyState.Connected ? "caçando" : x.e.State == EconomyState.Failed ? "parou" : "conectando")} ({x.e.Stats.Capturas} capt.)"));
    }

    private void MenuDaConta(int slot)
    {
        var c = ContaStore.Get(slot);
        var itens = new List<string>
        {
            c.CacarEmSegundoPlano ? "✓ Caçar em segundo plano" : "Caçar em segundo plano (desligado)",
            "Sair desta conta (esquecer a sessão)",
        };
        new AlertDialog.Builder(this).SetTitle(c.Logada ? $"Conta {slot}: {c.Nick}" : $"Conta {slot}")!
            .SetItems(itens.ToArray(), async (_, e) =>
            {
                if (e.Which == 0)
                {
                    c.CacarEmSegundoPlano = !c.CacarEmSegundoPlano; ContaStore.Salvar();
                    if (!c.CacarEmSegundoPlano) await EcoService.DesligarAsync(slot);
                    else if (_naPagina != slot) EcoService.Ligar(this, slot);
                }
                else
                {
                    await EcoService.DesligarAsync(slot);
                    c.Nick = c.Token = c.DeviceId = c.SessaoJson = null; ContaStore.Salvar();
                    if (_naPagina == slot) { _naPagina = null; await AbrirContaAsync(slot); }
                }
                PintarAbas();
            })!.Show();
    }

    private void AtualizarAlerta()
    {
        var ok = Permissoes.TudoOk(this);
        _alerta.Visibility = ok ? ViewStates.Gone : ViewStates.Visible;
        _alerta.Text = "⚠ O Android pode pausar as contas em segundo plano. Toque para liberar.";
    }

    // ------------------------------------------------------------------ utilidades

    private Task<string?> AvaliarAsync(string js)
    {
        var tcs = new TaskCompletionSource<string?>();
        try { _web.EvaluateJavascript(js, new Retorno(v => tcs.TrySetResult(v))); }
        catch { tcs.TrySetResult(null); }
        return Task.WhenAny(tcs.Task, Task.Delay(3000)).ContinueWith(t => tcs.Task.IsCompleted ? tcs.Task.Result : null);
    }

    private Button Botao(string texto, string fundo)
    {
        var b = new Button(this) { Text = texto, TextSize = 13 };
        b.SetAllCaps(false);
        b.SetTextColor(Color.White);
        b.SetBackgroundColor(Cor(fundo));
        b.SetPadding(Dp(12), Dp(4), Dp(12), Dp(4));
        b.SetMinHeight(Dp(36)); b.SetMinimumHeight(Dp(36));
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(38)) { MarginEnd = Dp(6) };
        b.LayoutParameters = lp;
        return b;
    }

    public int Dp(int v) => (int)(v * Resources!.DisplayMetrics!.Density);
    public static Color Cor(string hex) => Color.ParseColor(hex);

    private sealed class Recuos : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            int topo, baixo, esq, dir;
            if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.R)
            {
                var barras = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                var teclado = insets.GetInsets(WindowInsets.Type.Ime());
                topo = barras.Top; esq = barras.Left; dir = barras.Right; baixo = Math.Max(barras.Bottom, teclado.Bottom);
            }
            else
            {
#pragma warning disable CS0618
                topo = insets.SystemWindowInsetTop; baixo = insets.SystemWindowInsetBottom; esq = insets.SystemWindowInsetLeft; dir = insets.SystemWindowInsetRight;
#pragma warning restore CS0618
            }
            v.SetPadding(esq, topo, dir, baixo);
            return insets;
        }
    }

    private sealed class Retorno : Java.Lang.Object, IValueCallback
    {
        private readonly Action<string?> _f;
        public Retorno(Action<string?> f) => _f = f;
        public void OnReceiveValue(Java.Lang.Object? value) => _f(value?.ToString());
    }

    private sealed class Cliente : WebViewClient
    {
        private readonly MainActivity _a;
        public Cliente(MainActivity a) => _a = a;
        public override void OnPageFinished(WebView? view, string? url) { base.OnPageFinished(view, url); _a.Pronta(url); }

        // Links de fora do jogo abrem no navegador do celular.
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            var u = request?.Url;
            if (u is null || u.Host is "pokeidle.io" or "www.pokeidle.io" || u.Scheme is "about" or "data" or "blob") return false;
            try { _a.StartActivity(new Intent(Intent.ActionView, u)); } catch { }
            return true;
        }
    }
}
