using System;
using System.Linq;
using System.Text;
using FsCheck;
using FsCheck.Fluent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Tests.Support;

namespace SRS.Protocol.Tests;

/// <summary>
///     Characterisation tests for the UDP voice packet: golden bytes, round trips over generated packets,
///     and what the decoder does with damaged or hostile input (the server decodes every packet it receives).
/// </summary>
[TestClass]
public class UDPVoicePacketCharacterisationTests
{
    private const string ClientGuid = "ufYS_WlLVkmFPjqCgxz6GA";
    private const string TransmissionGuid = "ekQoBgYx4U-XJIOL3g0CCA";

    private static UDPVoicePacket Packet(byte[] audio, double[] freqs, byte[] mods, byte[] encs,
        uint unitId = 16777474, ulong packetNumber = 1234567890123, byte retransmits = 0)
    {
        return new UDPVoicePacket
        {
            AudioPart1Bytes = audio,
            AudioPart1Length = (ushort)audio.Length,
            Frequencies = freqs,
            Modulations = mods,
            Encryptions = encs,
            UnitId = unitId,
            PacketNumber = packetNumber,
            RetransmissionCount = retransmits,
            GuidBytes = Encoding.ASCII.GetBytes(ClientGuid),
            OriginalClientGuidBytes = Encoding.ASCII.GetBytes(TransmissionGuid),
        };
    }

    [TestMethod]
    public void TwoFrequencyPacketBytes()
    {
        var bytes = Packet(Enumerable.Range(0, 40).Select(i => (byte)i).ToArray(),
                new[] { 251e6, 243e6 }, new byte[] { 0, 0 }, new byte[] { 7, 0 }, retransmits: 2)
            .EncodePacket();

        Golden.AssertBytes("voice_two_freq.hex", bytes);
    }

    [TestMethod]
    public void GoldenPacketDecodes()
    {
        var decoded = UDPVoicePacket.DecodeVoicePacket(Golden.ReadBytes("voice_two_freq.hex"));

        Assert.IsNotNull(decoded);
        Assert.AreEqual(ClientGuid, decoded.Guid);
        Assert.AreEqual(TransmissionGuid, decoded.OriginalClientGuid);
        CollectionAssert.AreEqual(new[] { 251e6, 243e6 }, decoded.Frequencies);
        CollectionAssert.AreEqual(new byte[] { 0, 0 }, decoded.Modulations);
        CollectionAssert.AreEqual(new byte[] { 7, 0 }, decoded.Encryptions);
        Assert.AreEqual(16777474u, decoded.UnitId);
        Assert.AreEqual(1234567890123ul, decoded.PacketNumber);
        Assert.AreEqual((byte)2, decoded.RetransmissionCount);
        Assert.AreEqual((ushort)40, decoded.AudioPart1Length);
    }

    [TestMethod]
    public void RadiosThatAreOffAreLeftOut()
    {
        const byte off = (byte)Player.Modulation.DISABLED;
        var decoded = UDPVoicePacket.DecodeVoicePacket(Packet([1, 2], [251e6, 1, 30e6], [0, off, 1], [7, 0, 3]).EncodePacket());
        CollectionAssert.AreEqual(new[] { 251e6, 30e6 }, decoded.Frequencies);
        CollectionAssert.AreEqual(new byte[] { 0, 1 }, decoded.Modulations);
        CollectionAssert.AreEqual(new byte[] { 7, 3 }, decoded.Encryptions);
        Assert.IsNull(UDPVoicePacket.DecodeVoicePacket(Packet([1, 2], [1], [off], [0]).EncodePacket()));
    }

    [TestMethod]
    public void DecodeWithoutAudioSkipsTheAudioCopy()
    {
        // the server routes with decode: false and never needs the audio bytes
        var decoded = UDPVoicePacket.DecodeVoicePacket(Golden.ReadBytes("voice_two_freq.hex"), false);

        Assert.IsNotNull(decoded);
        Assert.IsNull(decoded.AudioPart1Bytes);
        Assert.AreEqual((ushort)40, decoded.AudioPart1Length);
        Assert.AreEqual(2, decoded.Frequencies.Length);
    }

