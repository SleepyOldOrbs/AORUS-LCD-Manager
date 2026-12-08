using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AorusLcdManager;

internal static class LibraryThumbnailTests
{
    public static void Run()
    {
        CheckStarters();
        CheckDpiSizes();
        CheckFrameTiming();
        CheckText();
        CheckDecodeFailures();

        string root = Path.Combine(Path.GetTempPath(), "aorus-thumbs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CheckFolderItems(root);
            CheckOversized(root);
        }
        finally { Directory.Delete(root, true); }
    }

    private static void CheckStarters()
    {
        foreach (var item in LibraryCatalog.Starter())
        {
            var thumbnail = LibraryThumbnail.Build(item);
            int frames = LibraryCatalog.Load(item).Frames.Count;
            ImagePreviewTests.Check(thumbnail is { Partial: false, Animated: true }, "starter thumbnail animates: " + item.Name);
            ImagePreviewTests.Check(thumbnail.Frames.Count == Math.Min(frames, LibraryThumbnail.MaxFrames),
                "starter thumbnail frame count: " + item.Name);
            ImagePreviewTests.Check(thumbnail.Frames.All(f => f.PixelWidth == 192 && f.PixelHeight == 102 && f.IsFrozen),
                "starter thumbnail frames are frozen 192 x 102: " + item.Name);
        }
    }

    // Thumbnails are drawn 1:1 in device pixels: the 192 × 102 tile times the DPI scale, never smaller than the tile
    // and never larger than the 320 × 170 panel render.
    private static void CheckDpiSizes()
    {
        ImagePreviewTests.Check(LibraryThumbnail.PixelSize(1) == (192, 102), "thumbnail size at 100 %");
        ImagePreviewTests.Check(LibraryThumbnail.PixelSize(1.25) == (240, 128), "thumbnail size at 125 %");
        ImagePreviewTests.Check(LibraryThumbnail.PixelSize(1.5) == (288, 153), "thumbnail size at 150 %");
        ImagePreviewTests.Check(LibraryThumbnail.PixelSize(2) == (320, 170), "thumbnail size stops at the panel's");
        ImagePreviewTests.Check(LibraryThumbnail.PixelSize(0.5) == (192, 102) && LibraryThumbnail.PixelSize(double.NaN) == (192, 102),
            "thumbnail size is at least the tile's");

        var stickman = LibraryThumbnail.Build(LibraryCatalog.Starter().Single(i => i.Name == "Stickman"), 1.5);
        ImagePreviewTests.Check(stickman.Frames.All(f => f.PixelWidth == 288 && f.PixelHeight == 153 && f.IsFrozen),
            "thumbnail frames at 150 % are 288 x 153");
    }

    private static void CheckFrameTiming()
    {
        // Stickman: 16 frames at 60 ms.
        var stickman = LibraryThumbnail.Build(LibraryCatalog.Starter().Single(i => i.Name == "Stickman"));
        ImagePreviewTests.Check(stickman.TotalMs == 16 * 60, "stickman loop length " + stickman.TotalMs);
        ImagePreviewTests.Check(stickman.FrameAt(0) == 0 && stickman.FrameAt(59) == 0 && stickman.FrameAt(60) == 1,
            "first frame boundary");
        ImagePreviewTests.Check(stickman.FrameAt(959) == 15 && stickman.FrameAt(960) == 0, "loop wraps");
        ImagePreviewTests.Check(stickman.FrameAt(960 * 5 + 125) == 2, "later loops");
    }

    private static void CheckText()
    {
        ImagePreviewTests.Check(LibraryText.FolderLine(new FolderScan(@"D:\GIFs", true, [Item("a.gif")])) ==
            @"D:\GIFs  ·  1 file", "folder line, one file");
        ImagePreviewTests.Check(LibraryText.FolderLine(new FolderScan(@"D:\GIFs", true, [Item("a.gif"), Item("b.gif"), Item("c.gif")])) ==
            @"D:\GIFs  ·  3 files", "folder line, several files");
        ImagePreviewTests.Check(LibraryText.NotFound(@"N:\Offline") == @"Folder not found or not readable: N:\Offline",
            "folder not found wording");
    }

    private static LibraryItem Item(string name) => new(name, LibrarySource.Folder, name, null);

