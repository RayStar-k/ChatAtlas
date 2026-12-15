using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ChatAtlas.Core.Storage;
using Icon = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Controls;

internal sealed class PhotoThumbnail : Border
{
    private readonly AttachmentFile _file;
    private Bitmap? _bitmap;
    private int _generation;

    public PhotoThumbnail(AttachmentFile file)
    {
        _file = file;
        Background = Ui.Brush("Soft");
        Width = 374;
        Height = 216;
        CornerRadius = new(9);
        ClipToBounds = true;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Child = Ui.Symbol(Icon.Image, 28, Ui.Brush("Muted"));
    }

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        int generation = ++_generation;
        try
        {
            var (bitmap, _) = await Task.Run(() => PhotoDecoder.Read(_file.GetPath(), 748));
            if (_generation != generation)
            {
                bitmap.Dispose();
                return;
            }
            _bitmap = bitmap;
            Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (_generation != generation) return;
            Child = new StackPanel
            {
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Spacing = 8,
                Children =
                {
                    Ui.Symbol(Icon.ImageOff, 25, Ui.Brush("Muted")),
                    new TextBlock { Text = "Нет миниатюры", TextAlignment = TextAlignment.Center }
                }
            };
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ++_generation;
        Child = null;
        _bitmap?.Dispose();
        _bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }
}
