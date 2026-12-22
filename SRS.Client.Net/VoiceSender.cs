using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;

/// <summary>
///     Numbers and addresses the voice of one client. Receivers put packets in order, and notice lost ones, by their number.
///     So keep the same sender for as long as the client has the same GUID, also over several connections.
/// </summary>
public sealed class VoiceSender(string guid)
{
    private readonly byte[] _guid = Encoding.ASCII.GetBytes(guid);

    public string Guid => guid;

    /// <summary>The number the next packet gets.</summary>
    public ulong NextNumber { get; private set; } = 1;

    /// <summary>Sends 40 ms of voice on one or more frequencies. The three lists belong together.</summary>
    /// <param name="opus">The packet keeps it.</param>
    /// <param name="encryptions">The key for each frequency, or 0.</param>
    public bool Send(UDPVoiceHandler connection, byte[] opus, double[] frequencies, byte[] modulations,
        byte[] encryptions, uint unitId)
    {
        return connection.Send(new UDPVoicePacket
        {
            GuidBytes = _guid,
            OriginalClientGuidBytes = _guid,
            AudioPart1Bytes = opus,
            AudioPart1Length = (ushort)opus.Length,
            Frequencies = frequencies,
            Modulations = modulations,
            Encryptions = encryptions,
            UnitId = unitId,
            RetransmissionCount = 0,
            PacketNumber = NextNumber++
        });
    }
}