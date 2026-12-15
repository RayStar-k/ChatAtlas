using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace ChatAtlas.Desktop.Controls;

internal static class PhotoDecoder
{
    // Read just the header first. In particular a very tall photo must not be
    // enlarged to the width of the preview at the cost of an enormous bitmap.
    public static (Bitmap Image, PixelSize Original) Read(string path, int maxSide)
    {
        using var stream = File.OpenRead(path);
        PixelSize size;
        using (var header = new SKManagedStream(stream, disposeManagedStream: false))
        using (var codec = SKCodec.Create(header))
        {
            if (codec == null || codec.Info.Width < 1 || codec.Info.Height < 1)
                throw new InvalidDataException("Не удалось прочитать заголовок изображения.");
            size = new PixelSize(codec.Info.Width, codec.Info.Height);
            if ((long)size.Width * size.Height > 100_000_000)
                throw new InvalidDataException("Слишком большое изображение для предпросмотра.");
        }

        stream.Position = 0;
        var image = Math.Max(size.Width, size.Height) <= maxSide ? new Bitmap(stream)
            : size.Width >= size.Height ? Bitmap.DecodeToWidth(stream, maxSide, BitmapInterpolationMode.MediumQuality)
            : Bitmap.DecodeToHeight(stream, maxSide, BitmapInterpolationMode.MediumQuality);
        return (image, size);
    }
}
