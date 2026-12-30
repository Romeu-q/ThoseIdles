using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using ThoseIdles.ViewModels;

namespace ThoseIdles.Views;

public partial class AccountPanel : UserControl
{
    public AccountPanel() => InitializeComponent();

    private AccountViewModel? Vm => DataContext as AccountViewModel;

    /// <summary>
    /// Encaixa a página na árvore visual na hora. Com o Painel aberto a grade fica recolhida e o WPF pode não refazer o layout
    /// dela: sem isto o WebView2 não ganha janela e a abertura da conta trava em "Iniciando navegador…".
    /// </summary>
    private void OnPaginaTrocada(object? sender, DataTransferEventArgs e) => Pagina.ApplyTemplate();

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Vm?.OnPanelResized(e.NewSize.Width);

    private void OnLiveSizeChanged(object sender, SizeChangedEventArgs e) => Vm?.OnLiveResized(e.NewSize.Width);

    private void OnNameBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (NameBox.IsVisible)
        {
            NameBox.Focus();
            NameBox.SelectAll();
        }
    }

    private void OnNameBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Vm is { IsEditingName: true } vm) vm.CommitRenameCommand.Execute(null);
    }

    /// <summary>Botão direito numa live: escolher a meta (o bônus que ela resgata sozinha quando os pontos chegam no preço).</summary>
    private void OnLiveMetaMenu(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement el || el.DataContext is not ThoseIdles.Services.LiveTab tab || DataContext is not AccountViewModel vm) return;
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = $"Meta de {tab.DisplayName} — resgata sozinho ao juntar os pontos", IsEnabled = false });
        void Item(string texto, string? chave)
        {
            var mi = new MenuItem { Header = texto, IsCheckable = true, IsChecked = tab.Meta == chave };
            mi.Click += (_, _) => vm.Session.SetLiveMeta(tab, chave);
            menu.Items.Add(mi);
        }
        Item("Sem meta", null);
        foreach (var b in ThoseIdles.Services.BonusMeta.Todos) Item(b.Texto, b.Chave);
        menu.PlacementTarget = el;
        menu.IsOpen = true;
        e.Handled = true;
    }
}
