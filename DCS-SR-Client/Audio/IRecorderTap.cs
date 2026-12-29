using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio
{
    internal interface IRecorderTap
    {
        public void Record(int radioId, string radioModel, IReadOnlyList<TransmissionFrame> frames, ReadOnlySpan<float> ambientNoise, ReadOnlySpan<float> selfNoise);
    }
}
