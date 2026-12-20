using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ThoseIdles.Views;

/// <summary>
/// "Game juice": uma explosão curta de confete num Canvas por cima de um elemento (shiny, drop raro, nível novo).
/// Some sozinha em ~1,4 s; nada fica rodando. Desliga com "Reduzir animações".
/// </summary>
public static class Confete
{
    private static readonly Random Sorte = new();

    public static void Disparar(Canvas palco, Point origem, IReadOnlyList<Color> cores, int quantidade = 36)
    {
        if (!SessionLayoutPanel.Animar || !SystemParameters.ClientAreaAnimation || palco.ActualWidth <= 0) return;
        for (var i = 0; i < quantidade; i++)
        {
            var cor = cores[Sorte.Next(cores.Count)];
            Shape peca = Sorte.Next(3) == 0
                ? new Ellipse { Width = 6, Height = 6 }
                : new Rectangle { Width = 4 + Sorte.Next(5), Height = 8 + Sorte.Next(6), RadiusX = 1.5, RadiusY = 1.5 };
            peca.Fill = new SolidColorBrush(cor);
            peca.IsHitTestVisible = false;
            var mover = new TranslateTransform();
            var girar = new RotateTransform(Sorte.Next(360));
            peca.RenderTransform = new TransformGroup { Children = { girar, mover } };
            peca.RenderTransformOrigin = new Point(0.5, 0.5);
            Canvas.SetLeft(peca, origem.X); Canvas.SetTop(peca, origem.Y);
            palco.Children.Add(peca);

            var angulo = -Math.PI / 2 + (Sorte.NextDouble() - 0.5) * Math.PI * 1.1; // para cima, num leque
            var forca = 90 + Sorte.NextDouble() * 140;
            var dx = Math.Cos(angulo) * forca;
            var subida = Math.Sin(angulo) * forca;            // negativo = sobe
            var queda = 140 + Sorte.NextDouble() * 120;       // a gravidade puxa depois
            var dur = TimeSpan.FromMilliseconds(1100 + Sorte.Next(400));

            mover.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dx * 1.3, dur) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            var y = new DoubleAnimationUsingKeyFrames { Duration = dur };
            y.KeyFrames.Add(new EasingDoubleKeyFrame(subida, KeyTime.FromPercent(0.35), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            y.KeyFrames.Add(new EasingDoubleKeyFrame(subida + queda, KeyTime.FromPercent(1), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            mover.BeginAnimation(TranslateTransform.YProperty, y);
            girar.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(girar.Angle, girar.Angle + (Sorte.Next(2) == 0 ? -1 : 1) * (360 + Sorte.Next(540)), dur));
            var some = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(400)) { BeginTime = dur - TimeSpan.FromMilliseconds(400) };
            some.Completed += (_, _) => palco.Children.Remove(peca);
            peca.BeginAnimation(UIElement.OpacityProperty, some);
        }
    }
}
