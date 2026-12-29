using System;
using System.Collections.Generic;
using NLog;
using SRS.Audio.Recording;

namespace SRS.Audio.Mixing;

/// <summary>
///     Records what a radio receives, without its tones. Players who don't want to be recorded are left out, so this needs
///     effects of its own: those of the radio remember what they heard before.
/// </summary>
internal sealed class RecorderTap(IClientAudioContext context, AudioRecordingManager recording, int radio)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ClientEffectsPipeline _pipeline = new(context);

    public void Record(IReadOnlyList<TransmissionFrame> frames, int length, ReadOnlySpan<float> atmosphere,
        ReadOnlySpan<float> deviceNoise, string radioModel, bool transmitting)
    {
        if (!recording.IsRecording) return;

        try
        {
            using var recordable = recording.Filter(frames);
            // only noise would be left
            if (recordable.Frames.Count == 0) return;

            using var audio = new PooledArray<float>(length);
            audio.Span.Clear();
            _pipeline.ProcessSegments(audio.Span, recordable.Frames, atmosphere, deviceNoise, radioModel, transmitting);
            recording.AppendClientAudio(audio.Span, radio);
        }
        catch (Exception e)
        {
            Logger.Warn(e, $"Error recording radio {radio}");
        }
    }
}