    [TestMethod]
    public void MissingModulationsAndEncryptionsGetDefaults()
    {
        // was known bug #8: a missing modulation is AM, no encryption
        var bytes = Packet(new byte[] { 1, 2, 3 }, new[] { 251e6, 243e6 }, new byte[] { 1 }, Array.Empty<byte>())
            .EncodePacket();
        var decoded = UDPVoicePacket.DecodeVoicePacket(bytes);

        CollectionAssert.AreEqual(new byte[] { 1, 0 }, decoded.Modulations);
        CollectionAssert.AreEqual(new byte[] { 0, 0 }, decoded.Encryptions);
    }

    [TestMethod]
    public void AnyPacketRoundTrips()
    {
        var gen =
            from audio in Gen.ArrayOf(ArbMap.Default.GeneratorFor<byte>()).Where(a => a.Length <= 1200)
            from count in Gen.Choose(1, 11)
            from freqs in Gen.ArrayOf(Gen.Choose(1, 400_000).Select(k => k * 1000.0), count)
            from mods in Gen.ArrayOf(Gen.Choose(0, 7).Where(m => m != (int)Player.Modulation.DISABLED).Select(m => (byte)m), count)
            from encs in Gen.ArrayOf(ArbMap.Default.GeneratorFor<byte>(), count)
            from unitId in ArbMap.Default.GeneratorFor<uint>()
            from packetNumber in ArbMap.Default.GeneratorFor<ulong>()
            from hops in ArbMap.Default.GeneratorFor<byte>()
            select Packet(audio, freqs, mods, encs, unitId, packetNumber, hops);

        Prop.ForAll(gen.ToArbitrary(), packet =>
        {
            var decoded = UDPVoicePacket.DecodeVoicePacket(packet.EncodePacket());

            return decoded != null
                   && decoded.AudioPart1Bytes.SequenceEqual(packet.AudioPart1Bytes)
                   && decoded.Frequencies.SequenceEqual(packet.Frequencies)
                   && decoded.Modulations.SequenceEqual(packet.Modulations)
                   && decoded.Encryptions.SequenceEqual(packet.Encryptions)
                   && decoded.UnitId == packet.UnitId
                   && decoded.PacketNumber == packet.PacketNumber
                   && decoded.RetransmissionCount == packet.RetransmissionCount
                   && decoded.Guid == ClientGuid
                   && decoded.OriginalClientGuid == TransmissionGuid;
        }).QuickCheckThrowOnFailure();
    }

    [TestMethod]
    public void DamagedOrHostileInputNeverThrows()
    {
        // the decoder must never throw on what arrives from the network: it returns null or a packet
        var valid = Golden.ReadBytes("voice_two_freq.hex");

        Prop.ForAll(ArbMap.Default.ArbFor<byte[]>(), random =>
        {
            UDPVoicePacket.DecodeVoicePacket(random);
            UDPVoicePacket.DecodeVoicePacket(random, false);
            return true;
        }).QuickCheckThrowOnFailure();

        for (var cut = 0; cut < valid.Length; cut++)
            UDPVoicePacket.DecodeVoicePacket(valid[..cut]);

        Assert.IsNull(UDPVoicePacket.DecodeVoicePacket(Array.Empty<byte>()));
    }

    [TestMethod]
    public void LengthHeadersThatLieAreRejected() // was known bug #9
    {
        var valid = Golden.ReadBytes("voice_two_freq.hex");

        foreach (var (offset, change) in new[] { (2, 1), (2, -1), (2, 10), (4, 10), (4, -10), (4, 1), (3, 1), (5, 1) })
        {
            var bytes = (byte[])valid.Clone();
            bytes[offset] = (byte)(bytes[offset] + change);
            Assert.IsNull(UDPVoicePacket.DecodeVoicePacket(bytes), $"byte {offset} changed by {change}");
        }

        Assert.IsNull(UDPVoicePacket.DecodeVoicePacket(valid[..^1]), "truncated");
        Assert.IsNull(UDPVoicePacket.DecodeVoicePacket(valid.Append((byte)0).ToArray()), "extra byte");
    }

    [TestMethod]
    public void TheTotalLengthFieldIsIgnored()
    {
        // nothing has ever read it, so a third-party client that sets it wrongly keeps working
        var bytes = Golden.ReadBytes("voice_two_freq.hex");
        bytes[0] = bytes[1] = 0xFF;
        Assert.IsNotNull(UDPVoicePacket.DecodeVoicePacket(bytes));
    }
}
