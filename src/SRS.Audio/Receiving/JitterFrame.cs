using System;

namespace SRS.Audio.Receiving;

internal sealed record class JitterFrame : IDisposable
{
    private bool _disposedValue;

    public TransmissionDescriptor Descriptor { get; init; }

    public PooledArray<float> Voice { get; init; }

    private void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                Voice.Dispose();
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