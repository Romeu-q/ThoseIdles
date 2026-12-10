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
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly WebView2 _web = new();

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
                    if (uri.AbsolutePath.StartsWith("/api/jogador"))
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
            core.Navigate(Host);
        }
        catch (Exception ex) { LoggingService.Log.Info($"Montador PvP não abriu: {ex.Message}"); }
    }
}
