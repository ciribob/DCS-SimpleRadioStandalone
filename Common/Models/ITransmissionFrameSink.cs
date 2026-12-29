using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models
{
    public sealed record class TransmissionFrame : IDisposable
    {
        private bool disposedValue;

        public Guid Guid { get; init; }
        public Guid OriginalClientGuid { get; init; }
        public ClientAudioReceiver Receiver { get; init; }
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
    public interface ITransmissionFrameSink
    {
        public void AddTransmissionFrame(TransmissionFrame frame);
    }
}
