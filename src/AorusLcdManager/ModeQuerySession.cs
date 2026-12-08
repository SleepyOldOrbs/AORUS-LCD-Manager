namespace AorusLcd.Diagnostics;

// App-only extension of the diagnostic transport: one NVAPI session for a multi-frame upload,
// so each 256-byte page does not reinitialize the driver. Callers enforce the frame sequence.
public static partial class ModeQuery
{
    internal static T WithSession<T>(Func<Func<byte[], bool, Result>, T> body) =>
        WithBoard(gpu => body((frame, readReply) =>
        {
            if (frame is not { Length: 256 })
                throw new ArgumentException("Expected exactly 256 bytes.");
            return TransferFrame(gpu, (byte[])frame.Clone(), readReply);
        }));
}
