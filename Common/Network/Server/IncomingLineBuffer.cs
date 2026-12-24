using System;
using System.Buffers;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

/// <summary>
///     Splits what a client sends over TCP into lines, one message per line. It works on the bytes, so a character
///     that arrives in two pieces stays whole, and it never keeps or decodes a line longer than
///     <see cref="MaxLineBytes" />: without that limit a client could make the server hold any amount of memory.
///     Only for what the server receives; what the server sends (the SYNC reply grows with the number of clients) has
///     no such limit.
/// </summary>
internal sealed class IncomingLineBuffer
{
    /// <summary>
    ///     Longest line accepted, not counting its '\n'. A client only ever describes itself (or one gateway unit) in
    ///     a message, with up to 11 radios: a few KB.
    /// </summary>
    public const int MaxLineBytes = 64 * 1024;

    // the line still waiting for its '\n'
    private ArrayBufferWriter<byte> _partial = new();

    /// <summary>
    ///     Adds the received bytes and hands each line they complete to <paramref name="onLine" />, one at a time, so
    ///     that a packet full of short lines is never turned into a list of them; it returns false to stop reading.
    ///     False when a line, finished or not, is longer than the limit: the connection has to be closed.
    /// </summary>
    public bool TryRead(ReadOnlySpan<byte> data, Func<string, bool> onLine)
    {
        while (true)
        {
            var newline = data.IndexOf((byte)'\n');
            var piece = newline < 0 ? data : data[..newline];

            if (_partial.WrittenCount + piece.Length > MaxLineBytes) return false;

            if (newline < 0)
            {
                _partial.Write(piece);
                return true;
            }

            string line;
            if (_partial.WrittenCount == 0)
            {
                line = Encoding.UTF8.GetString(piece);
            }
            else
            {
                _partial.Write(piece);
                line = Encoding.UTF8.GetString(_partial.WrittenSpan);
                _partial.Clear();
            }

            if (!onLine(line)) return true;

            data = data[(newline + 1)..];
        }
    }

    /// <summary>Forgets the unfinished line and lets its memory go.</summary>
    public void Reset()
    {
        _partial = new ArrayBufferWriter<byte>();
    }
}
