using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AorusLcdManager;

internal static class Rgb565
{
    internal static BitmapSource Quantize(BitmapSource source)
    {
        int width = source.PixelWidth, height = source.PixelHeight;
        BitmapSource bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var input = new byte[width * height * 4];
        bgra.CopyPixels(input, width * 4, 0);

        var packed = new ushort[width * height];
        for (int i = 0; i < packed.Length; i++)
        {
            int blue = input[i * 4] >> 3;
            int green = input[i * 4 + 1] >> 2;
            int red = input[i * 4 + 2] >> 3;
            packed[i] = (ushort)((red << 11) | (green << 5) | blue);
        }

        var preview = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr565, null, packed, width * 2);
        preview.Freeze();
        return preview;
    }
}
