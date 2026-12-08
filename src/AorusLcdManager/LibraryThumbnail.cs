using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AorusLcdManager;

/// <summary>
/// A library thumbnail: up to <see cref="MaxFrames"/> frozen 160 × 85 frames with the panel's centred crop.
/// Built on a background thread; the frames can then be shown on the UI thread.
/// </summary>
internal sealed class LibraryThumbnail
{
    internal const int Width = 160;
    internal const int Height = 85;
    internal const int MaxFrames = 64;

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
    internal static LibraryThumbnail Build(LibraryItem item)
    {
        try
        {
            if (item.Error != null)
                return BuildPartial(item);

            PreviewMedia media = LibraryCatalog.Load(item);
            var frames = media.Frames.Take(MaxFrames).ToArray();
            return new LibraryThumbnail(
                frames.Select(f => Shrink(ImageRaster.Render(f.Image, 1, .5, .5))).ToArray(),
                frames.Select(f => f.DelayMs).ToArray(), false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or FormatException or NotSupportedException or ArgumentException or InvalidOperationException
            or COMException or OverflowException)
        {
            return null;
        }
    }

    private static LibraryThumbnail BuildPartial(LibraryItem item)
    {
        using Stream stream = LibraryCatalog.Open(item);
        if (stream.Length > 64 * 1024 * 1024)
            return null;
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0)
            return null;
        BitmapFrame first = decoder.Frames[0];
        if ((long)first.PixelWidth * first.PixelHeight > 32_000_000)
            return null;
        return new LibraryThumbnail([Shrink(ImageRaster.Render(first, 1, .5, .5))], [0], true);
    }

    // Halves the 320 × 170 panel render and keeps it as frozen RGB565 pixels, a quarter of the panel frame's memory.
    private static BitmapSource Shrink(BitmapSource panel)
    {
        var drawing = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
        using (DrawingContext graphics = drawing.RenderOpen())
            graphics.DrawImage(panel, new Rect(0, 0, Width, Height));
        var raster = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        raster.Render(drawing);

        var pixels = new byte[Width * Height * 2];
        new FormatConvertedBitmap(raster, PixelFormats.Bgr565, null, 0).CopyPixels(pixels, Width * 2, 0);
        var small = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr565, null, pixels, Width * 2);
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
