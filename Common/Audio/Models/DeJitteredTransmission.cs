using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;


public record struct TransmissionDescriptor
{
    public int ReceivedRadio { get; internal init; }
    public Modulation Modulation { get; internal init; }
    public bool Decryptable { get; internal init; }
    public short Encryption { get; internal init; }
    public float Volume { get; internal init; }
    public bool IsSecondary { get; internal init; }
    public double Frequency { get; internal init; }
    public bool NoAudioEffects { get; internal init; }
    public Guid Guid { get; internal init; }
    public Guid OriginalClientGuid { get; internal init; }
    public double ReceivingPower { get; internal init; }
    public float LineOfSightLoss { get; internal init; }
    public Ambient Ambient { get; internal init; }
}
//TODO profile if its better as class or struct

public sealed class DeJitteredTransmission : IDisposable
{
    private bool disposedValue;

    public TransmissionDescriptor Descriptor { get; internal init; }
    public PooledArray<float> PCMMonoAudio { get; internal init; }

    private void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                PCMMonoAudio.Dispose();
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