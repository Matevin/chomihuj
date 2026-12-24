using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Chomik;

internal sealed class FrameCache
{
    private readonly ConcurrentDictionary<string, Lazy<ImageSource>> images = new();

    public ImageSource Get(string name) =>
        images.GetOrAdd(name, filename => new Lazy<ImageSource>(() => Decode(filename))).Value;

    public Task Preload(IEnumerable<string> names, CancellationToken cancellation) => Task.Run(() =>
    {
        foreach (string name in names)
        {
            if (cancellation.IsCancellationRequested)
                break;
            Get(name);
        }
    }, cancellation);

    private static ImageSource Decode(string name)
    {
        using var stream = AssetResources.Open(name);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();

        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
        int width = converted.PixelWidth;
        int height = converted.PixelHeight;
        var pixels = new byte[width * height * 4];
        converted.CopyPixels(pixels, width * 4, 0);

        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] == 0)
                    continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }

        // Keep the original canvas coordinates while caching only visible pixels.
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null,
            new RectangleGeometry(new Rect(0, 0, width, height))));
        if (right >= left)
        {
            int croppedWidth = right - left + 1;
            int croppedHeight = bottom - top + 1;
            var croppedPixels = new byte[croppedWidth * croppedHeight * 4];
            for (int y = 0; y < croppedHeight; y++)
                Buffer.BlockCopy(pixels, ((top + y) * width + left) * 4,
                    croppedPixels, y * croppedWidth * 4, croppedWidth * 4);

            BitmapSource cropped = BitmapSource.Create(croppedWidth, croppedHeight, 96, 96,
                PixelFormats.Pbgra32, null, croppedPixels, croppedWidth * 4);
            cropped.Freeze();
            drawing.Children.Add(new ImageDrawing(cropped,
                new Rect(left, top, croppedWidth, croppedHeight)));
        }
        drawing.Freeze();
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}
