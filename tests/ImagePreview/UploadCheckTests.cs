using System.Windows.Media;
using System.Windows.Media.Imaging;
using AorusLcdManager;

internal static class UploadCheckTests
{
    public static void Run()
    {
        var greenBlue = new PreviewMedia([new PreviewFrame(Solid(0, 255, 0), 250), new PreviewFrame(Solid(0, 0, 255), 250)], null);
        UploadEstimate small = UploadCheck.Evaluate(greenBlue, 1, .5, .5);
        ImagePreviewTests.Check(small.Fits && small.Bytes == 56 && small.Pages == 1 && small.VisibleFrames == 2 &&
            small.DelayMs == 250, "small animation fits with the verified byte count");
        ImagePreviewTests.Check(small.Duration == TimeSpan.FromMilliseconds(
            3500 + 1400 + 1 * 7), "small animation duration");

        var flat = Solid(255, 0, 0);
        var tooMany = new PreviewMedia(Enumerable.Repeat(new PreviewFrame(flat, 40), 256).ToArray(), null);
        UploadEstimate many = UploadCheck.Evaluate(tooMany, 1, .5, .5);
        ImagePreviewTests.Check(!many.Fits && many.Reason.Contains("255") && many.Bytes == 0, "256 frames are too many to upload");

        var stripes = Stripes();
        var heavy = new PreviewMedia(Enumerable.Repeat(new PreviewFrame(stripes, 40), 30).ToArray(), null);
        UploadEstimate big = UploadCheck.Evaluate(heavy, 1, .5, .5);
        ImagePreviewTests.Check(!big.Fits && big.Reason.Contains(GifUpload.MaxPayloadBytes.ToString("N0")) &&
            big.Bytes > GifUpload.MaxPayloadBytes,
            "oversized animation reports the 3 MiB limit");

        CheckUploadGate(small, big);
    }

    // Upload to LCD… is offered only for open media whose newest size check fits, while nothing else runs.
    private static void CheckUploadGate(UploadEstimate fits, UploadEstimate tooLarge)
    {
        ImagePreviewTests.Check(UploadCheck.CanUpload(working: false, hasMedia: true, checking: false, fits), "upload allowed when it fits");
        ImagePreviewTests.Check(!UploadCheck.CanUpload(working: false, hasMedia: false, checking: false, fits), "no upload without media");
        ImagePreviewTests.Check(!UploadCheck.CanUpload(working: true, hasMedia: true, checking: false, fits), "no upload while working");
        ImagePreviewTests.Check(!UploadCheck.CanUpload(working: false, hasMedia: true, checking: true, fits), "no upload while checking");
        ImagePreviewTests.Check(!UploadCheck.CanUpload(working: false, hasMedia: true, checking: false, null), "no upload before a check");
        ImagePreviewTests.Check(!UploadCheck.CanUpload(working: false, hasMedia: true, checking: false, tooLarge), "no upload when too large");
    }

    private static BitmapSource Solid(byte r, byte g, byte b) => Make((_, _) => (r, g, b));

    private static BitmapSource Stripes() => Make((x, _) => x % 2 == 0 ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)0, (byte)255));

    private static BitmapSource Make(Func<int, int, (byte R, byte G, byte B)> pixel)
    {
        var data = new byte[320 * 170 * 4];
        for (int y = 0; y < 170; y++)
            for (int x = 0; x < 320; x++)
            {
                var (r, g, b) = pixel(x, y);
                int i = (y * 320 + x) * 4;
                data[i] = b; data[i + 1] = g; data[i + 2] = r; data[i + 3] = 255;
            }
        var bitmap = BitmapSource.Create(320, 170, 96, 96, PixelFormats.Bgra32, null, data, 320 * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
