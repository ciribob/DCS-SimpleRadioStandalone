using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Utils;

namespace SRS.Audio;

/// <summary>
///     A very basic circular _buffer implementation based off NAudio's Buffer
/// </summary>
internal class CircularFloatBuffer
{
    private CircularBuffer _buffer;

    /// <summary>
    ///     Create a new circular _buffer
    /// </summary>
    /// <param name="size">Max _buffer size in bytes</param>
    public CircularFloatBuffer(int size)
    {
        _buffer = new(size * sizeof(float));
    }

    /// <summary>
    ///     Maximum length of this circular _buffer
    /// </summary>
    public int MaxLength => _buffer.MaxLength / sizeof(float);

    /// <summary>
    ///     Number of bytes currently stored in the circular _buffer
    /// </summary>
    public int Count => _buffer.Count / sizeof(float);

    public int Write(ReadOnlySpan<float> data)
    {
        return _buffer.Write(MemoryMarshal.AsBytes(data)) / sizeof(float);
    }

    /// <summary>
    ///     Read from the _buffer
    /// </summary>
    /// <param name="data">Buffer to read into</param>
    /// <param name="offset">Offset into read _buffer</param>
    /// <param name="count">Bytes to read</param>
    /// <returns>Number of bytes actually read</returns>
    public int Read(Span<float> data)
    {
        return _buffer.Read(MemoryMarshal.AsBytes(data)) / sizeof(float);
    }

    /// <summary>
    ///     Resets the _buffer
    /// </summary>
    public void Reset()
    {
        _buffer.Reset();
    }

    /// <summary>
    ///     Advances the _buffer, discarding bytes
    /// </summary>
    /// <param name="count">Bytes to advance</param>
    public void Advance(int count)
    {
        _buffer.Advance(count * sizeof(float));
    }
}