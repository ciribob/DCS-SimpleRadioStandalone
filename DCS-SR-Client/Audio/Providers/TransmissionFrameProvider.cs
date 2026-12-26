using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers
{
    internal class TransmissionFrameProvider : ISampleProvider
    {
        public AudioManager Manager { private get; init; }
        public ISampleProvider Inner { private get; init; }

        public WaveFormat WaveFormat => Inner.WaveFormat;

        public int Read(Span<float> buffer)
        {
            Manager.TickClients(buffer.Length / WaveFormat.Channels);
            return Inner.Read(buffer);
        }
    }
}
