using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AorusLcdManager;

internal static class ImagePreviewTests
{
    [STAThread]
    public static void Main()
    {
        BitmapSource wide = Bitmap(1280, 170, (x, _) => x < 400 ? Red : Blue);
        BitmapSource tall = Bitmap(320, 680, (_, y) => y < 200 ? Red : Blue);
        BitmapSource left = ImageRaster.Render(wide, 1, 0, .5);
        BitmapSource right = ImageRaster.Render(wide, 1, 1, .5);
        Check(left.PixelWidth == 320 && left.PixelHeight == 170, "panel dimensions");
        Check(Pixel(left, 160, 85) == Red, "wide image left crop");
        Check(Pixel(right, 160, 85) == Blue, "wide image right crop");
        Check(Pixel(ImageRaster.Render(tall, 1, .5, 0), 160, 85) == Red, "portrait top crop");
        Check(Pixel(ImageRaster.Render(tall, 1, .5, 1), 160, 85) == Blue, "portrait bottom crop");

        BitmapSource horizontal = Bitmap(320, 170, (x, _) => x < 70 ? Red : Blue);
        Check(Pixel(ImageRaster.Render(horizontal, 1, .5, .5), 10, 85) == Red, "original edge");
        Check(Pixel(ImageRaster.Render(horizontal, 2, .5, .5), 10, 85) == Blue, "zoom moves edge inward");

        BitmapSource transparent = Bitmap(20, 20, (_, _) => Colors.Transparent);
        Check(Pixel(ImageRaster.Render(transparent, 1, .5, .5), 160, 85) == Colors.Black, "opaque panel background");
        BitmapSource tiny = Bitmap(3, 2, (x, y) => x == 0 ? Red : y == 0 ? Blue : Colors.Lime);
        BitmapSource oriented = ImageRaster.Orient(tiny, 6);
        Check(oriented.PixelWidth == 2 && oriented.PixelHeight == 3, "EXIF portrait dimensions");
        Check(Pixel(oriented, 1, 0) == Red && Pixel(oriented, 0, 2) == Colors.Lime, "EXIF clockwise orientation");
        BitmapSource transposed = ImageRaster.Orient(tiny, 5);
        Check(Pixel(transposed, 0, 2) == Blue && Pixel(transposed, 1, 0) == Red, "EXIF transposed orientation");

        using var png = new MemoryStream();
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(horizontal) } }.Save(png);
        png.Position = 0;
        Check(ImageRaster.Load(png).PixelWidth == 320, "load PNG");
        Console.WriteLine("Image preview passed crop, resize, zoom, opacity, EXIF and PNG checks.");
    }

    private static readonly Color Red = Colors.Red;
    private static readonly Color Blue = Colors.Blue;

    private static BitmapSource Bitmap(int width, int height, Func<int, int, Color> pixel)
    {
        byte[] bytes = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            Color color = pixel(x, y);
            int i = (y * width + x) * 4;
            bytes[i] = color.B;
            bytes[i + 1] = color.G;
            bytes[i + 2] = color.R;
            bytes[i + 3] = color.A;
        }

        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bytes, width * 4);
    }

    private static Color Pixel(BitmapSource bitmap, int x, int y)
    {
        byte[] bgra = new byte[4];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0)
            .CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), bgra, 4, 0);
        return Color.FromArgb(bgra[3], bgra[2], bgra[1], bgra[0]);
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("Check failed: " + name);
    }
}