    private static void CheckFolderItems(string folder)
    {
        WriteGif(Path.Combine(folder, "long.gif"), 70);
        WriteGif(Path.Combine(folder, "too-many.gif"), 257);
        var still = new PngBitmapEncoder();
        still.Frames.Add(BitmapFrame.Create(Solid(Colors.Red)));
        using (var file = File.Create(Path.Combine(folder, "still.png")))
            still.Save(file);
        File.WriteAllText(Path.Combine(folder, "text.gif"), "not a GIF");

        var items = LibraryCatalog.ScanFolder(folder).Items.ToDictionary(i => i.Name);

        var capped = LibraryThumbnail.Build(items["long.gif"]);
        ImagePreviewTests.Check(capped is { Partial: false } && capped.Frames.Count == 64, "thumbnail capped at 64 frames");

        ImagePreviewTests.Check(items["too-many.gif"].Error != null, "257-frame GIF is unusable");
        var partial = LibraryThumbnail.Build(items["too-many.gif"]);
        ImagePreviewTests.Check(partial is { Partial: true, Animated: false } && partial.Frames.Count == 1,
            "unusable GIF shows its first frame");
        ImagePreviewTests.Check(Centre(partial.Frames[0]) == Colors.Red, "partial thumbnail shows the image");

        var picture = LibraryThumbnail.Build(items["still.png"]);
        ImagePreviewTests.Check(picture is { Partial: false, Animated: false } && picture.FrameAt(12345) == 0,
            "still image thumbnail");

        ImagePreviewTests.Check(items["text.gif"].Error != null && LibraryThumbnail.Build(items["text.gif"]) == null,
            "undecodable file has no thumbnail");
    }

    // An 8000 × 6000 RGBA PNG of about 190 KB. Decoding it would take 183 MB; it must be rejected from its header.
    private static void CheckOversized(string folder)
    {
        folder = Path.Combine(folder, "oversized");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "huge.png");
        WriteBlankPng(path, 8000, 6000);
        var item = LibraryCatalog.ScanFolder(folder).Items.Single(i => i.Name == "huge.png");
        ImagePreviewTests.Check(item.Error != null && item.Error.Contains("32 megapixels"), "oversized image is greyed: " + item.Error);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        long before = System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64;
        var thumbnail = LibraryThumbnail.Build(item);
        long grown = System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 - before;
        ImagePreviewTests.Check(thumbnail == null, "oversized image has no thumbnail");
        ImagePreviewTests.Check(grown < 64L * 1024 * 1024, $"oversized image is not decoded for its thumbnail (+{grown / 1048576} MB)");
    }

    // Decode failures the catalogue must report as a reason rather than throw, including ones WIC raises as
    // OverflowException or InvalidOperationException, which can't be produced reliably from file bytes.
    private static void CheckDecodeFailures()
    {
        ImagePreviewTests.Check(LibraryCatalog.Problem(() => throw new OverflowException("image data generated an overflow")) ==
            "image data generated an overflow", "overflow while decoding is a reason");
        ImagePreviewTests.Check(LibraryCatalog.Problem(() => throw new InvalidOperationException("bad state")) == "bad state",
            "invalid operation while decoding is a reason");
        ImagePreviewTests.Check(LibraryCatalog.Problem(() => new ThrowingStream(new OverflowException("length overflow"))) ==
            "length overflow", "overflow from the stream is a reason");
        ImagePreviewTests.Check(LibraryThumbnail.Build(new LibraryItem("x.gif", LibrarySource.Folder,
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "gone.gif"), null)) == null, "vanished file has no thumbnail");
    }

    private sealed class ThrowingStream(Exception error) : MemoryStream
    {
        public override long Length => throw error;
    }

    private static void WriteBlankPng(string path, int width, int height)
    {
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        Chunk(file, "IHDR", header);
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, true))
            {
                var row = new byte[1 + width * 4];
                for (int y = 0; y < height; y++)
                    zlib.Write(row);
            }
            Chunk(file, "IDAT", compressed.ToArray());
        }
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream file, string type, byte[] data)
    {
        var buffer = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        file.Write(buffer);
        byte[] typed = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        file.Write(typed);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc32(typed));
        file.Write(buffer);
    }

    private static uint Crc32(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }

    // Frame 0 red, then blue, so the first frame is recognisable.
    private static void WriteGif(string path, int frames)
    {
        var encoder = new GifBitmapEncoder();
        for (int i = 0; i < frames; i++)
            encoder.Frames.Add(BitmapFrame.Create(Solid(i == 0 ? Colors.Red : Colors.Blue)));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static BitmapSource Solid(Color color)
    {
        var pixels = new byte[16 * 16 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = color.B;
            pixels[i + 1] = color.G;
            pixels[i + 2] = color.R;
            pixels[i + 3] = 255;
        }
        var bitmap = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, pixels, 64);
        bitmap.Freeze();
        return bitmap;
    }

    private static Color Centre(BitmapSource bitmap)
    {
        byte[] bgra = new byte[4];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0)
            .CopyPixels(new System.Windows.Int32Rect(bitmap.PixelWidth / 2, bitmap.PixelHeight / 2, 1, 1), bgra, 4, 0);
        return Color.FromArgb(bgra[3], bgra[2], bgra[1], bgra[0]);
    }
}
