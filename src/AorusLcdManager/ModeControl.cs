namespace AorusLcdManager;

internal enum Screen : byte
{
    BuiltIn2 = 0x02,
    UploadedAnimation = 0x06,
    OriginalLoop = 0x0B,
}

internal interface IPanelTransport
{
    byte[] ReadFirmware();
    byte[] ReadMode();
    void Select(Screen screen);
}

internal sealed class ModeControl(IPanelTransport panel)
{
    internal Screen Read()
    {
        byte[] firmware = panel.ReadFirmware();
        if (!firmware.AsSpan().SequenceEqual(new byte[] { 0xD6, 0x12, 0x01, 0x02 }))
            throw new InvalidOperationException($"Unverified LCD firmware reply ({Convert.ToHexString(firmware)}).");

        return ReadScreen();
    }

    internal Screen Apply(Screen target)
    {
        if (target is not (Screen.OriginalLoop or Screen.BuiltIn2 or Screen.UploadedAnimation))
            throw new ArgumentOutOfRangeException(nameof(target));

        if (Read() == target)
            return target;

        panel.Select(target);
        if (ReadScreen() != target)
            throw new InvalidOperationException("The panel did not report the requested screen after the change.");

        return target;
    }

    private Screen ReadScreen()
    {
        byte[] reply = panel.ReadMode();
        if (reply.Length != 4 || reply[0] != 0xDE || reply[2] != 1 ||
            (Screen)reply[1] is not (Screen.BuiltIn2 or Screen.OriginalLoop or Screen.UploadedAnimation))
            throw new InvalidOperationException($"Unsupported starting screen or power state ({Convert.ToHexString(reply)}).");

        return (Screen)reply[1];
    }
}
