using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Lucide.Avalonia;
using Icon = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Controls;

public sealed class Wallpaper : Control
{
    private static readonly Icon[] Motifs =
    [
        Icon.Camera, Icon.Heart, Icon.Plane, Icon.Cloud, Icon.Sun, Icon.Mic, Icon.Fish,
        Icon.MessageCircle, Icon.Star, Icon.Leaf, Icon.Coffee, Icon.Sprout, Icon.Sparkles,
        Icon.Moon, Icon.Umbrella, Icon.MapPin, Icon.Tent, Icon.Headphones, Icon.Paperclip,
        Icon.Mountain, Icon.Mail, Icon.Send, Icon.Flower2, Icon.Sailboat, Icon.IceCreamCone
    ];

    private static readonly Lazy<Geometry[]> Shapes = new(() =>
        Motifs.Select(icon => Geometry.Parse(icon.GetGeometryData())).ToArray());

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var pen = new Pen(Ui.Brush("Wallpaper"), 1.3, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var random = new Random(21);
        using var clip = context.PushClip(new Rect(Bounds.Size));
        for (int row = 0; row * 53 < Bounds.Height + 35; row++)
        {
            for (int col = 0; col * 70 < Bounds.Width + 40; col++)
            {
                double x = col * 70 + row % 2 * 35 + random.Next(-9, 10);
                double y = row * 53 + random.Next(-7, 8);
                double scale = random.Next(75, 135) / 100.0;
                var matrix = Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(scale, scale)
                    * Matrix.CreateRotation(random.Next(-32, 32) * Math.PI / 180) * Matrix.CreateTranslation(x, y);
                using (context.PushTransform(matrix))
                    context.DrawGeometry(null, pen, Shapes.Value[(row * 9 + col * 3) % Motifs.Length]);
                context.DrawEllipse(null, pen, new Point(x + 27, y + 14), 2, 2);
            }
        }
    }
}
