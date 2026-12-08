namespace AorusLcdManager;

// One exchange on the LCD bus. Read sends a frame and reads four bytes; Write only sends.
internal interface IGifUploadLink
{
    byte[] Read(byte[] frame);
    void Write(byte[] frame);
    void CheckBus();
    void Wait(int milliseconds);
}

internal sealed record GifUploadResult(int Bank, int Pages);

internal sealed class GifUploadException(string message, bool panelMayExpectData) : InvalidOperationException(message)
{
    // True once the upload header has been accepted: further commands could be read as image data.
    internal bool PanelMayExpectData { get; } = panelMayExpectData;
}

// The F1.2 GIF upload verified on hardware on 8 December 2026 (docs/Legacy-LCD.md):
// select GIF mode, F2 01, F1 header, 256-byte pages, F2 02, then confirm the bank switch.
// The header saves the panel's configuration. Nothing is retried; the first failure stops the upload.
internal sealed class GifUpload(IGifUploadLink link)
{
    internal const byte GifMode = 0x06;
    // Bank 2 starts at 0x01000000 and the static image area at 0x01300000.
    internal const int MaxPayloadBytes = 0x300000;
    private const int PageSize = 256;
    private const int BusCheckInterval = 32;
    private static readonly byte[] Magic = [0xCB, 0x55, 0xAC, 0x38];

    internal static void Validate(LcdPayload payload)
    {
        if (payload.LeadingFrames != 1 || payload.FrameCount < 2)
            throw new ArgumentException("Prepare the payload for upload first.", nameof(payload));
        if (payload.Data.Length > MaxPayloadBytes)
            throw new InvalidOperationException(
                $"The encoded animation is {payload.Data.Length:N0} bytes. Uploads are limited to {MaxPayloadBytes:N0} bytes; " +
                "try fewer frames, flatter colours or a shorter clip.");
    }

    internal GifUploadResult Run(LcdPayload payload, IProgress<(int Page, int Pages)> progress = null)
    {
        Validate(payload);

        byte[] firmware = Query(0xD6);
        if (!firmware.AsSpan().SequenceEqual(new byte[] { 0xD6, 0x12, 0x01, 0x02 }))
            throw new GifUploadException($"Unverified LCD firmware reply ({Convert.ToHexString(firmware)}).", false);

        byte[] mode = Query(0xDE);
        if (mode[2] != 1 || mode[1] is not (0x02 or 0x0B or GifMode))
            throw new GifUploadException($"Unsupported starting screen or power state ({Convert.ToHexString(mode)}).", false);

        int selector = Query(0xD8)[1];
        if (selector is not (1 or 2))
            throw new GifUploadException($"Unexpected GIF bank selector {selector}.", false);
        int expectedSelector = 3 - selector;

        if (mode[1] != GifMode)
        {
            Send(Command(0xE5, GifMode), false);
            RequireMode(false);
        }

        int pages = payload.Pages;
        link.Wait(2000);
        Send(Command(0xF2, 0x01), false);
        link.Wait(500);
        Send(Header(payload), false);
        // From here the panel may treat any frame as image data until the transfer completes.
        link.Wait(EraseWait(payload.Data.Length));

        for (int page = 0; page < pages; page++)
        {
            if (page % BusCheckInterval == 0)
                CheckBus(true);
            var frame = new byte[PageSize];
            int offset = page * PageSize;
            payload.Data.AsSpan(offset, Math.Min(PageSize, Math.Max(0, payload.Data.Length - offset))).CopyTo(frame);
            Send(frame, true, $"page {page + 1} of {pages}");
            progress?.Report((page + 1, pages));
        }

        link.Wait(500);
        Send(Command(0xF2, 0x02), true);

        int after = Query(0xD8, true)[1];
        if (after != expectedSelector)
            throw new GifUploadException(
                $"The panel reported GIF bank {after} after the upload instead of {expectedSelector}.", true);
        RequireMode(true);
        return new GifUploadResult(expectedSelector, pages);
    }

    // Erase preparation the vendor tool allows before the first page: 400 ms per 4 KiB below 20 KiB,
    // otherwise 2 s per 64 KiB, then 1 s.
    internal static int EraseWait(int bytes) => bytes < 20480
        ? (bytes + 4095) / 4096 * 400 + 1000
        : (bytes + 65535) / 65536 * 2000 + 1000;

    internal static byte[] Header(LcdPayload payload)
    {
        int pages = payload.Pages;
        byte eraseMode = payload.Data.Length < 20480 ? (byte)1 : (byte)2;
        return Command(0xF1,
            0, 0, 0, 0,                                   // GIF target; the panel picks the inactive bank
            2,                                            // animated storage
            (byte)(pages >> 24), (byte)(pages >> 16), (byte)(pages >> 8), (byte)pages,
            (byte)(payload.FrameCount >> 8), (byte)payload.FrameCount,
            (byte)Math.Clamp(payload.DelayMs, 1, 255),
            eraseMode,
            0);                                           // template disabled
    }

    internal static byte[] Command(byte opcode, params byte[] arguments)
    {
        var frame = new byte[PageSize];
        frame[0] = opcode;
        Magic.CopyTo(frame, 1);
        arguments.CopyTo(frame, 5);
        return frame;
    }

    private void RequireMode(bool transferred)
    {
        byte[] reply = Query(0xDE, transferred);
        if (reply[1] != GifMode || reply[2] != 1)
            throw new GifUploadException($"The panel did not report GIF mode ({Convert.ToHexString(reply)}).", transferred);
    }

    private byte[] Query(byte opcode, bool transferred = false)
    {
        CheckBus(transferred);
        byte[] reply;
        try { reply = link.Read(Command(opcode)); }
        catch (Exception error) when (error is not GifUploadException)
        {
            throw new GifUploadException(error.Message, transferred);
        }
        if (reply is not { Length: 4 } || reply[0] != opcode)
            throw new GifUploadException($"Unexpected LCD reply ({(reply == null ? "none" : Convert.ToHexString(reply))}).", transferred);
        return reply;
    }

    private void Send(byte[] frame, bool transferring, string stage = null)
    {
        if (!transferring)
            CheckBus(false);
        try { link.Write(frame); }
        catch (Exception error) when (error is not GifUploadException)
        {
            string where = stage == null ? "" : $" at {stage}";
            throw new GifUploadException($"Upload stopped{where}. {error.Message}", transferring || frame[0] == 0xF1);
        }
    }

    private void CheckBus(bool transferring)
    {
        try { link.CheckBus(); }
        catch (Exception error) when (error is not GifUploadException)
        {
            throw new GifUploadException(error.Message, transferring);
        }
    }
}
