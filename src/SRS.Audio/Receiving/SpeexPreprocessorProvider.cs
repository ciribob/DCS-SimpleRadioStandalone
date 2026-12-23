using System;
using NLog;
using SRS.Audio.ThirdParty.Speex;
using SRS.Protocol;
using SRS.Settings;

namespace SRS.Audio.Receiving;

/// <summary>
///     Noise suppression and automatic volume for a received voice, with the player's settings. It delays the sound by
///     10 ms, or not at all while both are off.
/// </summary>
internal sealed class SpeexPreprocessorProvider
{
    private static readonly int FRAME_SIZE = Constants.OUTPUT_SAMPLE_RATE * 10 / 1000; // 10ms
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly Preprocessor _speex;
    private ClientSettings _applied;

    public SpeexPreprocessorProvider()
    {
        try
        {
            _speex = new Preprocessor(FRAME_SIZE, Constants.OUTPUT_SAMPLE_RATE);
        }
        catch (DllNotFoundException ex)
        {
            // we only ship it for Windows
            Logger.Warn(ex, "No noise suppression: speexdsp is missing");
        }
    }

    /// <param name="samples">Any multiple of 10 ms. What is left over stays as it is.</param>
    public void Process(Span<float> samples, ClientSettings settings)
    {
        if (_speex == null) return;

        Apply(settings);
        if (!settings.IncomingAudioAGC && !settings.IncomingAudioDenoise) return;

        using var pooledShorts = new PooledArray<short>(FRAME_SIZE);
        var shortSegment = new ArraySegment<short>(pooledShorts.Array, 0, FRAME_SIZE);
        for (; samples.Length >= FRAME_SIZE; samples = samples[FRAME_SIZE..])
        {
            for (var i = 0; i < FRAME_SIZE; i++)
                shortSegment[i] = (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);

            _speex.Process(shortSegment);

            // convert back!
            for (var i = 0; i < FRAME_SIZE; i++) samples[i] = shortSegment[i] / (short.MaxValue + 1f);
        }
    }

    private void Apply(ClientSettings settings)
    {
        // settings never change in place, so the same object means there is nothing to do
        if (ReferenceEquals(settings, _applied)) return;
        _applied = settings;

        //From https://github.com/mumble-voip/mumble/blob/a189969521081565b8bda93d253670370778d471/src/mumble/Settings.cpp
        //and  https://github.com/mumble-voip/mumble/blob/3ffd9ad3ed18176774d8e1c64a96dffe0de69655/src/mumble/AudioInput.cpp#L605
        if (settings.IncomingAudioAGC != _speex.AutomaticGainControl)
            _speex.AutomaticGainControl = settings.IncomingAudioAGC;
        if (settings.IncomingAudioAGCTarget != _speex.AutomaticGainControlTarget)
            _speex.AutomaticGainControlTarget = settings.IncomingAudioAGCTarget;
        if (settings.IncomingAudioAGCDecrement != _speex.AutomaticGainControlDecrement)
            _speex.AutomaticGainControlDecrement = settings.IncomingAudioAGCDecrement;
        if (settings.IncomingAudioAGCLevelMax != _speex.AutomaticGainControlMaxGain)
            _speex.AutomaticGainControlMaxGain = settings.IncomingAudioAGCLevelMax;

        if (settings.IncomingAudioDenoise != _speex.Denoise) _speex.Denoise = settings.IncomingAudioDenoise;
        if (settings.IncomingAudioDenoiseAttenuation != _speex.DenoiseAttenuation)
            _speex.DenoiseAttenuation = settings.IncomingAudioDenoiseAttenuation;
    }
}