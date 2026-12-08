using System;

namespace AorusLcd.Diagnostics
{
    // Loaded only by the GIF mode check. Queries and unsaved screen selection; no uploads or saves.
    public static partial class ModeQuery
    {
        public static Result TransferGifModeCheckFrame(byte[] frame, bool readReply)
        {
            if (frame == null)
                throw new ArgumentNullException("frame");
            var request = (byte[])frame.Clone();
            CheckGifModeCheckFrame(request, readReply);
            return Exchange(request, readReply);
        }

        public static void CheckGifModeCheckFrame(byte[] frame, bool readReply)
        {
            if (frame == null || frame.Length != 256)
                throw new ArgumentException("Expected exactly 256 bytes.");

            bool query = frame[0] == 0xD6 || frame[0] == 0xDE || frame[0] == 0xD8;
            bool mode = frame[0] == 0xE5 && (frame[5] == 0x02 || frame[5] == 0x06 || frame[5] == 0x0B);
            if (!((query && readReply) || (mode && !readReply)))
                throw new ArgumentException("Request is outside the GIF mode check.");
            if (frame[1] != 0xCB || frame[2] != 0x55 || frame[3] != 0xAC || frame[4] != 0x38)
                throw new ArgumentException("Invalid LCD command prefix.");
            for (int i = mode ? 6 : 5; i < frame.Length; i++)
                if (frame[i] != 0)
                    throw new ArgumentException("Invalid LCD command padding.");
        }
    }
}
