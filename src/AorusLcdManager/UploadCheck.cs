using System.IO;

namespace AorusLcdManager;

internal sealed record UploadEstimate(bool Fits, string Reason, int Bytes, int Pages, int VisibleFrames, int DelayMs, TimeSpan Duration);

internal static class UploadCheck
{
    // Conservative placeholder until the per-page transfer time is measured on hardware.
    internal const int PageMilliseconds = 40;

    // The 2000 + 500 + 500 ms waits around the transfer plus 500 ms for the queries and selection.
    internal const int FixedWaitMilliseconds = 3500;

    internal static UploadEstimate Evaluate(PreviewMedia media, double zoom, double x, double y)
    {
        try
        {
            LcdPayload payload = LcdMediaEncoder.PrepareUpload(media, zoom, x, y);
            int bytes = payload.Data.Length;
            var duration = TimeSpan.FromMilliseconds(
                FixedWaitMilliseconds + GifUpload.EraseWait(bytes) + (long)payload.Pages * PageMilliseconds);
            try
            {
                GifUpload.Validate(payload);
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException)
            {
                return new UploadEstimate(false, error.Message, bytes, payload.Pages, payload.VisibleFrames, payload.DelayMs, duration);
            }
            return new UploadEstimate(true, "", bytes, payload.Pages, payload.VisibleFrames, payload.DelayMs, duration);
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException)
        {
            return new UploadEstimate(false, error.Message, 0, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
