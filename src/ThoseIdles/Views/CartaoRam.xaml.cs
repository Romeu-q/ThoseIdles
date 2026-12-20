using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using ThoseIdles.ViewModels;

namespace ThoseIdles.Views;

/// <summary>Cartão de uma conta no Painel (DataContext = AccountViewModel). Solta confete em shiny, drop raro e nível novo.</summary>
public partial class CartaoRam : UserControl
{
    private AccountViewModel? _conta;

    public CartaoRam()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar(DataContext as AccountViewModel);
        Unloaded += (_, _) => Ligar(null);
        Loaded += (_, _) => Ligar(DataContext as AccountViewModel);
    }

    private void Ligar(AccountViewModel? c)
    {
        if (ReferenceEquals(c, _conta)) return;
        if (_conta is not null) _conta.Celebrar -= OnCelebrar;
        _conta = c;
        if (_conta is not null) _conta.Celebrar += OnCelebrar;
    }

    private void OnCelebrar(string motivo)
    {
        if (!IsVisible) return;
        var cores = motivo switch
        {
            "shiny" => new[] { Color.FromRgb(0xEA, 0xB6, 0x5D), Color.FromRgb(0xFA, 0xFA, 0xFA), Color.FromRgb(0xFF, 0xD8, 0x6B) },
            "raro" => new[] { Color.FromRgb(0xA9, 0x70, 0xFF), Color.FromRgb(0x77, 0xA9, 0xF7), Color.FromRgb(0xFA, 0xFA, 0xFA) },
            _ => new[] { Color.FromRgb(0x36, 0xC9, 0x91), Color.FromRgb(0xEA, 0xB6, 0x5D), Color.FromRgb(0x77, 0xA9, 0xF7) },
        };
        Confete.Disparar(Palco, new Point(ActualWidth / 2, 60), cores, motivo == "shiny" ? 60 : 36);
        // A moldura acende e apaga (halo da cor da festa).
        if (!SessionLayoutPanel.Animar || !SystemParameters.ClientAreaAnimation) return;
        var halo = new DropShadowEffect { Color = cores[0], BlurRadius = 28, ShadowDepth = 0, Opacity = 0 };
        Moldura.Effect = halo;
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(1200) };
        a.KeyFrames.Add(new EasingDoubleKeyFrame(0.9, KeyTime.FromPercent(0.15)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseOut }));
        a.Completed += (_, _) => { if (ReferenceEquals(Moldura.Effect, halo)) Moldura.Effect = null; };
        halo.BeginAnimation(DropShadowEffect.OpacityProperty, a);
    }
}
