using System.IO;
using System.Net.Http;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using ThoseIdles.Services;

namespace ThoseIdles.Views;

/// Montador de time PvP: a página roda num WebView2 em https://montador.thoseidles e a busca
/// por nick é feita pelo próprio app (HttpClient), então não esbarra no bloqueio de CORS do site.
public sealed class MontadorPvpView : PaginaWebView
{
    public MontadorPvpView() : base("MontadorPvp.html") { }
}

public class PaginaWebView : Border
{
    private const string Host = "https://montador.thoseidles/";
    private static readonly HttpClient Http = CriarHttp();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> Cache = new();
    private static HttpClient CriarHttp() { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("ThoseIdles"); h.DefaultRequestHeaders.Accept.ParseAdd("application/json"); return h; }
    private readonly WebView2 _web = new();

    /// Consulta do mercado do jogo (página, busca, só gemas) → JSON cru ou erro. Ligada pela janela principal.
    public static Func<int, string, bool, bool, string?, Task<(string? Json, string? Erro)>>? Mercado { get; set; }

    public static Func<Task<string?>>? Nick { get; set; }
    public static Func<long, Task<string?>>? VerAnuncio { get; set; }

    /// <summary>Garimpador P5 do Mercado PvP: achou um anúncio bom (id do anúncio, título, texto).</summary>
    public static event Action<long, string, string>? Garimpo;
    /// <summary>O garimpador está ligado (a janela do Mercado esconde em vez de fechar, para continuar olhando).</summary>
    public static bool GarimpoLigado { get; private set; }
    public static event Action<bool>? GarimpoEstadoMudou;

    private readonly string _recurso;
    public PaginaWebView(string recurso)
    {
        _recurso = recurso;
        Child = _web;
        Loaded += async (_, _) => await IniciarAsync();
    }

