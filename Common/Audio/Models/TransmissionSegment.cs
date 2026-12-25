using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models
{
    public sealed class TransmissionSegment : IDisposable
    {
        private bool disposedValue;

        public TransmissionDescriptor Descriptor { get; init; }

        public PooledArray<float> Audio { get; init; }

        private void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    Audio.Dispose();
                }

                disposedValue = true;
            }
        }

        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}
