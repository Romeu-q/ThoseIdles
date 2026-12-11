using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;

namespace ThoseIdles.Mobile;

/// <summary>
/// "Deixar o ThoseIdles rodando em segundo plano": pede ao dono do celular, um passo por vez, o que
/// o Android (e a marca do celular) exigem para não pausar as contas. Nada muda sem ele tocar em Permitir.
/// </summary>
public static class Permissoes
{
    private const string Prefs = "permissoes";

    public static bool Notificacoes(Context c) =>
        Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu
        || c.CheckSelfPermission(Android.Manifest.Permission.PostNotifications) == Permission.Granted;

    public static bool Bateria(Context c) =>
        ((PowerManager)c.GetSystemService(Context.PowerService)!).IsIgnoringBatteryOptimizations(c.PackageName);

    /// A tela da marca não tem como ser conferida: vale o "já fiz" do dono.
    public static bool Marca(Context c) => Ajuste() is null || c.GetSharedPreferences(Prefs, FileCreationMode.Private)!.GetBoolean("marca", false);

    public static bool TudoOk(Context c) => Notificacoes(c) && Bateria(c) && Marca(c);

    private sealed record AjusteMarca(string Nome, string Passos, (string Pacote, string Classe)[] Telas);

    private static AjusteMarca? Ajuste()
    {
        var m = (Build.Manufacturer ?? "").ToLowerInvariant();
        if (m.Contains("xiaomi") || m.Contains("redmi") || m.Contains("poco"))
            return new("Xiaomi / Redmi / Poco",
                "1. Ligue \"Início automático\" para o ThoseIdles.\n2. Em Economia de bateria do app, escolha \"Sem restrições\".\n3. Nos apps recentes, segure o ThoseIdles e toque no cadeado.",
                new[] { ("com.miui.securitycenter", "com.miui.permcenter.autostart.AutoStartManagementActivity"), ("com.miui.powerkeeper", "com.miui.powerkeeper.ui.HiddenAppsConfigActivity") });
        if (m.Contains("samsung"))
            return new("Samsung",
                "1. Em Bateria do app, escolha \"Sem restrições\".\n2. Em Configurações > Cuidados com a bateria > Limites de uso em segundo plano, tire o ThoseIdles de \"Apps em suspensão\" e \"Apps em suspensão profunda\".",
                new[] { ("com.samsung.android.lool", "com.samsung.android.sm.battery.ui.BatteryActivity"), ("com.samsung.android.sm", "com.samsung.android.sm.battery.ui.BatteryActivity") });
        if (m.Contains("huawei") || m.Contains("honor"))
            return new("Huawei / Honor",
                "Em Inicialização de apps, desligue \"Gerenciar automaticamente\" do ThoseIdles e deixe ligados Início automático, Início secundário e Executar em segundo plano.",
                new[] { ("com.huawei.systemmanager", "com.huawei.systemmanager.startupmgr.ui.StartupNormalAppListActivity"), ("com.huawei.systemmanager", "com.huawei.systemmanager.optimize.process.ProtectActivity") });
        if (m.Contains("oppo") || m.Contains("realme") || m.Contains("oneplus"))
            return new("Oppo / Realme / OnePlus",
                "1. Ligue \"Início automático\" (ou \"Permitir atividade em segundo plano\").\n2. Em Uso da bateria do app, permita atividade em segundo plano.",
                new[] { ("com.coloros.safecenter", "com.coloros.safecenter.permission.startup.StartupAppListActivity"), ("com.oplus.safecenter", "com.oplus.safecenter.permission.startup.StartupAppListActivity"), ("com.oneplus.security", "com.oneplus.security.chainlaunch.view.ChainLaunchAppListActivity") });
        if (m.Contains("vivo") || m.Contains("iqoo"))
            return new("Vivo / iQOO",
                "Em Gerenciamento de inicialização automática (ou Consumo de energia em segundo plano), permita o ThoseIdles.",
                new[] { ("com.iqoo.secure", "com.iqoo.secure.ui.phoneoptimize.BgStartUpManager"), ("com.vivo.permissionmanager", "com.vivo.permissionmanager.activity.BgStartUpManagerActivity") });
        if (m.Contains("asus"))
            return new("Asus", "Em Gerenciador de inicialização automática, permita o ThoseIdles.",
                new[] { ("com.asus.mobilemanager", "com.asus.mobilemanager.autostart.AutoStartActivity") });
        if (m.Contains("motorola") || m.Contains("lenovo"))
            return new("Motorola", "Em Bateria do app, escolha \"Sem restrições\" (ou \"Não otimizar\").", Array.Empty<(string, string)>());
        return null;
    }

