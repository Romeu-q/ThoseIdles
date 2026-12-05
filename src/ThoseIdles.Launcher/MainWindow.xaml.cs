using System.Windows;
using ThoseIdles.Launcher.Services;
using ThoseIdles.Launcher.ViewModels;
using ThoseIdles.Launcher.Views;

namespace ThoseIdles.Launcher;

public partial class MainWindow : Window
{
    private readonly LauncherViewModel _vm;
    private readonly WindowsInstallerService _installer;

    public MainWindow(LauncherViewModel vm, WindowsInstallerService installer, bool autoInitialize = true)
    {
        InitializeComponent();
        _vm = vm;
        _installer = installer;
        DataContext = vm;

        vm.RequestClose += () => Dispatcher.Invoke(Close);
        vm.RequestOpenUninstall += OpenUninstallDialog;

        if (autoInitialize) Loaded += async (_, _) => await _vm.InitializeAsync();
        Closed += (_, _) => _vm.Dispose();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenUninstallDialog()
    {
        var dlg = new UninstallWindow(_installer) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.UninstalledSuccessfully)
        {
            if (dlg.NeedsSelfDelete)
            {
                WindowsInstallerService.ScheduleSelfDelete(dlg.RemovedUserData);
                Close();
            }
            else
            {
                _vm.RefreshLocalState();
            }
        }
    }
}
