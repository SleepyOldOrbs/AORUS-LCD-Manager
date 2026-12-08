using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AorusLcdManager;

// FrameCount counts every table entry, including a leading placeholder.
internal sealed record LcdPayload(byte[] Data, int FrameCount, int DelayMs, bool ExactTiming, int LeadingFrames = 0)
{
    internal int Pages => Data.Length / 256 + 1;
    internal int VisibleFrames => FrameCount - LeadingFrames;
}

internal static class LcdMediaEncoder
{
    private const int MaxFrames = 256;
    private const int TableEntrySize = 10;
    private const int StillUploadDelayMs = 250;

    // Export format: raw RGB565 for a still image, RLE animation otherwise.
    internal static LcdPayload Prepare(PreviewMedia media, double zoom, double x, double y) =>
        Build(media, zoom, x, y, upload: false);

    // F1.2 upload format. The panel resumes GIF playback at frame 1 after a screen selection, an upload
    // finish or a loop wrap, so frame 0 is a copy of the first visible frame. A still image is stored as
    // that placeholder plus one RLE frame, which the panel then holds.
    internal static LcdPayload PrepareUpload(PreviewMedia media, double zoom, double x, double y) =>
        Build(media, zoom, x, y, upload: true);

    private static LcdPayload Build(PreviewMedia media, double zoom, double x, double y, bool upload)
    {
        bool animated = media.Frames.Count > 1;
        int maxVisible = upload ? MaxFrames - 1 : MaxFrames;
        if (media.Frames.Count > maxVisible)
            throw new InvalidDataException($"Uploads support up to {maxVisible} frames.");

        int sourceDuration = media.Frames.Sum(frame => frame.DelayMs);
        int step = animated ? CommonDelay(media.Frames) : 0;
        bool exact = !animated || sourceDuration / step <= maxVisible;
        int delay = !animated ? (upload ? StillUploadDelayMs : 0)
            : exact ? step : Math.Clamp((int)Math.Round((double)sourceDuration / media.Frames.Count), 1, 255);
        int visible = animated && exact ? sourceDuration / step : media.Frames.Count;
        bool rle = animated || upload;

        var frames = new List<(byte[] Pixels, int Copies)>(media.Frames.Count + 1);
        foreach (PreviewFrame frame in media.Frames)
        {
            var image = ImageRaster.Render(frame.Image, zoom, x, y);
            var pixels = new byte[ImageRaster.Width * ImageRaster.Height * 2];
            image.CopyPixels(pixels, ImageRaster.Width * 2, 0);
            int copies = animated && exact ? frame.DelayMs / step : 1;
            frames.Add((rle ? EncodeRle(pixels) : pixels, copies));
        }
        int leading = upload ? 1 : 0;
        if (upload)
            frames.Insert(0, (frames[0].Pixels, 1));
        int count = visible + leading;

        int start = 2 + count * TableEntrySize;
        var data = new byte[start + frames.Sum(frame => frame.Pixels.Length * frame.Copies)];
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)count);
        int entry = 2;
        foreach (var frame in frames)
        {
            for (int i = 0; i < frame.Copies; i++)
            {
                frame.Pixels.CopyTo(data, start);
                start += frame.Pixels.Length;
                Span<byte> descriptor = data.AsSpan(entry, TableEntrySize);
                BinaryPrimitives.WriteUInt32LittleEndian(descriptor, (uint)(start - 1));
                BinaryPrimitives.WriteUInt16LittleEndian(descriptor[4..], ImageRaster.Width);
                BinaryPrimitives.WriteUInt16LittleEndian(descriptor[6..], ImageRaster.Height);
                BinaryPrimitives.WriteUInt16LittleEndian(descriptor[8..], rle ? (ushort)3 : (ushort)1);
                entry += TableEntrySize;
            }
        }

        return new LcdPayload(data, count, delay, exact, leading);
    }

    internal static void SaveArchive(string path, LcdPayload payload)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                WriteArchive(output, payload);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (created)
                File.Delete(temp);
        }
    }

    internal static void WriteArchive(Stream output, LcdPayload payload)
    {
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        using (Stream binary = archive.CreateEntry("payload.bin").Open())
            binary.Write(payload.Data);
        using Stream details = archive.CreateEntry("manifest.json").Open();
        JsonSerializer.Serialize(details, new
        {
            width = ImageRaster.Width,
            height = ImageRaster.Height,
            pixels = "RGB565 little-endian",
            encoding = payload.DelayMs == 0 ? "static" : "animation-rle",
            frameCount = payload.FrameCount,
            frameDelayMs = payload.DelayMs,
            exactSourceTiming = payload.ExactTiming,
            payloadBytes = payload.Data.Length,
            transferPages = payload.Pages,
        });
    }

    private static int CommonDelay(IReadOnlyList<PreviewFrame> frames)
    {
        int divisor = 0;
        foreach (var frame in frames)
        {
            int duration = frame.DelayMs;
            while (duration != 0)
                (divisor, duration) = (duration, divisor % duration);
        }

        for (int step = Math.Min(divisor, 255); step > 1; step--)
            if (divisor % step == 0)
                return step;
        return 1;
    }

    private static byte[] EncodeRle(byte[] input)
    {
        const int maxTokenPixels = 0x7FFF;
        ReadOnlySpan<ushort> pixels = MemoryMarshal.Cast<byte, ushort>(input);
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        int position = 0;
        while (position < pixels.Length)
        {
            int end = Math.Min(position + maxTokenPixels, pixels.Length);
            int repeatStart = end;
            int repeatEnd = end;
            if (end - position >= 4)
            {
                for (int next = position; next + 2 < end; next++)
                {
                    if (pixels[next] != pixels[next + 1] || pixels[next] != pixels[next + 2])
                        continue;

                    repeatStart = next;
                    repeatEnd = next + 3;
                    while (repeatEnd < end && pixels[repeatEnd] == pixels[next])
                        repeatEnd++;
                    break;
                }
            }

            int literals = repeatStart - position;
            if (literals > 0)
            {
                writer.Write((ushort)literals);
                writer.Write(input, position * 2, literals * 2);
            }
            if (repeatEnd > repeatStart)
            {
                writer.Write((ushort)(0x8000 | (repeatEnd - repeatStart)));
                writer.Write(pixels[repeatStart]);
            }
            position = repeatEnd;
        }
        return output.ToArray();
    }
}
