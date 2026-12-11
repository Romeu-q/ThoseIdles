using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net.Wifi;
using Android.OS;
using ThoseIdles.Services;

namespace ThoseIdles.Mobile;

/// <summary>
/// Serviço em primeiro plano (notificação fixa) que mantém no modo econômico as contas que não
/// estão na tela — e todas, quando o app sai da tela. É o mesmo EconomyClient do PC.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeSpecialUse)]
[MetaData("android.app.PROPERTY_SPECIAL_USE_FGS_SUBTYPE", Value = "Mantem as contas do jogo conectadas e cacando em segundo plano")]
public sealed class EcoService : Service
{
    public const string Canal = "cacando";
    private const int NotificacaoId = 1;

    private static readonly Dictionary<int, EconomyClient> Clientes = new();
    private static readonly object Gate = new();
    private static EcoService? _instancia;

    private PowerManager.WakeLock? _wake;
    private WifiManager.WifiLock? _wifi;
    private Timer? _timer;

    public static event Action? Mudou;

    public static EconomyClient? Cliente(int slot) { lock (Gate) return Clientes.GetValueOrDefault(slot); }

    /// Liga o modo econômico desta conta (se estiver logada e marcada para caçar em segundo plano).
    public static void Ligar(Context ctx, int slot)
    {
        var conta = ContaStore.Get(slot);
        if (conta.Sessao is not { } sessao || !conta.CacarEmSegundoPlano) return;
        lock (Gate)
        {
            if (Clientes.ContainsKey(slot)) return;
            var eco = new EconomyClient(slot, new Uri("wss://pokeidle.io/"), "https://pokeidle.io", ContaStore.UserAgent, sessao) { Account = conta.Opcoes };
            eco.TokenRenewed += (_, token) =>
            {
                conta.Token = token;
                conta.SessaoJson = TrocarToken(conta.SessaoJson, token);
                ContaStore.Salvar();
                LoggingService.Log.Info($"[conta{slot}] token renovado no modo econômico e guardado.");
            };
            eco.StateChanged += (_, _) => { Mudou?.Invoke(); _instancia?.AtualizarNotificacao(); };
            Clientes[slot] = eco;
            eco.Start();
        }
        Garantir(ctx);
        Mudou?.Invoke();
    }

    /// Desliga o modo econômico desta conta (antes de abrir a página dela: nunca as duas conexões juntas).
    public static async Task DesligarAsync(int slot)
    {
        EconomyClient? eco;
        lock (Gate) { if (!Clientes.Remove(slot, out eco)) return; }
        try { await eco.StopAsync(); } catch { }
        Mudou?.Invoke();
        _instancia?.AtualizarNotificacao();
        lock (Gate) { if (Clientes.Count == 0) _instancia?.PararServico(); }
    }

