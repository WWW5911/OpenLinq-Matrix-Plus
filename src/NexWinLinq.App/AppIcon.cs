using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace NexWinLinq.App;

/// <summary>Draws the sakura blossom used for the window and tray icon (no asset file needed).</summary>
public static class AppIcon
{
    public static WindowIcon CreateBlossom(int size = 32)
    {
        var rtb = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        using (var ctx = rtb.CreateDrawingContext())
        {
            var petal = new SolidColorBrush(Color.Parse("#F2A3C3"));
            var stamen = new SolidColorBrush(Color.Parse("#F7D77A"));
            double c = size / 2.0;
            double petalRx = size * 0.16;
            double petalRy = size * 0.26;
            double petalCenter = size * 0.28;

            for (int i = 0; i < 5; i++)
            {
                var m = Matrix.CreateTranslation(-c, -c)
                        * Matrix.CreateRotation(i * 2 * Math.PI / 5)
                        * Matrix.CreateTranslation(c, c);
                using (ctx.PushTransform(m))
                    ctx.DrawEllipse(petal, null, new Point(c, petalCenter), petalRx, petalRy);
            }
            ctx.DrawEllipse(stamen, null, new Point(c, c), size * 0.11, size * 0.11);
        }
        return new WindowIcon(rtb);
    }
}
