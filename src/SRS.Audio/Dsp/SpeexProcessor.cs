using System;
using NLog;
using SRS.Audio.ThirdParty.Speex;
using SRS.Settings;

namespace SRS.Audio.Dsp;

/// <summary>
///     Noise suppression for the microphone, with the player's settings. It delays the sound by 10 ms, or not at all
///     while it is off.
/// </summary>
public sealed class SpeexProcessor : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ISettingsStore<ClientSettings> _store;
    private ClientSettings _applied;
    private Preprocessor _speex;

    public SpeexProcessor(ISettingsStore<ClientSettings> store, int sampleRate)
    {
        _store = store;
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
    public void Process(ArraySegment<short> sound)
    {
        if (_speex == null) return;

        ApplySettings();
        if (!_applied.Denoise) return;

        for (var at = 0; at + _speex.FrameSize <= sound.Count; at += _speex.FrameSize)
            _speex.Process(sound.Slice(at, _speex.FrameSize));
    }

    private void ApplySettings()
    {
        // settings never change in place, so the same object means there is nothing to do
        var settings = _store.Current;
        if (ReferenceEquals(settings, _applied)) return;
        _applied = settings;

        if (settings.Denoise != _speex.Denoise) _speex.Denoise = settings.Denoise;
        if (settings.DenoiseAttenuation != _speex.DenoiseAttenuation)
            _speex.DenoiseAttenuation = settings.DenoiseAttenuation;
    }
}
