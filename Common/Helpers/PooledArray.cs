using System;
using System.Buffers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers
{
    // https://www.c-sharpcorner.com/article/mastering-arraypoolt-in-c-sharp-net-to-cut-down-allocations/
    public readonly ref struct PooledArray<T>
    {
        public T[] Array { get; }
        public int Length { get; }

        public Span<T> Span => this.Array.AsSpan(0, Length);

        public PooledArray(int minLength)
        {
            Array = ArrayPool<T>.Shared.Rent(minLength);
            Length = minLength;
        }

        public void Dispose()
        {
            ArrayPool<T>.Shared.Return(Array);
        }
    }
}