    private async Task IniciarAsync()
    {
        if (_web.CoreWebView2 is not null) return;
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(AppPaths.UserDataFolder, "montador"));
            await _web.EnsureCoreWebView2Async(env);
            var core = _web.CoreWebView2;
            core.AddWebResourceRequestedFilter(Host + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += async (_, e) =>
            {
                var def = e.GetDeferral();
                try
                {
                    var uri = new Uri(e.Request.Uri);
                    if (System.Text.RegularExpressions.Regex.IsMatch(uri.AbsolutePath, @"^/jogo/(assets/creatures[\w-]*\.json|shared/[\w-]+\.mjs)$"))
                    {
                        // Catálogo de espécies/golpes e módulos do jogo (para o simulador de luta), pelo mesmo endereço da página.
                        var caminho = uri.AbsolutePath["/jogo".Length..];
                        if (!Cache.TryGetValue(caminho, out var dados))
                        {
                            using var r = await Http.GetAsync("https://pokeidle.io" + caminho);
                            r.EnsureSuccessStatusCode();
                            dados = await r.Content.ReadAsByteArrayAsync();
                            Cache[caminho] = dados;
                            LoggingService.Log.Info($"Montador PvP: baixou {caminho} ({dados.Length / 1024} KB)");
                        }
                        var tipo = caminho.EndsWith(".mjs") ? "text/javascript" : "application/json";
                        e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(dados), 200, "OK", $"Content-Type: {tipo}; charset=utf-8");
                    }
                    else if (uri.AbsolutePath.StartsWith("/api/jogador"))
                    {
                        var nick = System.Web.HttpUtility.ParseQueryString(uri.Query)["nick"] ?? "";
                        var url = "https://pokeidle.io/tracker/api/jogador?nick=" + Uri.EscapeDataString(nick.Trim());
                        using var resp = await Http.GetAsync(url);
                        var corpo = await resp.Content.ReadAsByteArrayAsync();
                        e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(corpo), (int)resp.StatusCode,
                            resp.ReasonPhrase ?? "", "Content-Type: application/json; charset=utf-8");
                    }
                    else
                    {
                        using var s = typeof(PaginaWebView).Assembly.GetManifestResourceStream(_recurso)!;
                        var ms = new MemoryStream();
                        await s.CopyToAsync(ms);
                        ms.Position = 0;
                        e.Response = core.Environment.CreateWebResourceResponse(ms, 200, "OK", "Content-Type: text/html; charset=utf-8");
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Log.Info($"Montador PvP: {ex.Message}");
                    e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(), 502, "Erro", "Content-Type: text/plain");
                }
                finally { def.Complete(); }
            };
            core.WebMessageReceived += async (_, e) =>
            {
                int id = 0;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(e.WebMessageAsJson);
                    var raiz = doc.RootElement;
                    var tipoMsg = raiz.GetProperty("t").GetString();
                    if (tipoMsg == "mercado")
                    {
                        id = raiz.GetProperty("id").GetInt32();
                        var (json, erro) = Mercado is { } m
                            ? await m(raiz.GetProperty("pagina").GetInt32(), raiz.GetProperty("busca").GetString() ?? "", raiz.GetProperty("gemas").GetBoolean(), raiz.TryGetProperty("shiny", out var sh) && sh.ValueKind == System.Text.Json.JsonValueKind.True,
                                raiz.TryGetProperty("filtro", out var fl) && fl.ValueKind == System.Text.Json.JsonValueKind.Object ? fl.GetRawText() : null)
                            : (null, "Nenhuma conta disponível.");
                        core.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(new { id, ok = json is not null, corpo = json ?? "", erro = erro ?? "" }));
                        return;
                    }
                    if (tipoMsg == "nick")
                    {
                        id = raiz.GetProperty("id").GetInt32();
                        var nick = Nick is { } f ? await f() : null;
                        core.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(new { id, ok = true, corpo = nick ?? "", erro = "" }));
                        return;
                    }
                    if (tipoMsg == "anuncio")
                    {
                        id = raiz.GetProperty("id").GetInt32();
                        var erroAn = VerAnuncio is { } va ? await va(raiz.GetProperty("anuncio").GetInt64()) : "Nenhuma conta disponível.";
                        core.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(new { id, ok = erroAn is null, corpo = "", erro = erroAn ?? "" }));
                        // Abriu no jogo: a janela do Mercado sai da frente (ela fica sempre acima da janela principal).
                        if (erroAn is null && System.Windows.Window.GetWindow(this) is { } janela && janela != System.Windows.Application.Current.MainWindow)
                            janela.WindowState = System.Windows.WindowState.Minimized;
                        return;
                    }
                    if (tipoMsg == "garimpoEstado")
                    {
                        GarimpoLigado = raiz.TryGetProperty("ligado", out var lg) && lg.ValueKind == System.Text.Json.JsonValueKind.True;
                        GarimpoEstadoMudou?.Invoke(GarimpoLigado);
                        return;
                    }
                    if (tipoMsg == "garimpo")
                    {
                        var an = raiz.TryGetProperty("anuncio", out var av) && av.TryGetInt64(out var nId) ? nId : 0;
                        var tit = raiz.TryGetProperty("titulo", out var tv) ? tv.GetString() ?? "Garimpador" : "Garimpador";
                        var txt = raiz.TryGetProperty("texto", out var xv) ? xv.GetString() ?? "" : "";
                        LoggingService.Log.Info($"Garimpador: {tit} — {txt}");
                        Garimpo?.Invoke(an, tit, txt);
                        return;
                    }
                    if (tipoMsg != "api") return;
                    id = raiz.GetProperty("id").GetInt32();
                    var path = raiz.GetProperty("path").GetString() ?? "";
                    if (!path.StartsWith("/tracker/api/jogador?nick=")) throw new InvalidOperationException("pedido não permitido");
                    LoggingService.Log.Info($"Montador PvP: buscando {path}");
                    using var resp = await Http.GetAsync("https://pokeidle.io" + path);
                    var corpo = await resp.Content.ReadAsStringAsync();
                    LoggingService.Log.Info($"Montador PvP: resposta {(int)resp.StatusCode} ({corpo.Length} bytes)");
                    var ok = resp.IsSuccessStatusCode && corpo.TrimStart().StartsWith("{");
                    core.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(new { id, ok, corpo = ok ? corpo : "", erro = ok ? "" : $"o Tracker respondeu {(int)resp.StatusCode}" }));
                }
                catch (Exception ex)
                {
                    LoggingService.Log.Info($"Montador PvP: busca falhou — {ex.Message}");
                    if (id > 0) core.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(new { id, ok = false, corpo = "", erro = ex.Message }));
                }
            };
            core.Navigate(Host);
        }
        catch (Exception ex) { LoggingService.Log.Info($"Montador PvP não abriu: {ex.Message}"); }
    }
}