    public static void Mostrar(MainActivity a, Action aoFechar)
    {
        var corpo = new LinearLayout(a) { Orientation = Orientation.Vertical };
        corpo.SetPadding(a.Dp(20), a.Dp(8), a.Dp(20), a.Dp(8));
        var rolagem = new ScrollView(a); rolagem.AddView(corpo);

        AlertDialog? dlg = null;
        void Pintar()
        {
            corpo.RemoveAllViews();
            Texto(a, corpo, "Para as contas seguirem caçando com o celular bloqueado ou o app fechado, libere estes itens. Cada um só muda quando você tocar em Permitir.", 14, "#D4D4D8");

            Linha(a, corpo, "1. Notificações", "A notificação fixa \"contas caçando\" é o que mantém o serviço vivo.", Notificacoes(a), "Permitir", () =>
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
                    a.RequestPermissions(new[] { Android.Manifest.Permission.PostNotifications }, 7);
            });

            Linha(a, corpo, "2. Sem otimização de bateria", "Pede ao Android para não pausar o ThoseIdles.", Bateria(a), "Permitir", () =>
            {
                try
                {
                    var i = new Intent(Settings.ActionRequestIgnoreBatteryOptimizations, Android.Net.Uri.Parse("package:" + a.PackageName));
                    a.StartActivity(i);
                }
                catch { a.StartActivity(new Intent(Settings.ActionIgnoreBatteryOptimizationSettings)); }
            });

            if (Ajuste() is { } m)
            {
                Linha(a, corpo, $"3. Ajuste do seu celular ({m.Nome})", m.Passos, Marca(a), "Abrir tela", () => AbrirTelaDaMarca(a, m));
                if (!Marca(a))
                {
                    var feito = new Button(a) { Text = "Já fiz o passo 3" };
                    feito.SetAllCaps(false);
                    feito.Click += (_, _) => { a.GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!.PutBoolean("marca", true)!.Apply(); Pintar(); };
                    corpo.AddView(feito);
                }
            }

            Texto(a, corpo, TudoOk(a)
                ? "✓ Tudo liberado: o ThoseIdles pode rodar 24h. Se algo for desligado depois (ex.: atualização do sistema), aparece um aviso no topo."
                : "Enquanto faltar algum item, o Android pode pausar as contas em segundo plano.", 13, TudoOk(a) ? "#86EFAC" : "#FBBF24");
        }

        Pintar();
        dlg = new AlertDialog.Builder(a).SetTitle("Deixar o ThoseIdles rodando em segundo plano")!
            .SetView(rolagem)!
            .SetPositiveButton("Fechar", (_, _) => { })!
            .SetOnDismissListener(new AoFechar(aoFechar))!
            .Create();
        dlg!.Show();
        // Volta das telas do Android: confere de novo.
        a.Window!.DecorView.ViewTreeObserver!.WindowFocusChange += (_, e) => { if (e.HasFocus && dlg.IsShowing) Pintar(); };
    }

    private static void AbrirTelaDaMarca(Context a, AjusteMarca m)
    {
        foreach (var (pacote, classe) in m.Telas)
        {
            try
            {
                var i = new Intent().SetComponent(new ComponentName(pacote, classe)).AddFlags(ActivityFlags.NewTask);
                a.StartActivity(i);
                return;
            }
            catch { }
        }
        // Sem tela própria conhecida: abre os detalhes do app (Bateria fica lá).
        a.StartActivity(new Intent(Settings.ActionApplicationDetailsSettings, Android.Net.Uri.Parse("package:" + a.PackageName)).AddFlags(ActivityFlags.NewTask));
    }

    private static void Linha(MainActivity a, LinearLayout corpo, string titulo, string detalhe, bool ok, string acao, Action fazer)
    {
        var caixa = new LinearLayout(a) { Orientation = Orientation.Vertical };
        caixa.SetPadding(0, a.Dp(12), 0, a.Dp(4));
        Texto(a, caixa, (ok ? "✓ " : "○ ") + titulo, 16, ok ? "#86EFAC" : "#FFFFFF");
        Texto(a, caixa, detalhe, 13, "#A1A1AA");
        if (!ok)
        {
            var b = new Button(a) { Text = acao };
            b.SetAllCaps(false);
            b.Click += (_, _) => fazer();
            caixa.AddView(b);
        }
        corpo.AddView(caixa);
    }

    private static void Texto(Context a, LinearLayout pai, string t, float tam, string cor)
    {
        var v = new TextView(a) { Text = t, TextSize = tam };
        v.SetTextColor(MainActivity.Cor(cor));
        v.SetPadding(0, 4, 0, 4);
        pai.AddView(v);
    }

    private sealed class AoFechar : Java.Lang.Object, IDialogInterfaceOnDismissListener
    {
        private readonly Action _f;
        public AoFechar(Action f) => _f = f;
        public void OnDismiss(IDialogInterface? dialog) => _f();
    }
}
