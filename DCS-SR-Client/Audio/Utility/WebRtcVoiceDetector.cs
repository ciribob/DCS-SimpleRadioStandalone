using System;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using WebRtcVadSharp;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Utility;

/// <summary>Voice detection of WebRTC. Its native library only exists for Windows.</summary>
public sealed class WebRtcVoiceDetector : IVoiceDetector, IDisposable
{
    private byte[] _frame = [];
    private WebRtcVad _vad;

    public void Dispose()
    {
        _vad?.Dispose();
        _vad = null;
    }

    public bool HasSpeech(ReadOnlySpan<short> samples, int mode)
    {
        if (_vad == null || _vad.OperatingMode != (OperatingMode)mode)
        {
            _vad?.Dispose();
            _vad = new WebRtcVad
            {
                SampleRate = SampleRate.Is16kHz, FrameLength = FrameLength.Is20ms, OperatingMode = (OperatingMode)mode
            };
        }

        var bytes = MemoryMarshal.AsBytes(samples);
        if (_frame.Length != bytes.Length) _frame = new byte[bytes.Length];
        bytes.CopyTo(_frame);
        return _vad.HasSpeech(_frame);
    }
}