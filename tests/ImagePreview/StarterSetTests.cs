using System.IO;
using AorusLcdManager;

internal static class StarterSetTests
{
    private static readonly string[] Names =
        ["plasma", "aurora", "starfield", "synthwave-grid", "rain", "embers", "stickman"];

    public static void Run()
    {
        foreach (string name in Names)
        {
            using Stream stream = typeof(LcdMediaEncoder).Assembly.GetManifestResourceStream("Starter/" + name + ".gif");
            ImagePreviewTests.Check(stream != null, "starter " + name + " resource");
            if (stream == null) continue;
            PreviewMedia media = PreviewMedia.Load(stream);
            ImagePreviewTests.Check(media.Frames[0].Image.PixelWidth == 320 && media.Frames[0].Image.PixelHeight == 170
                && media.Frames.Count > 1, "starter " + name + " is 320x170 and animated");
            LcdPayload payload = LcdMediaEncoder.PrepareUpload(media, 1, .5, .5);
            ImagePreviewTests.Check(payload.Data.Length <= 524_288 && payload.VisibleFrames <= 255,
                "starter " + name + " within budget");
            GifUpload.Validate(payload);
        }
    }
}
