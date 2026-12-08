using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AorusLcdManager;

internal record PreviewFrame(BitmapSource Image, int DelayMs);

internal sealed record PreviewMedia(IReadOnlyList<PreviewFrame> Frames, int? Repeats)
{
    private const int MaxFrames = 256;
    private const long MaxCanvasBytes = 96 * 1024 * 1024;

    internal static PreviewMedia Load(Stream stream)
    {
        if (stream.Length > 64 * 1024 * 1024)
            throw new InvalidDataException("Choose an image file smaller than 64 MiB.");
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
        return decoder is GifBitmapDecoder gif
            ? LoadGif(gif)
            : new PreviewMedia(new[] { new PreviewFrame(ImageRaster.Load(decoder), 0) }, 0);
    }

    private static PreviewMedia LoadGif(GifBitmapDecoder decoder)
    {
        BitmapMetadata metadata = decoder.Metadata;
        int width = Value<ushort>(metadata, "/logscrdesc/Width");
        int height = Value<ushort>(metadata, "/logscrdesc/Height");
        int count = decoder.Frames.Count;
        if (width <= 0 || height <= 0 || count <= 0)
            throw new InvalidDataException("The GIF has no usable canvas or frames.");
        if (count > MaxFrames || (long)width * height * count * 4 > MaxCanvasBytes)
            throw new InvalidDataException("The GIF exceeds 256 frames or 96 MiB of decoded canvas data.");

        byte backgroundIndex = Value<byte>(metadata, "/logscrdesc/BackgroundColorIndex");
        uint background = 0;
        if (Value<bool>(metadata, "/logscrdesc/GlobalColorTableFlag") &&
            decoder.Palette is BitmapPalette palette && backgroundIndex < palette.Colors.Count)
        {
            Color color = palette.Colors[backgroundIndex];
            background = 0xFF000000u | (uint)(color.R << 16 | color.G << 8 | color.B);
        }

        var canvas = new uint[width * height];
        if (!ClearsToTransparent(decoder.Frames[0].Metadata as BitmapMetadata, backgroundIndex))
            Array.Fill(canvas, background);

        var frames = new List<PreviewFrame>(count);
        foreach (BitmapFrame frame in decoder.Frames)
        {
            var control = frame.Metadata as BitmapMetadata;
            int left = Value<ushort>(control, "/imgdesc/Left");
            int top = Value<ushort>(control, "/imgdesc/Top");
            int patchWidth = frame.PixelWidth, patchHeight = frame.PixelHeight;
            if (patchWidth > width - left || patchHeight > height - top)
                throw new InvalidDataException("A GIF frame lies outside its canvas.");

            byte disposal = Value<byte>(control, "/grctlext/Disposal");
            uint[] previous = disposal == 3 ? (uint[])canvas.Clone() : canvas;
            var pixels = new uint[patchWidth * patchHeight];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, patchWidth * 4, 0);
            for (int y = 0; y < patchHeight; y++)
            for (int x = 0; x < patchWidth; x++)
            {
                uint pixel = pixels[y * patchWidth + x];
                if ((pixel >> 24) != 0)
                    canvas[(top + y) * width + left + x] = pixel;
            }

            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, canvas, width * 4);
            image.Freeze();
            int centiseconds = Value<ushort>(control, "/grctlext/Delay");
            frames.Add(new PreviewFrame(image, centiseconds == 0 ? 100 : centiseconds * 10));

            if (disposal == 2)
            {
                uint clear = ClearsToTransparent(control, backgroundIndex) ? 0 : background;
                for (int y = 0; y < patchHeight; y++)
                    Array.Fill(canvas, clear, (top + y) * width + left, patchWidth);
            }
            canvas = previous;
        }

        return new PreviewMedia(frames, ReadRepeats(metadata));
    }

    private static bool ClearsToTransparent(BitmapMetadata metadata, byte backgroundIndex) =>
        Value<bool>(metadata, "/grctlext/TransparencyFlag") &&
        Value<byte>(metadata, "/grctlext/TransparentColorIndex") == backgroundIndex;

    private static int? ReadRepeats(BitmapMetadata metadata)
    {
        if (metadata?.GetQuery("/appext/application") is not byte[] application ||
            (!application.AsSpan().SequenceEqual("NETSCAPE2.0"u8) &&
             !application.AsSpan().SequenceEqual("ANIMEXTS1.0"u8)) ||
            metadata.GetQuery("/appext/data") is not byte[] { Length: >= 4 } data ||
            data[0] != 3 || data[1] != 1)
            return 0;

        int loopCount = data[2] | data[3] << 8;
        return loopCount == 0 ? null : loopCount;
    }

    private static T Value<T>(BitmapMetadata metadata, string path) =>
        metadata?.GetQuery(path) is T value ? value : default;
}
