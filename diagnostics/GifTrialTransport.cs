using System;
using System.Security.Cryptography;

namespace AorusLcd.Diagnostics
{
    // Loaded only by the fixed diagnostic trial, never linked into the desktop app.
    public static partial class ModeQuery
    {
        public static Result TransferGifTrialFrame(byte[] frame, bool readReply)
        {
            if (frame == null)
                throw new ArgumentNullException("frame");
            var request = (byte[])frame.Clone();
            CheckGifTrialFrame(request, readReply);
            return Exchange(request, readReply);
        }

        public static void CheckGifTrialFrame(byte[] frame, bool readReply)
        {
            if (frame == null || frame.Length != 256)
                throw new ArgumentException("Expected exactly 256 bytes.");

            bool query = frame[0] == 0xD6 || frame[0] == 0xDE || frame[0] == 0xD8;
            bool mode = frame[0] == 0xE5 && (frame[5] == 0x02 || frame[5] == 0x06 || frame[5] == 0x0B);
            if ((query && readReply) || (mode && !readReply))
            {
                if (frame[1] != 0xCB || frame[2] != 0x55 || frame[3] != 0xAC || frame[4] != 0x38)
                    throw new ArgumentException("Invalid LCD trial command prefix.");
                for (int i = query ? 5 : 6; i < frame.Length; i++)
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
                        // Begin, upload header, two-colour page, finish from Prepare-GifTrial.ps1.
                        case "A028AA01E5A9B1EA1E86ABCD92F3377FB5C74A0A146365AA58B6DDD1C60FF8AC":
                        case "B21ABC773C5F5CF47C761F405EF52F9093CC889E04136AC07165E8603561D333":
                        case "AB57BCEEB424B4D17F76322DDAC28D3671DE8E93405D862848D2C10EB72ECF34":
                        case "B5BACCB9B0DEAA870B29BBFE7B94FD2EF61D2917F6F2046D63E0E73CB993B72A":
                            return;
                    }
                }
            }

            throw new ArgumentException("Request is outside the fixed GIF trial.");
        }
    }
}
