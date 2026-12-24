using System;
using System.Buffers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers
{
    // https://www.c-sharpcorner.com/article/mastering-arraypoolt-in-c-sharp-net-to-cut-down-allocations/
    public sealed class PooledArray<T> : IDisposable
    {
        private readonly IMemoryOwner<T> _ownedMemory;
        public int Length
        { 
            get;
            set
            {
                if (value > MaxLength)
                {
                    throw new ArgumentException($"{value} cannot be greater than the rented memory length {MaxLength}");
                }
                    
                field = value;
            }
        }

        public int MaxLength => _ownedMemory.Memory.Length;

        public Memory<T> Memory => _ownedMemory.Memory.Slice(0, Length);

        public Span<T> Span => Memory.Span;
        

        public PooledArray(int minLength)
        {
            _ownedMemory = MemoryPool<T>.Shared.Rent(minLength);
            Length = minLength;
        }

        public void Dispose()
        {
            _ownedMemory.Dispose();
        }
    }
}
