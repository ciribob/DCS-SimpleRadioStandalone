using System;
using System.Collections.Generic;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core
{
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
                    // Note: https://github.com/xiph/opus/issues/315
                    return API.opus_packet_get_samples_per_frame(packetPtr, samplingRate);
                }
            }
        }
    }
}
