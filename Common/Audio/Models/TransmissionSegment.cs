using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models
{
    // https://stackoverflow.com/questions/538060/proper-use-of-the-idisposable-interface#538238
    public class TransmissionSegment
    {
        // Non-owning - belongs to a pool!
        public float[] Audio { get; }
        public bool HasEncryption { get; }
        public bool Decryptable { get; }
        public Guid OriginalClientGuid { get; }
        public Guid ClientGuid { get; }
        public bool IsSecondary {  get; }
        public Modulation Modulation { get; }
        public double ReceivingPower { get; }
        public bool NoAudioEffects { get; }

        public TransmissionSegment(DeJitteredTransmission transmission)
        {
            Audio = new float[transmission.PCMMonoAudio.Length];

            transmission.PCMMonoAudio.Span.CopyTo(Audio);
            
            HasEncryption = transmission.Descriptor.Encryption > 0;
            Decryptable = transmission.Descriptor.Decryptable;
            OriginalClientGuid = transmission.Descriptor.OriginalClientGuid;
            IsSecondary = transmission.Descriptor.IsSecondary;
            Modulation = transmission.Descriptor.Modulation;
            ClientGuid = transmission.Descriptor.Guid;
            ReceivingPower = transmission.Descriptor.ReceivingPower;
            NoAudioEffects = transmission.Descriptor.NoAudioEffects;
        }
    }
}
