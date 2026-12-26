using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;

/// <summary>
///     Opus audio decoder.
/// </summary>
public sealed class OpusDecoder : IDisposable
{
    private IntPtr _decoder;
    private bool disposedValue;

    // Decoder wants a multiple of 2.5ms frame, and only specific ones.
    public static readonly TimeSpan[] FrameSizes = new[] { 120, 60, 40, 20, 10, 5, 2.5 }.Select(durationMS => TimeSpan.FromMilliseconds(durationMS)).ToArray();
                           

    private OpusDecoder(IntPtr decoder, int outputSamplingRate, int outputChannels)
    {
        _decoder = decoder;
        OutputSamplingRate = outputSamplingRate;
        OutputChannels = outputChannels;
    }

    /// <summary>
    ///     Gets the output sampling rate of the decoder.
    /// </summary>
    public int OutputSamplingRate { get; private set; }

    /// <summary>
    ///     Gets the number of channels of the decoder.
    /// </summary>
    public int OutputChannels { get; }

    /// <summary>
    ///     Gets or sets whether forward error correction is enabled or not.
    /// </summary>
    public bool ForwardErrorCorrection { get; set; }

    /// <summary>
    ///     Creates a new Opus decoder.
    /// </summary>
    /// <param name="outputSampleRate">Sample rate to decode at (Hz). This must be one of 8000, 12000, 16000, 24000, or 48000.</param>
    /// <param name="outputChannels">Number of channels to decode.</param>
    /// <returns>A new <c>OpusDecoder</c>.</returns>
    public static OpusDecoder Create(int outputSampleRate, int outputChannels)
    {
        if (outputSampleRate != 8000 &&
            outputSampleRate != 12000 &&
            outputSampleRate != 16000 &&
            outputSampleRate != 24000 &&
            outputSampleRate != 48000)
            throw new ArgumentOutOfRangeException("inputSamplingRate");
        if (outputChannels != 1 && outputChannels != 2)
            throw new ArgumentOutOfRangeException("inputChannels");

        IntPtr error;
        var decoder = API.opus_decoder_create(outputSampleRate, outputChannels, out error);
        if ((Errors)error != Errors.OK) throw new Exception("Exception occured while creating decoder");
        return new OpusDecoder(decoder, outputSampleRate, outputChannels);
    }

    public int GetSamplesCount(ReadOnlySpan<byte> packet)
    {
        unsafe
        {
            fixed (byte* packetPtr = packet)
            {
                // Note: https://github.com/xiph/opus/issues/315
                return API.opus_decoder_get_nb_samples(_decoder, packetPtr, packet.Length);
            }
        }
    }

    public static int GetFrameSize(ReadOnlySpan<byte> packet, int samplingRate)
    {
        unsafe
        {
            fixed (byte* packetPtr = packet)
            {
                // Note: https://github.com/xiph/opus/issues/315
                return API.opus_packet_get_samples_per_frame(packetPtr, samplingRate);
            }
        }
    }

    /// <summary>
    ///     Produces PCM samples from Opus encoded data.
    /// </summary>
    /// <param name="inputOpusData">Opus encoded data to decode, <c>null</c> for dropped packet.</param>
    /// <param name="dataLength">Length of data to decode or skipped data if <paramref name="inputOpusData" /> is <c>null</c>.</param>
    /// <param name="decodedLength">Set to the length of the decoded sample data.</param>
    /// <returns>PCM audio samples.</returns>
    public int Decode(ReadOnlySpan<byte> inputOpusData, Span<short> decoded, bool reset = false)
    {
        if (disposedValue)
            throw new ObjectDisposedException("OpusDecoder");

        var length = 0;
        unsafe
        {
            fixed (short* bdec = decoded)
            {
                if (reset)
                {
                    //https://notabug.org/xiph/opus/raw/v0.9.10/include/opus_defines.h
                    var ret = API.opus_decoder_ctl(_decoder,
                        4028); //reset opus state - packets missing and it'll get confused
                    if (ret < 0) throw new Exception("Error Resetting Opus");
                }

                if (!inputOpusData.IsEmpty)
                {
                    fixed (byte* input = inputOpusData)
                    {
                        length = API.opus_decode(_decoder, input, inputOpusData.Length, bdec, decoded.Length / OutputChannels,
                            ForwardErrorCorrection ? 1 : 0);
                    }
                }
                else
                {
                    length = API.opus_decode(_decoder, null, 0, bdec, decoded.Length / OutputChannels, ForwardErrorCorrection ? 1 : 0);
                }
            }
        }

        if (length < 0)
            throw new Exception("Decoding failed - " + (Errors)length);

        return length;
    }

    /// <summary>
    ///     Produces Float samples from Opus encoded data.
    /// </summary>
    /// <param name="inputOpusData">Opus encoded data to decode, <c>null</c> for dropped packet.</param>
    /// <param name="dataLength">Length of data to decode or skipped data if <paramref name="inputOpusData" /> is <c>null</c>.</param>
    /// <param name="decodedLength">Set to the length of the decoded sample data.</param>
    /// <returns>PCM audio samples.</returns>
    public int DecodeFloat(ReadOnlySpan<byte> inputOpusData, Span<float> decoded, bool reset = false)
    {
        if (disposedValue)
            throw new ObjectDisposedException("OpusDecoder");


        if (reset)
        {
            //https://notabug.org/xiph/opus/raw/v0.9.10/include/opus_defines.h
            var ret = API.opus_decoder_ctl(_decoder,
                4028); //reset opus state - packets missing and it'll get confused
            if (ret < 0) throw new Exception("Error Resetting Opus");
        }

        var length = 0;
        unsafe
        {
            fixed (float* output = decoded)
            {
                fixed (byte* input = inputOpusData)
                {
                    unsafe
                    {
                        var payloadLength = inputOpusData.Length;
                        length = API.opus_decode_float(_decoder, payloadLength > 0 ? input : null, payloadLength, output, decoded.Length / OutputChannels,
                                ForwardErrorCorrection ? 1 : 0);
                    }
                }
            }
        }
        
        

        if (length < 0)
            throw new Exception("Decoding failed - " + (Errors)length);

        return length;
    }

    //opus_decode_float

    /// <summary>
    ///     Determines the number of frames that can fit into a buffer of the given size.
    /// </summary>
    /// <param name="bufferSize"></param>
    /// <returns></returns>
    public int FrameCount(int bufferSize)
    {
        //  seems like bitrate should be required
        var bitrate = 16;
        var bytesPerSample = bitrate / 8 * OutputChannels;
        return bufferSize / bytesPerSample;
    }

    private void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                // dispose managed state (managed objects)
            }

            if (_decoder != IntPtr.Zero)
            {
                API.opus_decoder_destroy(_decoder);
                _decoder = IntPtr.Zero;
            }

            disposedValue = true;
        }
    }
    ~OpusDecoder()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: false);
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}