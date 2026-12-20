using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ThoseIdles.Views;

/// <summary>
/// O pontinho colorido do estado da conta: verde = jogando, roxo = leve (-RAM), âmbar = abrindo, vermelho = atenção,
/// cinza = fechada. Sem animação contínua: o estado também aparece em texto ao lado.
/// </summary>
public sealed class PontoEstado : FrameworkElement
{
    public static readonly DependencyProperty EstadoProperty = DependencyProperty.Register(nameof(Estado), typeof(string), typeof(PontoEstado),
        new FrameworkPropertyMetadata("fechada", FrameworkPropertyMetadataOptions.AffectsRender));

    public string Estado { get => (string)GetValue(EstadoProperty); set => SetValue(EstadoProperty, value); }

    public PontoEstado() { Width = 9; Height = 9; VerticalAlignment = VerticalAlignment.Center; }

    public static Color CorDe(string? estado) => estado switch
    {
        "jogando" => Color.FromRgb(0x36, 0xC9, 0x91),
        "leve" => Color.FromRgb(0xA9, 0x70, 0xFF),
        "abrindo" => Color.FromRgb(0xE8, 0xB6, 0x5D),
        "atencao" => Color.FromRgb(0xF1, 0x6F, 0x75),
        _ => Color.FromRgb(0x72, 0x7D, 0x8B),
    };

    protected override void OnRender(DrawingContext dc)
    {
        var b = new SolidColorBrush(CorDe(Estado)); b.Freeze();
        var r = Math.Min(ActualWidth, ActualHeight) / 2;
        dc.DrawEllipse(b, null, new Point(ActualWidth / 2, ActualHeight / 2), r, r);
    }
}
