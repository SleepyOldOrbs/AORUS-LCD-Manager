using System;

namespace AorusLcd.Diagnostics
{
    // Loaded only by the telemetry trial: D6/DE/D8/DF queries, one zero-padded AA save and E3 sensor frames.
    public static partial class ModeQuery
    {
        public static Result TransferTelemetryTrialFrame(byte[] frame, bool readReply)
        {
            if (frame == null)
                throw new ArgumentNullException("frame");
            var request = (byte[])frame.Clone();
            CheckTelemetryTrialFrame(request, readReply);
            return Exchange(request, readReply);
        }

        public static void CheckTelemetryTrialFrame(byte[] frame, bool readReply)
        {
            if (frame == null || frame.Length != 256)
                throw new ArgumentException("Expected exactly 256 bytes.");

            bool query = frame[0] == 0xD6 || frame[0] == 0xDE || frame[0] == 0xD8 || frame[0] == 0xDF;
            bool save = frame[0] == 0xAA;
            bool sensors = frame[0] == 0xE3;
            if (!((query && readReply) || ((save || sensors) && !readReply)))
                throw new ArgumentException("Request is outside the telemetry trial.");
            if (frame[1] != 0xCB || frame[2] != 0x55 || frame[3] != 0xAC || frame[4] != 0x38)
                throw new ArgumentException("Invalid LCD command prefix.");
            // E3 carries 13 value bytes at offsets 5-17; everything else is zero padding.
            for (int i = sensors ? 18 : 5; i < frame.Length; i++)
                if (frame[i] != 0)
                    throw new ArgumentException("Invalid LCD command padding.");
        }
    }
}
