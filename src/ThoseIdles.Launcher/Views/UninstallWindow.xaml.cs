using System.Windows;
using ThoseIdles.Launcher.Services;

namespace ThoseIdles.Launcher.Views;

public partial class UninstallWindow : Window
{
    private readonly WindowsInstallerService _installer;

    public bool UninstalledSuccessfully { get; private set; }
    public bool NeedsSelfDelete { get; private set; }
    public bool RemovedUserData { get; private set; }

    public UninstallWindow(WindowsInstallerService installer)
    {
        InitializeComponent();
        _installer = installer;
        Loaded += (_, _) => UpdateRunningWarning();
    }

    private bool UpdateRunningWarning()
    {
        var running = AppProcessService.IsAppRunning(LauncherPaths.Root);
        RunningWarn.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        return running;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (Owner is not null) DialogResult = false;
        Close();
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateRunningWarning()) return;

        var removeData = ChkRemoveData.IsChecked == true;
        var (ok, needsSelfDelete, msg) = _installer.Uninstall(removeData);
        if (!ok)
        {
            MessageBox.Show($"Não foi possível concluir a desinstalação:\n\n{msg}",
                "Desinstalar ThoseIdles", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        UninstalledSuccessfully = true;
        NeedsSelfDelete = needsSelfDelete;
        RemovedUserData = removeData;

        // Se aberto direto pelo Windows (--uninstall, sem Owner), agenda auto-remoção aqui mesmo.
        if (Owner is null)
        {
            if (needsSelfDelete) WindowsInstallerService.ScheduleSelfDelete(removeData);
            MessageBox.Show(removeData
                ? "ThoseIdles e todos os dados locais foram removidos."
                : "ThoseIdles foi desinstalado.\nSuas contas e configurações foram mantidas em %LOCALAPPDATA%\\ThoseIdles.",
                "Desinstalar ThoseIdles", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
            return;
        }

        DialogResult = true;
        Close();
    }
}
