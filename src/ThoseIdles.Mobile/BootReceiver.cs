using Android.Content;
using ThoseIdles.Services;

namespace ThoseIdles.Mobile;

/// Celular ligou (ou o app foi atualizado): as contas logadas voltam a caçar sozinhas.
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced })]
public sealed class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        AppPaths.Root = context.FilesDir!.AbsolutePath;
        try { LoggingService.Initialize(System.IO.Path.Combine(AppPaths.Root, "logs")); } catch { }
        EcoService.CriarCanal(context);
        if (string.IsNullOrEmpty(ContaStore.UserAgent))
            ContaStore.UserAgent = Android.Webkit.WebSettings.GetDefaultUserAgent(context) ?? "";
        foreach (var c in ContaStore.Todas.Where(c => c.Logada && c.CacarEmSegundoPlano))
            EcoService.Ligar(context, c.Slot);
    }
}