    private static void Garantir(Context ctx)
    {
        var intent = new Intent(ctx, typeof(EcoService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O) ctx.StartForegroundService(intent);
        else ctx.StartService(intent);
    }

    private static string? TrocarToken(string? sessaoJson, string token)
    {
        if (string.IsNullOrEmpty(sessaoJson)) return sessaoJson;
        try
        {
            var no = System.Text.Json.Nodes.JsonNode.Parse(sessaoJson)!.AsObject();
            no["token"] = token;
            return no.ToJsonString();
        }
        catch { return sessaoJson; }
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        _instancia = this;
        CriarCanal(this);
        var n = Montar();
        if (Build.VERSION.SdkInt >= BuildVersionCodes.UpsideDownCake)
            StartForeground(NotificacaoId, n, ForegroundService.TypeSpecialUse);
        else
            StartForeground(NotificacaoId, n);

        if (_wake is null)
        {
            var pm = (PowerManager)GetSystemService(PowerService)!;
            _wake = pm.NewWakeLock(WakeLockFlags.Partial, "ThoseIdles:cacando");
            _wake.SetReferenceCounted(false);
            _wake.Acquire();
            var wm = (WifiManager?)ApplicationContext!.GetSystemService(WifiService);
#pragma warning disable CS0618
            _wifi = wm?.CreateWifiLock(Build.VERSION.SdkInt >= BuildVersionCodes.Q ? Android.Net.WifiMode.FullLowLatency : Android.Net.WifiMode.FullHighPerf, "ThoseIdles:cacando");
#pragma warning restore CS0618
            _wifi?.SetReferenceCounted(false);
            _wifi?.Acquire();
            _timer = new Timer(_ => AtualizarNotificacao(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        }

        // Se o Android reiniciar o serviço (processo morto), religa as contas guardadas.
        if (intent is null)
            foreach (var c in ContaStore.Todas.Where(c => c.Logada && c.CacarEmSegundoPlano))
                Ligar(this, c.Slot);

        return StartCommandResult.Sticky;
    }

    public static void CriarCanal(Context ctx)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;
        var nm = (NotificationManager)ctx.GetSystemService(NotificationService)!;
        if (nm.GetNotificationChannel(Canal) is not null) return;
        var ch = new NotificationChannel(Canal, "Contas caçando", NotificationImportance.Low) { Description = "Mostra as contas que seguem caçando com o app fora da tela." };
        ch.SetShowBadge(false);
        nm.CreateNotificationChannel(ch);
    }

    private Notification Montar()
    {
        List<(int Slot, EconomyClient Eco)> lista;
        lock (Gate) lista = Clientes.Select(kv => (kv.Key, kv.Value)).OrderBy(x => x.Key).ToList();
        var ligadas = lista.Count(x => x.Eco.State == EconomyState.Connected);
        var titulo = lista.Count == 0 ? "ThoseIdles" : $"ThoseIdles: {ligadas} de {lista.Count} conta(s) caçando";
        var texto = lista.Count == 0 ? "Nenhuma conta em segundo plano."
            : string.Join("\n", lista.Select(x =>
            {
                var c = ContaStore.Get(x.Slot);
                var est = x.Eco.State switch { EconomyState.Connected => "caçando", EconomyState.Connecting => "conectando…", EconomyState.Reconnecting => "reconectando…", EconomyState.Failed => "parou", _ => "parada" };
                return $"Conta {x.Slot} ({c.Nick ?? "?"}): {est} · {x.Eco.Stats.Capturas} capturas";
            }));

        var abrir = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
#pragma warning disable CS0618
        var b = Build.VERSION.SdkInt >= BuildVersionCodes.O ? new Notification.Builder(this, Canal) : new Notification.Builder(this);
#pragma warning restore CS0618
        b.SetContentTitle(titulo).SetContentText(texto.Split('\n')[0])
         .SetStyle(new Notification.BigTextStyle().BigText(texto))
         .SetSmallIcon(Resource.Mipmap.appicon)
         .SetOngoing(true).SetOnlyAlertOnce(true)
         .SetContentIntent(abrir);
        if (Build.VERSION.SdkInt >= BuildVersionCodes.S) b.SetForegroundServiceBehavior((int)NotificationForegroundService.Immediate);
        return b.Build()!;
    }

    private void AtualizarNotificacao()
    {
        try { ((NotificationManager)GetSystemService(NotificationService)!).Notify(NotificacaoId, Montar()); } catch { }
    }

    private void PararServico()
    {
        _timer?.Dispose(); _timer = null;
        try { _wake?.Release(); } catch { } _wake = null;
        try { _wifi?.Release(); } catch { } _wifi = null;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.N) StopForeground(StopForegroundFlags.Remove);
        StopSelf();
    }

    public override void OnDestroy()
    {
        _timer?.Dispose();
        try { _wake?.Release(); } catch { }
        try { _wifi?.Release(); } catch { }
        if (_instancia == this) _instancia = null;
        base.OnDestroy();
    }
}
