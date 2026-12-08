namespace AorusLcdManager;

internal sealed class LcdFeedException(string message) : InvalidOperationException(message);

// Live GPU readings on the F1.2 panel, as verified on hardware on 8 December 2026 (docs/Legacy-LCD.md):
// E1 selects the overlay widgets, AA saves the configuration so the first E3's settings reload changes
// nothing, and E3 carries the readings. Every failure or unexpected readback stops the feed.
internal static class LcdFeed
{
    // DF/E1 widget bits: temperature, clock, load, fan, memory clock, memory load, FPS, power.
    // NVML has no fan RPM or frame rate, so those two widgets are turned off rather than shown as 0.
    internal const byte Widgets = 0b1011_0111;
    private const byte DefaultIntervalSeconds = 4;

    // Prepares the panel and returns its state, which must stay unchanged while the feed runs.
    internal static string Prepare(IPanelLink link) => SelectAndSave(link, Widgets);

    // Turns every reading widget off and saves that, so the panel draws no readings, even after a restart.
    // With all flags clear the widget selector at 0x2B88 empties its buffer and returns (0x2C56).
    internal static void HideReadings(IPanelLink link) => SelectAndSave(link, 0);

    private static string SelectAndSave(IPanelLink link, byte widgets)
    {
        byte[] firmware = Query(link, 0xD6);
        if (!firmware.AsSpan().SequenceEqual(new byte[] { 0xD6, 0x12, 0x01, 0x02 }))
            throw new LcdFeedException($"Unverified LCD firmware reply ({Convert.ToHexString(firmware)}).");

        byte[] mode = Query(link, 0xDE);
        if (mode[2] != 1 || mode[1] is not (0x02 or 0x06 or 0x0B))
            throw new LcdFeedException($"Unsupported screen or power state ({Convert.ToHexString(mode)}).");
        int selector = Query(link, 0xD8)[1];
        if (selector is not (1 or 2))
            throw new LcdFeedException($"Unexpected GIF bank selector {selector}.");

        byte[] overlay = Query(link, 0xDF);
        if (overlay[1] != widgets)
        {
            byte interval = overlay[2] is >= 1 and <= 60 ? overlay[2] : DefaultIntervalSeconds;
            Write(link, WidgetFrame(widgets, interval));
            byte[] applied = Query(link, 0xDF);
            if (applied[1] != widgets || applied[2] != interval)
                throw new LcdFeedException($"The panel did not confirm the widget selection ({Convert.ToHexString(applied)}).");
        }

        string before = State(link);
        Write(link, GifUpload.Command(0xAA));
        link.Wait(2000);
        RequireState(link, before, "after saving");
        return before;
    }

    // The first E3 after a panel restart reloads the saved configuration; Prepare saved the live one.
    internal static void SendFirst(IPanelLink link, string state, GpuSample sample)
    {
        Send(link, sample);
        link.Wait(1000);
        RequireState(link, state, "after the first reading");
    }

    internal static void Send(IPanelLink link, GpuSample sample) => Write(link, SensorFrame(sample));

    // E3 layout decoded at 0x7EF4: temperature, clock (BE), load, fan RPM (BE), memory clock (BE),
    // memory load, FPS (BE), power in watts (BE). Unavailable readings are sent as 0.
    internal static byte[] SensorFrame(GpuSample sample)
    {
        int temperature = (int)Math.Min(sample.TemperatureCelsius ?? 0, 255);
        int clock = (int)Math.Min(sample.ClockMegahertz ?? 0, 65535);
        int load = (int)Math.Min(sample.LoadPercent ?? 0, 100);
        int memoryClock = (int)Math.Min(sample.MemoryClockMegahertz ?? 0, 65535);
        int memoryLoad = (int)Math.Min(sample.MemoryLoadPercent ?? 0, 100);
        // The power formatter at 0x32E0 shows only the last three digits.
        int power = sample.PowerWatts is double watts ? (int)Math.Clamp(Math.Round(watts), 0, 999) : 0;
        return GifUpload.Command(0xE3,
            (byte)temperature,
            (byte)(clock >> 8), (byte)clock,
            (byte)load,
            0, 0,
            (byte)(memoryClock >> 8), (byte)memoryClock,
            (byte)memoryLoad,
            0, 0,
            (byte)(power >> 8), (byte)power);
    }

    internal static byte[] WidgetFrame(byte widgets, byte intervalSeconds)
    {
        var flags = new byte[9];
        for (int bit = 0; bit < 8; bit++)
            flags[bit] = (byte)((widgets >> bit) & 1);
        flags[8] = intervalSeconds;
        return GifUpload.Command(0xE1, flags);
    }

    // Screen and power (DE 1-2), GIF selector (D8 1) and the widget flags and interval (DF 1-2).
    private static string State(IPanelLink link)
    {
        byte[] mode = Query(link, 0xDE), bank = Query(link, 0xD8), overlay = Query(link, 0xDF);
        return $"{mode[1]:X2}{mode[2]:X2}/{bank[1]:X2}/{overlay[1]:X2}{overlay[2]:X2}";
    }

    private static void RequireState(IPanelLink link, string expected, string stage)
    {
        string state = State(link);
        if (state != expected)
            throw new LcdFeedException($"The panel changed {stage} ({expected} → {state}). The LCD feed stopped.");
    }

    private static byte[] Query(IPanelLink link, byte opcode)
    {
        link.CheckBus();
        byte[] reply = link.Read(GifUpload.Command(opcode));
        if (reply is not { Length: 4 } || reply[0] != opcode)
            throw new LcdFeedException($"Unexpected LCD reply ({(reply == null ? "none" : Convert.ToHexString(reply))}).");
        return reply;
    }

    private static void Write(IPanelLink link, byte[] frame)
    {
        link.CheckBus();
        link.Write(frame);
    }
}
