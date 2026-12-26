using System;
using System.Collections.Generic;
using System.Net;
using NLog;

namespace SRS.Server.Core;

/// <summary>IP addresses and ranges as somebody writes them: "10.0.0.5, 192.168.1.0/24, 10.0.0.10-10.0.0.20".</summary>
internal sealed class AddressList
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly List<(byte[] First, byte[] Last)> _ranges = [];

    /// <summary>What can't be read is reported and left out, so a typing mistake never lets more people in.</summary>
    public AddressList(string text)
    {
        foreach (var part in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
            if (Parse(part) is { } range) _ranges.Add(range);
            else Logger.Warn($"\"{part}\" is not an IP address or a range of them, ignoring it");
    }

    public bool Contains(IPAddress address)
    {
        var bytes = Bytes(address);
        foreach (var (first, last) in _ranges)
            if (first.Length == bytes.Length && Compare(first, bytes) <= 0 && Compare(bytes, last) <= 0)
                return true;

        return false;
    }

    private static (byte[], byte[])? Parse(string text)
    {
        if (text.Contains('/'))
        {
            // unlike IPNetwork, 192.168.1.5/24 is fine: people write the address of a computer in it
            var parts = text.Split('/');
            if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var address)) return null;

            byte[] first = Bytes(address), last = Bytes(address);
            if (!int.TryParse(parts[1], out var fixedBits) || fixedBits < 0 || fixedBits > first.Length * 8) return null;

            for (var bit = fixedBits; bit < first.Length * 8; bit++)
            {
                first[bit / 8] &= (byte)~(0x80 >> (bit % 8));
                last[bit / 8] |= (byte)(0x80 >> (bit % 8));
            }

            return (first, last);
        }

        var ends = text.Split('-');
        if (ends.Length > 2 || !IPAddress.TryParse(ends[0], out var from) || !IPAddress.TryParse(ends[^1], out var to))
            return null;

        var (low, high) = (Bytes(from), Bytes(to));
        return low.Length == high.Length && Compare(low, high) <= 0 ? (low, high) : null;
    }

    private static byte[] Bytes(IPAddress address)
    {
        return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).GetAddressBytes();
    }

    private static int Compare(byte[] a, byte[] b)
    {
        return a.AsSpan().SequenceCompareTo(b);
    }
}
