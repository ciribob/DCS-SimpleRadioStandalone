using System;
using System.Collections.Generic;
using System.Text;

namespace SRS.Audio.ThirdParty.Opus.Core;

internal class OpusPacket
{
    public static int GetSamplesCount(ReadOnlySpan<byte> packet, int samplingRate)
    {
        if (packet.IsEmpty)
        {
            return 0;
        }

        unsafe
        {
            fixed (byte* packetPtr = packet)
            {
                var samples = API.opus_packet_get_nb_samples(packetPtr, packet.Length, samplingRate);
                return samples > 0 ? samples : 0;
            }
        }
    }
}