using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;

/// <summary>Tells speech from other sounds, for voice activation (VOX).</summary>
public interface IVoiceDetector
{
    /// <param name="samples">20 ms at 16 kHz.</param>
    /// <param name="mode">How strict to be, from 0 to 3 (<see cref="Common.Settings.ClientSettings.VoxMode" />).</param>
    bool HasSpeech(ReadOnlySpan<short> samples, int mode);
}