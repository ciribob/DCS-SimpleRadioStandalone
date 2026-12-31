using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers
{
    public static class GuidExtensions
    {
        public static ulong DeterministicHash(this Guid guid, ulong domain)
        {
            Span<byte> bytes = stackalloc byte[16];
            guid.TryWriteBytes(bytes);

            var hash = 14695981039346656037UL ^ domain;
            foreach (var value in bytes)
            {
                hash ^= value;
                hash *= 1099511628211UL;
            }

            // SplitMix64 finalizer for good avalanche across all output bits.
            hash += 0x9E3779B97F4A7C15UL;
            hash = (hash ^ (hash >> 30)) * 0xBF58476D1CE4E5B9UL;
            hash = (hash ^ (hash >> 27)) * 0x94D049BB133111EBUL;
            return hash ^ (hash >> 31);
        }
    }
}
