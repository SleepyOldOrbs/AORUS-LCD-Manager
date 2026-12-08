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
        CheckUploadPayloads();
        CheckUploadSequence();
        CheckFeed();
        StarterSetTests.Run();
        LibraryTests.Run();
        UploadCheckTests.Run();
        LibraryThumbnailTests.Run();
        Console.WriteLine("Preview, LCD payload, upload and feed checks passed.");
    }

    private static void CheckFeed()
    {
        // The hardware-verified E3 layout, with fan and FPS zero because the driver cannot supply them.
        var sample = new GpuSample(43, 1824, 37, 130.6, 1200, 40);
        Check(LcdFeed.SensorFrame(sample).AsSpan(0, 18).SequenceEqual(
            Convert.FromHexString("E3CB55AC38" + "2B" + "0720" + "25" + "0000" + "04B0" + "28" + "0000" + "0083")) &&
            LcdFeed.SensorFrame(sample).Skip(18).All(b => b == 0), "feed E3 layout");
        byte[] extremes = LcdFeed.SensorFrame(new GpuSample(300, 70000, 120, 1500, null, null));
        Check(extremes[5] == 255 && extremes[6] == 0xFF && extremes[7] == 0xFF && extremes[8] == 100 &&
            extremes[11] == 0 && extremes[13] == 0 && extremes[16] == 0x03 && extremes[17] == 0xE7, "feed clamps and missing values");
        Check(LcdFeed.WidgetFrame(LcdFeed.Widgets, 4).AsSpan(0, 14).SequenceEqual(
            Convert.FromHexString("E1CB55AC38" + "010101" + "00" + "0101" + "00" + "01" + "04")), "widget frame turns off fan and FPS");

        // Widgets all on (as found on the card): select, confirm, save, confirm.
        var link = new FeedLink(overlay: 0xFF, interval: 4);
        string state = LcdFeed.Prepare(link);
        Check(state == "0601/01/B704", "feed state " + state);
        Check(string.Join(",", link.Log) ==
            "R:D6,R:DE,R:D8,R:DF,W:E1,R:DF,R:DE,R:D8,R:DF,W:AA,T:2000,R:DE,R:D8,R:DF", "prepare order " + string.Join(",", link.Log));
        Check(link.Frames.Single(f => f[0] == 0xE1)[13] == 4, "existing interval kept");
        LcdFeed.SendFirst(link, state, sample);
        Check(string.Join(",", link.Log.Skip(14)) == "W:E3,T:1000,R:DE,R:D8,R:DF", "first reading verified");
        LcdFeed.Send(link, sample);
        Check(link.Log[^1] == "W:E3", "later readings are single writes");

        // Already configured: no E1. Missing interval falls back to 4 seconds.
        link = new FeedLink(overlay: LcdFeed.Widgets, interval: 7);
        LcdFeed.Prepare(link);
        Check(!link.Log.Contains("W:E1"), "configured widgets left alone");
        link = new FeedLink(overlay: 0xFF, interval: 0);
        LcdFeed.Prepare(link);
        Check(link.Frames.Single(f => f[0] == 0xE1)[13] == 4, "default interval");

        // Refusals before any write.
        foreach (var (bad, context) in new (FeedLink, string)[]
        {
            (new FeedLink(0xFF, 4) { Firmware = [0xD6, 0x14, 1, 2] }, "firmware"),
            (new FeedLink(0xFF, 4) { Mode = 0x04 }, "static image mode"),
            (new FeedLink(0xFF, 4) { Power = 2 }, "panel off"),
            (new FeedLink(0xFF, 4) { Selector = 0 }, "selector"),
            (new FeedLink(0xFF, 4) { BusConflict = true }, "bus conflict"),
        })
        {
            MustFail<InvalidOperationException>(() => LcdFeed.Prepare(bad), context);
            Check(!bad.Log.Any(entry => entry.StartsWith("W:")), context + " sent a write");
        }

        // Unconfirmed widgets stop before the save; any state change stops the feed.
        var ignored = new FeedLink(0xFF, 4) { IgnoreWidgets = true };
        MustFail<LcdFeedException>(() => LcdFeed.Prepare(ignored), "unconfirmed widgets");
        Check(!ignored.Log.Contains("W:AA"), "no save without confirmed widgets");
        var changedBySave = new FeedLink(0xFF, 4) { ChangeOn = 0xAA };
        MustFail<LcdFeedException>(() => LcdFeed.Prepare(changedBySave), "state changed by the save");
        var changedByFeed = new FeedLink(0xFF, 4) { ChangeOn = 0xE3 };
        string kept = LcdFeed.Prepare(changedByFeed);
        MustFail<LcdFeedException>(() => LcdFeed.SendFirst(changedByFeed, kept, sample), "state changed by the first reading");
        // Removing the readings: every widget off, confirmed by DF, then saved and confirmed again.
        var hide = new FeedLink(LcdFeed.Widgets, 4);
        LcdFeed.HideReadings(hide);
        Check(string.Join(",", hide.Log) ==
            "R:D6,R:DE,R:D8,R:DF,W:E1,R:DF,R:DE,R:D8,R:DF,W:AA,T:2000,R:DE,R:D8,R:DF", "hide order " + string.Join(",", hide.Log));
        byte[] off = hide.Frames.Single(f => f[0] == 0xE1);
        Check(off.Skip(5).Take(8).All(b => b == 0) && off[13] == 4 && off.Skip(14).All(b => b == 0), "hide clears every widget and keeps the interval");
        var alreadyHidden = new FeedLink(0, 4);
        LcdFeed.HideReadings(alreadyHidden);
        Check(!alreadyHidden.Log.Contains("W:E1") && alreadyHidden.Log.Contains("W:AA"), "already hidden is still saved");
        var hideIgnored = new FeedLink(LcdFeed.Widgets, 4) { IgnoreWidgets = true };
        MustFail<LcdFeedException>(() => LcdFeed.HideReadings(hideIgnored), "unconfirmed hide");
        Check(!hideIgnored.Log.Contains("W:AA"), "no save when the hide is unconfirmed");
        var hideOff = new FeedLink(LcdFeed.Widgets, 4) { Power = 2 };
        MustFail<LcdFeedException>(() => LcdFeed.HideReadings(hideOff), "hide with the panel off");
        Check(!hideOff.Log.Any(entry => entry.StartsWith("W:")), "hide refused before any write");

        var failing = new FeedLink(0xFF, 4) { FailOn = 0xE3 };
        kept = LcdFeed.Prepare(failing);
        MustFail<InvalidOperationException>(() => LcdFeed.Send(failing, sample), "write failure");
    }

    private sealed class FeedLink(byte overlay, byte interval) : IPanelLink
    {
        public byte[] Firmware { get; init; } = [0xD6, 0x12, 1, 2];
        public byte Mode { get; set; } = 0x06;
        public byte Power { get; init; } = 1;
        public byte Selector { get; init; } = 1;
        public bool BusConflict { get; init; }
        public bool IgnoreWidgets { get; init; }
        public byte ChangeOn { get; init; }
        public byte FailOn { get; init; }
        public List<string> Log { get; } = [];
        public List<byte[]> Frames { get; } = [];
        private byte widgets = overlay, seconds = interval;

        public byte[] Read(byte[] frame)
        {
            Log.Add($"R:{frame[0]:X2}");
            return frame[0] switch
            {
                0xD6 => Firmware,
                0xDE => [0xDE, Mode, Power, 2],
                0xD8 => [0xD8, Selector, 1, 2],
                0xDF => [0xDF, widgets, seconds, 2],
                _ => throw new InvalidOperationException("Unexpected query"),
            };
        }

        public void Write(byte[] frame)
        {
            Log.Add($"W:{frame[0]:X2}");
            Frames.Add(frame);
            if (frame[0] == FailOn) throw new InvalidOperationException("Simulated NVIDIA status -1.");
            if (frame[0] == ChangeOn) Mode = 0x02;
            if (frame[0] == 0xE1 && !IgnoreWidgets)
            {
                widgets = 0;
                for (int bit = 0; bit < 8; bit++) widgets |= (byte)(frame[5 + bit] << bit);
                seconds = frame[13];
            }
        }

        public void CheckBus()
        {
            if (BusConflict) throw new InvalidOperationException("Simulated OpenRGB conflict.");
        }

        public void Wait(int milliseconds) => Log.Add($"T:{milliseconds}");
    }

    private static BitmapSource Flat(Color color)
    {
        BitmapSource bitmap = Bitmap(320, 170, (_, _) => color);
        bitmap.Freeze();
        return bitmap;
    }

    private static void CheckUploadPayloads()
    {
        // Green then blue at 250 ms must reproduce the payload that played on the card on 8 December 2026,
        // except that frame 0 now repeats the first visible frame instead of being red.
        var greenBlue = new PreviewMedia([new PreviewFrame(Flat(Colors.Lime), 250), new PreviewFrame(Flat(Blue), 250)], null);
        LcdPayload upload = LcdMediaEncoder.PrepareUpload(greenBlue, 1, .5, .5);
        byte[] verified = Convert.FromHexString(
            "0300" + "270000004001AA000300" + "2F0000004001AA000300" + "370000004001AA000300" +
            "FFFFE00781D4E007" + "FFFFE00781D4E007" + "FFFF1F0081D41F00");
        Check(upload.Data.AsSpan().SequenceEqual(verified), "upload matches the hardware-verified payload layout");
        Check(upload.FrameCount == 3 && upload.LeadingFrames == 1 && upload.VisibleFrames == 2 &&
            upload.DelayMs == 250 && upload.Pages == 1, "upload frame counts and timing");
        byte[] header = GifUpload.Header(upload);
        Check(header.AsSpan(0, 19).SequenceEqual(Convert.FromHexString(
            "F1CB55AC38" + "00000000" + "02" + "00000001" + "0003" + "FA" + "01" + "00")) &&
            header.Length == 256 && header.Skip(19).All(b => b == 0),
            "upload header matches the verified trial header");
        Check(GifUpload.EraseWait(upload.Data.Length) == 1400, "small upload erase wait");

        // A still image becomes a placeholder plus one RLE frame, which the panel then holds.
        BitmapSource striped = Bitmap(320, 170, (x, _) => x % 2 == 0 ? Red : Blue);
        striped.Freeze();
        LcdPayload still = LcdMediaEncoder.PrepareUpload(new PreviewMedia([new PreviewFrame(striped, 0)], 0), 1, .5, .5);
        var stripedBytes = new byte[108800];
        ImageRaster.Render(striped, 1, .5, .5).CopyPixels(stripedBytes, 640, 0);
        Check(still.FrameCount == 2 && still.VisibleFrames == 1 && still.DelayMs == 250, "still upload is two frames");
        Check(BinaryPrimitives.ReadUInt16LittleEndian(still.Data.AsSpan(10)) == 3 &&
            BinaryPrimitives.ReadUInt16LittleEndian(still.Data.AsSpan(20)) == 3, "still upload uses RLE entries");
        Check(ExpandFrame(still.Data, 0).AsSpan().SequenceEqual(stripedBytes) &&
            ExpandFrame(still.Data, 1).AsSpan().SequenceEqual(stripedBytes), "still upload frames round trip");
        // 22-byte table plus two literal frames of 108,800 pixel bytes and two 32,767-pixel tokens:
        // four 64 KiB blocks at 2 s, then 1 s.
        Check(still.Data.Length == 22 + 2 * 108_804 && GifUpload.Header(still)[17] == 2 &&
            GifUpload.EraseWait(still.Data.Length) == 9000, "large upload uses 64 KiB preparation");

        var tooMany = new PreviewMedia(Enumerable.Repeat(new PreviewFrame(Flat(Red), 40), 256).ToArray(), null);
        MustFail<InvalidDataException>(() => LcdMediaEncoder.PrepareUpload(tooMany, 1, .5, .5), "256 visible frames rejected");
        Check(LcdMediaEncoder.Prepare(tooMany, 1, .5, .5).FrameCount == 256, "export still allows 256 frames");
        MustFail<ArgumentException>(() => GifUpload.Validate(LcdMediaEncoder.Prepare(greenBlue, 1, .5, .5)),
            "export payload refused for upload");
        var oversized = upload with { Data = new byte[GifUpload.MaxPayloadBytes + 1] };
        MustFail<InvalidOperationException>(() => GifUpload.Validate(oversized), "payload above 3 MiB refused");
    }

    private static void CheckUploadSequence()
    {
        LcdPayload small = LcdMediaEncoder.PrepareUpload(
            new PreviewMedia([new PreviewFrame(Flat(Colors.Lime), 250), new PreviewFrame(Flat(Blue), 250)], null), 1, .5, .5);
        var multi = small with { Data = Enumerable.Range(0, 700).Select(i => (byte)(i * 7)).ToArray() };

        // From the original loop on bank 1: select GIF mode, upload, confirm bank 2.
        var link = new FakeLink(mode: 0x0B, selector: 1);
        var result = new GifUpload(link).Run(multi);
        Check(result.Bank == 2 && result.Pages == 3, "upload result");
        Check(string.Join(",", link.Log) ==
            "R:D6,R:DE,R:D8,W:E5-06,R:DE,T:2000,W:F2-01,T:500,W:F1,T:1400,W:page,W:page,W:page,T:500,W:F2-02,R:D8,R:DE",
            "upload order and waits: " + string.Join(",", link.Log));
        Check(link.Pages.SelectMany(p => p).Take(700).SequenceEqual(multi.Data) &&
            link.Pages.SelectMany(p => p).Skip(700).All(b => b == 0) && link.Pages.All(p => p.Length == 256),
            "pages carry the payload with zero padding");

        // Already in GIF mode on bank 2: no selection, expect bank 1.
        link = new FakeLink(mode: 0x06, selector: 2);
        Check(new GifUpload(link).Run(small).Bank == 1 && !link.Log.Contains("W:E5-06"), "upload from GIF mode on bank 2");

        // Refusals before any write.
        foreach (var (bad, context) in new (FakeLink, string)[]
        {
            (new FakeLink(0x0B, 1) { Firmware = [0xD6, 0x14, 1, 2] }, "firmware"),
            (new FakeLink(0x03, 1), "unknown starting screen"),
            (new FakeLink(0x0B, 1) { Power = 2 }, "panel off"),
            (new FakeLink(0x0B, 0), "unknown selector"),
            (new FakeLink(0x0B, 1) { BusConflictAt = 0 }, "bus conflict"),
        })
        {
            var error = MustFail<GifUploadException>(() => new GifUpload(bad).Run(small), context);
            Check(!error.PanelMayExpectData && !bad.Log.Any(entry => entry.StartsWith("W:")), context + " sent a write");
        }

        // Failures during the transfer stop at once and warn that the panel may expect data.
        foreach (var (failAt, expectData) in new[] { ("W:F2-01", false), ("W:F1", true), ("W:page", true), ("W:F2-02", true) })
        {
            var failing = new FakeLink(0x0B, 1) { FailWrite = failAt };
            var error = MustFail<GifUploadException>(() => new GifUpload(failing).Run(multi), failAt);
            Check(error.PanelMayExpectData == expectData && failing.Log[^1] == failAt, failAt + " stopped without further traffic");
        }
        // Checks run before D6, DE, D8, E5, DE, F2 01, F1, then every 32 pages: the eighth precedes page 1.
        var conflict = new FakeLink(0x0B, 1) { BusConflictAt = 7 };
        MustFail<GifUploadException>(() => new GifUpload(conflict).Run(multi), "bus conflict during transfer");
        Check(conflict.Log.Last(entry => entry.StartsWith("W:")) == "W:F1" && !conflict.Log.Contains("W:page"),
            "bus conflict before the first page stops the transfer");

        var unchanged = new FakeLink(0x0B, 1) { SelectorAfter = 1 };
        var bank = MustFail<GifUploadException>(() => new GifUpload(unchanged).Run(small), "bank not switched");
        Check(bank.PanelMayExpectData && unchanged.Log[^1] == "R:D8", "bank mismatch stops after the readback");
        var notGif = new FakeLink(0x0B, 1) { ModeAfterSelect = 0x0B };
        MustFail<GifUploadException>(() => new GifUpload(notGif).Run(small), "GIF mode not confirmed");
        Check(notGif.Log[^1] == "R:DE" && !notGif.Log.Contains("W:F2-01"), "no upload without GIF mode");
    }

    private sealed class FakeLink(byte mode, int selector) : IPanelLink
    {
        public byte[] Firmware { get; init; } = [0xD6, 0x12, 1, 2];
        public byte Power { get; init; } = 1;
        public int SelectorAfter { get; init; } = 3 - selector;
        public byte ModeAfterSelect { get; init; } = 0x06;
        public string FailWrite { get; init; }
        public int BusConflictAt { get; init; } = -1;
        public List<string> Log { get; } = [];
        public List<byte[]> Pages { get; } = [];
        private byte currentMode = mode;
        private bool finished;
        private int checks;

        public byte[] Read(byte[] frame)
        {
            Log.Add($"R:{frame[0]:X2}");
            return frame[0] switch
            {
                0xD6 => Firmware,
                0xDE => [0xDE, currentMode, Power, 1],
                0xD8 => [0xD8, (byte)(finished ? SelectorAfter : selector), 1, 1],
                _ => throw new InvalidOperationException("Unexpected query"),
            };
        }

        public void Write(byte[] frame)
        {
            bool command = frame[1] == 0xCB && frame[2] == 0x55 && frame[0] is 0xE5 or 0xF1 or 0xF2;
            string entry = !command ? "W:page" : frame[0] == 0xF1 ? "W:F1" : $"W:{frame[0]:X2}-{frame[5]:X2}";
            Log.Add(entry);
            if (entry == "W:page") Pages.Add(frame);
            if (entry == FailWrite) throw new InvalidOperationException("Simulated NVIDIA status -1.");
            if (entry == "W:E5-06") currentMode = ModeAfterSelect;
            if (entry == "W:F2-02") finished = true;
        }

        public void CheckBus()
        {
            if (checks++ == BusConflictAt) throw new InvalidOperationException("Simulated OpenRGB conflict.");
        }

        public void Wait(int milliseconds) => Log.Add($"T:{milliseconds}");
    }

    private static T MustFail<T>(Action action, string context) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new Exception("Check failed: " + context + " did not fail");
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

    internal static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("Check failed: " + name);
    }
}
