using System;
using System.Security.Cryptography;

namespace AorusLcd.Diagnostics
{
    // Loaded only by the fixed two-bank diagnostic trial, never linked into the desktop app.
    public static partial class ModeQuery
    {
        public static Result TransferGifTwoBankTrialFrame(byte[] frame, bool readReply)
        {
            if (frame == null)
                throw new ArgumentNullException("frame");
            var request = (byte[])frame.Clone();
            CheckGifTwoBankTrialFrame(request, readReply);
            return Exchange(request, readReply);
        }

        public static void CheckGifTwoBankTrialFrame(byte[] frame, bool readReply)
        {
            if (frame == null || frame.Length != 256)
                throw new ArgumentException("Expected exactly 256 bytes.");

            bool query = frame[0] == 0xD6 || frame[0] == 0xDE || frame[0] == 0xD8;
            bool mode = frame[0] == 0xE5 && (frame[5] == 0x02 || frame[5] == 0x06 || frame[5] == 0x0B);
            if ((query && readReply) || (mode && !readReply))
            {
                if (frame[1] != 0xCB || frame[2] != 0x55 || frame[3] != 0xAC || frame[4] != 0x38)
                    throw new ArgumentException("Invalid LCD trial command prefix.");
                for (int i = mode ? 6 : 5; i < frame.Length; i++)
                    if (frame[i] != 0)
                        throw new ArgumentException("Invalid LCD trial command padding.");
                return;
            }

            if (!readReply)
            {
                using (var sha256 = SHA256.Create())
                {
                    string digest = BitConverter.ToString(sha256.ComputeHash(frame)).Replace("-", "");
                    switch (digest)
                    {
                        // Begin, three-frame header, red/green/blue page, finish from Prepare-GifBank1Trial.ps1.
                        case "A028AA01E5A9B1EA1E86ABCD92F3377FB5C74A0A146365AA58B6DDD1C60FF8AC":
                        case "D81B55FF89AC4999830AFF4CDFBA8D8B41BE835030A430BE42A3C78667A19993":
                        case "4BF9C9B8A76C927F6B0524DAEC539F746B33C0ECC1A197D8545D6BEFE3767D35":
                        case "B5BACCB9B0DEAA870B29BBFE7B94FD2EF61D2917F6F2046D63E0E73CB993B72A":
                            return;
                    }
                }
            }

            // No save (AA) or other command belongs to this trial.
            throw new ArgumentException("Request is outside the fixed two-bank GIF trial.");
        }
    }
}
