using System.IO;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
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
        Check(left.PixelWidth == 320 && left.PixelHeight == 170 && left.Format == PixelFormats.Bgr565,
            "panel dimensions and format");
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
        Check(PreviewMedia.Load(png).Frames[0].Image.PixelWidth == 320, "load PNG");
        CheckGif();
        CheckPanelColor();
        CheckPayloads();
        Console.WriteLine("Preview and LCD payload checks passed.");
    }

    private static void CheckPayloads()
    {
        BitmapSource flat = Bitmap(320, 170, (_, _) => Red);
        flat.Freeze();
        var still = new PreviewMedia([new PreviewFrame(flat, 0)], 0);
        LcdPayload image = Task.Run(() => LcdMediaEncoder.Prepare(still, 1, .5, .5)).GetAwaiter().GetResult();
        Check(image.Data.Length == 108812 && image.Pages == 426 &&
            image.Data.AsSpan(0, 12).SequenceEqual(Convert.FromHexString("01000BA901004001AA000100")),
            "static descriptor and transfer pages");
        Check(image.Data.AsSpan(12, 2).SequenceEqual(Convert.FromHexString("00F8")), "static pixel order");
        BitmapSource striped = Bitmap(320, 170, (x, _) => x % 2 == 0 ? Red : Blue);
        striped.Freeze();
        var gif = new PreviewMedia([new PreviewFrame(flat, 40), new PreviewFrame(striped, 120)], null);
        LcdPayload animated = LcdMediaEncoder.Prepare(gif, 1, .5, .5);
        Check(animated.FrameCount == 4 && animated.DelayMs == 40 && animated.ExactTiming, "preserve variable GIF timing");
        Check(BinaryPrimitives.ReadUInt16LittleEndian(animated.Data) == 4 &&
            BinaryPrimitives.ReadUInt32LittleEndian(animated.Data.AsSpan(32)) == animated.Data.Length - 1,
            "GIF table count and inclusive last end");
        byte[] expanded = ExpandFrame(animated.Data, 1);
        var stripedBytes = new byte[108800];
        ImageRaster.Render(striped, 1, .5, .5).CopyPixels(stripedBytes, 640, 0);
        Check(expanded.AsSpan().SequenceEqual(stripedBytes), "incompressible GIF frame round trip");
        byte[] expandedFlat = ExpandFrame(animated.Data, 0);
        Check(expandedFlat.AsSpan().SequenceEqual(image.Data.AsSpan(12)), "repeated-colour GIF frame round trip");
        var longHolds = new PreviewMedia([new PreviewFrame(flat, 650_000), new PreviewFrame(striped, 1)], 0);
        LcdPayload limited = LcdMediaEncoder.Prepare(longHolds, 1, .5, .5);
        Check(limited.FrameCount == 2 && limited.DelayMs == 255 && !limited.ExactTiming, "bounded delay approximation");
        using var stream = new MemoryStream();
        LcdMediaEncoder.WriteArchive(stream, animated);
        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        using var contents = archive.GetEntry("payload.bin").Open();
        using var bytes = new MemoryStream();
        contents.CopyTo(bytes);
        using var manifest = JsonDocument.Parse(archive.GetEntry("manifest.json").Open());
        Check(bytes.ToArray().AsSpan().SequenceEqual(animated.Data) &&
            manifest.RootElement.GetProperty("frameDelayMs").GetInt32() == 40 &&
            manifest.RootElement.GetProperty("transferPages").GetInt32() == animated.Pages,
            "archive contains exact payload and timing");
    }

    private static byte[] ExpandFrame(byte[] payload, int index)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        int first = index == 0 ? 2 + count * 10 : 1 + (int)BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(2 + (index - 1) * 10));
        int last = (int)BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(2 + index * 10));
        using var pixels = new MemoryStream();
        while (first <= last)
        {
            uint token = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(first));
            first += 2;
            if ((token & 0x8000) == 0)
            {
                int bytes = checked((int)token * 2);
                pixels.Write(payload, first, bytes);
                first += bytes;
            }
            else
            {
                for (int i = 0; i < (token & 0x7fff); i++) pixels.Write(payload, first, 2);
                first += 2;
            }
        }
        Check(first == last + 1, "RLE stream ends at table offset");
        return pixels.ToArray();
    }

    private static void CheckPanelColor()
    {
        BitmapSource pixels = Bitmap(5, 1, (x, _) => new[]
        {
            Colors.Red, Colors.Lime, Colors.Blue, Colors.White, Color.FromRgb(0xAB, 0xCE, 0x83),
        }[x]);
        BitmapSource quantized = Rgb565.Quantize(pixels);
        var bytes = new byte[10];
        quantized.CopyPixels(bytes, bytes.Length, 0);
        Check(quantized.Format == PixelFormats.Bgr565 &&
            bytes.AsSpan().SequenceEqual(Convert.FromHexString("00F8E0071F00FFFF70AE")), "RGB565 byte order and quantization");
        Check(Pixel(quantized, 0, 0) == Red && Pixel(quantized, 2, 0) == Blue, "display the RGB565 pixels");
    }

    private static void CheckGif()
    {
        using var gif = new MemoryStream();
        using var writer = new BinaryWriter(gif);
        writer.Write("GIF89a"u8);
        // 6 × 4, four global palette entries; green is the logical background.
        writer.Write(new byte[] { 6, 0, 4, 0, 0x81, 3, 0, 0, 0, 0, 255, 0, 0, 0, 0, 255, 0, 255, 0 });
        writer.Write(new byte[] { 0x21, 0xFF, 11 });
        writer.Write("NETSCAPE2.0"u8);
        writer.Write(new byte[] { 3, 1, 2, 0, 0 });
        WriteGifPixel(writer, 0, 0, 1, 1, 4);
        WriteGifPixel(writer, 2, 1, 2, 2, 12);
        WriteGifPixel(writer, 4, 2, 2, 3, 20);
        WriteGifPixel(writer, 0, 0, 0, 1, 4, transparent: true);
        writer.Write((byte)0x3B);
        writer.Flush();
        gif.Position = 0;

        PreviewMedia media = PreviewMedia.Load(gif);
        Check(media.Frames.Count == 4 && media.Repeats == 2, "GIF frame and repeat count");
        Check(media.Frames.Select(frame => frame.DelayMs).SequenceEqual(new[] { 40, 120, 200, 40 }), "GIF source timing");
        BitmapSource first = media.Frames[0].Image;
        Check(first.PixelWidth == 6 && first.PixelHeight == 4 && Pixel(first, 5, 3) == Colors.Lime, "GIF logical canvas");
        Check(Pixel(media.Frames[1].Image, 0, 0) == Red && Pixel(media.Frames[1].Image, 2, 1) == Blue,
            "GIF offset and previous pixels");
        Check(Pixel(media.Frames[2].Image, 2, 1) == Colors.Lime && Pixel(media.Frames[2].Image, 4, 2) == Blue,
            "GIF restore to background");
        Check(Pixel(media.Frames[3].Image, 4, 2) == Colors.Lime && Pixel(media.Frames[3].Image, 0, 0) == Red,
            "GIF restore previous and transparent update");
    }

    private static void WriteGifPixel(BinaryWriter writer, byte left, byte top, byte color, byte disposal,
        byte delay, bool transparent = false)
    {
        writer.Write(new byte[] { 0x21, 0xF9, 4, (byte)((disposal << 2) | (transparent ? 1 : 0)), delay, 0, 0, 0 });
        writer.Write(new byte[] { 0x2C, left, 0, top, 0, 1, 0, 1, 0, 0 });
        ushort lzw = (ushort)(4 | (color << 3) | (5 << 6)); // clear, literal palette index, end
        writer.Write(new byte[] { 2, 2, (byte)lzw, (byte)(lzw >> 8), 0 });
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
