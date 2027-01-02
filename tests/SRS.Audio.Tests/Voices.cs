using System;
using System.Collections.Generic;
using SRS.Audio.Codecs;
using SRS.Protocol;

namespace SRS.Audio.Tests;

/// <summary>What somebody says, encoded.</summary>
internal static class Voices
{
    /// <summary>Packets of 40 ms with one tone that goes on.</summary>
    public static List<byte[]> Tone(int packets, double pitch = 440, float level = 0.2f)
    {
        using var encoder = new VoiceEncoder();
        var frame = new float[Constants.MIC_SEGMENT_FRAMES];
        var encoded = new List<byte[]>();
        for (var packet = 0; packet < packets; packet++)
        {
            for (var i = 0; i < frame.Length; i++)
                frame[i] = (float)(level * Math.Sin(2 * Math.PI * pitch * (packet * frame.Length + i) /
                                                    Constants.MIC_SAMPLE_RATE));
            encoded.Add(encoder.Encode(frame));
        }

        return encoded;
    }
}
