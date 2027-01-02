using System;
using SRS.Audio.Receiving;

namespace SRS.Audio.Mixing;

internal sealed record class TransmissionFrame : IDisposable
{
    private bool _disposedValue;

    public Guid Guid { get; init; }
    public Guid OriginalClientGuid { get; init; }
    public ClientAudioReceiver Receiver { get; init; }
    public PooledArray<float> Audio { get; init; }

    private void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                Audio.Dispose();
            }
            _disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}

internal interface ITransmissionFrameSink
{
    public void AddTransmissionFrame(TransmissionFrame frame);
}