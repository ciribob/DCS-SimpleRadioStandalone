using System;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus;

/// <summary>
///     Wraps the Opus API.
/// </summary>
internal class API
{
    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr opus_encoder_create(int Fs, int channels, int application, out IntPtr error);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void opus_encoder_destroy(IntPtr encoder);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int opus_encode(IntPtr st, short* pcm, int frame_size, byte* data, int max_data_bytes);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int opus_encode_float(IntPtr st, float* pcm, int frame_size, byte* data, int max_data_bytes);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr opus_decoder_create(int Fs, int channels, out IntPtr error);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void opus_decoder_destroy(IntPtr decoder);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int opus_decode(IntPtr st, byte* data, int len, short* pcm, int frame_size,
        int decode_fec);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int opus_decode_float(IntPtr st, byte* data, int len, float* pcm, int frame_size,
        int decode_fec);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int opus_encoder_ctl(IntPtr st, Ctl request, int value);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int opus_encoder_ctl(IntPtr st, Ctl request, out int value);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int opus_decoder_ctl(IntPtr st, int val);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int opus_decoder_get_nb_samples(IntPtr st, byte* data, int len);
    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int opus_packet_get_samples_per_frame(byte* data, int len);

    [DllImport("opus", CallingConvention = CallingConvention.Cdecl)]
    internal static extern unsafe int opus_packet_get_nb_samples(byte* data, int len, int sampleRate);
}

public enum Ctl
{
    SetBitrateRequest = 4002,
    GetBitrateRequest = 4003,
    SetInbandFECRequest = 4012,
    GetInbandFECRequest = 4013
}

/// <summary>
///     Supported coding modes.
/// </summary>
public enum Application
{
    /// <summary>
    ///     Best for most VoIP/videoconference applications where listening quality and intelligibility matter most.
    /// </summary>
    Voip = 2048,

    /// <summary>
    ///     Best for broadcast/high-fidelity application where the decoded audio should be as close as possible to input.
    /// </summary>
    Audio = 2049,

    /// <summary>
    ///     Only use when lowest-achievable latency is what matters most. Voice-optimized modes cannot be used.
    /// </summary>
    Restricted_LowLatency = 2051
}

public enum Errors
{
    /// <summary>
    ///     No error.
    /// </summary>
    OK = 0,

    /// <summary>
    ///     One or more invalid/out of range arguments.
    /// </summary>
    BadArg = -1,

    /// <summary>
    ///     The mode struct passed is invalid.
    /// </summary>
    BufferToSmall = -2,

    /// <summary>
    ///     An internal error was detected.
    /// </summary>
    InternalError = -3,

    /// <summary>
    ///     The compressed data passed is corrupted.
    /// </summary>
    InvalidPacket = -4,

    /// <summary>
    ///     Invalid/unsupported request number.
    /// </summary>
    Unimplemented = -5,

    /// <summary>
    ///     An encoder or decoder structure is invalid or already freed.
    /// </summary>
    InvalidState = -6,

    /// <summary>
    ///     Memory allocation has failed.
    /// </summary>
    AllocFail = -7
}