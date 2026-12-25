using NAudio.Utils;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;

/// <summary>
///     A very basic circular buffer implementation based off NAudio's Buffer
/// </summary>
public class CircularFloatBuffer
{
    private CircularBuffer buffer;

    /// <summary>
    ///     Create a new circular buffer
    /// </summary>
    /// <param name="size">Max buffer size in bytes</param>
    public CircularFloatBuffer(int size)
    {
        buffer = new(size * sizeof(float));
    }

    /// <summary>
    ///     Maximum length of this circular buffer
    /// </summary>
    public int MaxLength => buffer.MaxLength / sizeof(float);

    /// <summary>
    ///     Number of bytes currently stored in the circular buffer
    /// </summary>
    public int Count => buffer.Count / sizeof(float);

    public int Write(ReadOnlySpan<float> data)
    {
        return buffer.Write(MemoryMarshal.AsBytes(data)) / sizeof(float);
    }

    /// <summary>
    ///     Read from the buffer
    /// </summary>
    /// <param name="data">Buffer to read into</param>
    /// <param name="offset">Offset into read buffer</param>
    /// <param name="count">Bytes to read</param>
    /// <returns>Number of bytes actually read</returns>
    public int Read(Span<float> data)
    {
        return buffer.Read(MemoryMarshal.AsBytes(data)) / sizeof(float);
    }

    /// <summary>
    ///     Resets the buffer
    /// </summary>
    public void Reset()
    {
        buffer.Reset();
    }

    /// <summary>
    ///     Advances the buffer, discarding bytes
    /// </summary>
    /// <param name="count">Bytes to advance</param>
    public void Advance(int count)
    {
        buffer.Advance(count * sizeof(float));
    }
}