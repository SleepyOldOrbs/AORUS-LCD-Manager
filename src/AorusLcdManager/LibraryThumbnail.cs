using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AorusLcdManager;

/// <summary>
/// A library thumbnail: up to <see cref="MaxFrames"/> frozen frames with the panel's centred crop, rendered at the
/// tile's 192 × 102 display size times the screen's DPI scale (at most the panel's own 320 × 170).
/// Built on a background thread; the frames can then be shown on the UI thread.
/// </summary>
internal sealed class LibraryThumbnail
{
    /// <summary>The tile's thumbnail size in device-independent pixels, as drawn in the mockups.</summary>
    internal const int DisplayWidth = 192;
    internal const int DisplayHeight = 102;
    internal const int MaxFrames = 64;
    private const int LcdWidth = 320;
    private const int LcdHeight = 170;

    private readonly int[] ends;

    private LibraryThumbnail(IReadOnlyList<BitmapSource> frames, IReadOnlyList<int> delays, bool partial)
    {
        Frames = frames;
        Partial = partial;
        ends = new int[delays.Count];
        int total = 0;
        for (int i = 0; i < delays.Count; i++)
            ends[i] = total += Math.Max(1, delays[i]);
        TotalMs = frames.Count > 1 ? total : 0;
    }

    internal IReadOnlyList<BitmapSource> Frames { get; }

    /// <summary>One loop of the animation in milliseconds; 0 for a still.</summary>
    internal int TotalMs { get; }

    /// <summary>True when the item could not be opened and only its first frame was decoded for show.</summary>
    internal bool Partial { get; }

    internal bool Animated => TotalMs > 0;

    /// <summary>The frame showing after <paramref name="elapsedMs"/> of looped playback.</summary>
    internal int FrameAt(long elapsedMs)
    {
        if (!Animated) return 0;
        long t = elapsedMs % TotalMs;
        if (t < 0) t += TotalMs;
        int index = Array.BinarySearch(ends, (int)t + 1);
        return index >= 0 ? index : ~index;
    }

    /// <summary>
    /// Decodes and renders the item's thumbnail. A usable item gets its frames (capped at 64). An item with an
    /// <see cref="LibraryItem.Error"/> gets its first frame when that still decodes, marked <see cref="Partial"/>.
    /// Returns null when nothing can be shown.
    /// </summary>
    /// <param name="dpiScale">The screen's DPI scale, so the thumbnail is drawn 1:1 in device pixels.</param>
    internal static LibraryThumbnail Build(LibraryItem item, double dpiScale = 1)
    {
        var (width, height) = PixelSize(dpiScale);
        try
        {
            if (item.Error != null)
                return BuildPartial(item, width, height);

            PreviewMedia media = LibraryCatalog.Load(item);
            var frames = media.Frames.Take(MaxFrames).ToArray();
            return new LibraryThumbnail(
                frames.Select(f => Shrink(ImageRaster.Render(f.Image, 1, .5, .5), width, height)).ToArray(),
                frames.Select(f => f.DelayMs).ToArray(), false);
        }
        catch (Exception error) when (LibraryCatalog.IsDecodeFailure(error))
        {
            return null;
        }
    }

    /// <summary>
    /// The pixel size for a DPI scale: 192 × 102 or larger, keeping the panel's 320:170 shape. It stops at the panel's
    /// own 320 × 170, since the render has no more detail than that.
    /// </summary>
    internal static (int Width, int Height) PixelSize(double dpiScale)
    {
        double scale = double.IsFinite(dpiScale) ? dpiScale : 1;
        int width = (int)Math.Round(Math.Clamp(DisplayWidth * scale, DisplayWidth, LcdWidth));
        return (width, (int)Math.Round(width * (double)LcdHeight / LcdWidth));
    }

    private static LibraryThumbnail BuildPartial(LibraryItem item, int width, int height)
    {
        using Stream stream = LibraryCatalog.Open(item);
        if (stream.Length > 64 * 1024 * 1024)
            return null;
        // OnDemand reads only the header here, so oversized images are rejected before any pixels are decoded.
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
        if (decoder.Frames.Count == 0)
            return null;
        BitmapFrame first = decoder.Frames[0];
        if ((long)first.PixelWidth * first.PixelHeight > 32_000_000)
            return null;
        // Render while the stream is still open; this decodes the bounded first frame once.
        return new LibraryThumbnail([Shrink(ImageRaster.Render(first, 1, .5, .5), width, height)], [0], true);
    }

    // Scales the 320 × 170 panel render to the thumbnail size and keeps it as frozen RGB565 pixels.
    private static BitmapSource Shrink(BitmapSource panel, int width, int height)
    {
        var drawing = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
        using (DrawingContext graphics = drawing.RenderOpen())
            graphics.DrawImage(panel, new Rect(0, 0, width, height));
        var raster = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        raster.Render(drawing);

        var pixels = new byte[width * height * 2];
        new FormatConvertedBitmap(raster, PixelFormats.Bgr565, null, 0).CopyPixels(pixels, width * 2, 0);
        var small = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr565, null, pixels, width * 2);
        small.Freeze();
        return small;
    }
}

/// <summary>Wording shown by the library's My GIFs section.</summary>
internal static class LibraryText
{
    internal static string FolderLine(FolderScan scan) =>
        $"{scan.Folder}  ·  {scan.Items.Count:N0} {(scan.Items.Count == 1 ? "file" : "files")}";

    internal static string NotFound(string folder) => $"Folder not found or not readable: {folder}";

    internal const string Busy = "Wait for the current operation to finish.";
}
