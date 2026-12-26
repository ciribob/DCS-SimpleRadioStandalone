using System;
using NLog;
using SRS.Audio.ThirdParty.Speex;

namespace SRS.Audio.Dsp;

/// <summary>
///     Noise suppression for the microphone. It delays the sound by 10 ms, or not at all
///     while it is off.
/// </summary>
internal sealed class SpeexProcessor : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private Preprocessor _speex;

    public SpeexProcessor(int sampleRate)
    {
        try
        {
            // Speex holds back one frame, so a frame of 40 ms would be a delay of 40 ms. It is made for 10 to 20 ms
            _speex = new Preprocessor(sampleRate / 100, sampleRate) { AutomaticGainControl = false };
        }
        catch (DllNotFoundException ex)
        {
            // we only ship it for Windows
            Logger.Warn(ex, "No noise suppression: speexdsp is missing");
        }
    }

    public void Dispose()
    {
        _speex?.Dispose();
        _speex = null;
    }

    /// <param name="sound">Any multiple of 10 ms.</param>
    /// <param name="attenuation">How much quieter noise becomes at most, in dB.</param>
    public void Process(ArraySegment<short> sound, bool denoise, int attenuation)
    {
        if (_speex == null) return;

        if (denoise != _speex.Denoise) _speex.Denoise = denoise;
        if (!denoise) return;
        if (attenuation != _speex.DenoiseAttenuation) _speex.DenoiseAttenuation = attenuation;

        for (var at = 0; at + _speex.FrameSize <= sound.Count; at += _speex.FrameSize)
            _speex.Process(sound.Slice(at, _speex.FrameSize));
    }
}
