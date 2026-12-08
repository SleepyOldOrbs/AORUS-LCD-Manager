using System.IO;

namespace AorusLcdManager;

internal sealed record UploadEstimate(bool Fits, string Reason, int Bytes, int Pages, int VisibleFrames, int DelayMs, TimeSpan Duration);

internal static class UploadCheck
{
    // Measured on the card: 8 December 2026, 1,042 pages in 21.8 s end to end (see docs/Legacy-LCD.md).
    internal const int PageMilliseconds = 7;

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

    /// <summary>
    /// Whether Upload to LCD… may be chosen: media is open, nothing else runs, and the newest size check found that the
    /// current crop fits.
    /// </summary>
    internal static bool CanUpload(bool working, bool hasMedia, bool checking, UploadEstimate estimate) =>
        !working && hasMedia && !checking && estimate?.Fits == true;
}
