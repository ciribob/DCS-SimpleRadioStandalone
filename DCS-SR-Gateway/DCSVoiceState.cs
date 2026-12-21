using System;
using System.Collections.Generic;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;

namespace Ciribob.DCS.SimpleRadio.Standalone.Gateway;

/// <summary>A DCS voice-chat peer (one player), learned from VoiceChat's own JSON messages.</summary>
public sealed class DCSPeer
{
    public DCSPeer(int peerId)
    {
        PeerId = peerId;
    }

    public int PeerId { get; }
    public string Name { get; set; } = "";

    /// <summary>DCS side: 0 spectator, 1 red, 2 blue (same numbering as SRS coalitions).</summary>
    public int Side { get; set; }

    /// <summary>DCS runtime object id of the aircraft they are in (0 = not in a unit). Same as SRS's unitId.</summary>
    public uint ObjectId { get; set; }

    /// <summary>Crew seat in that aircraft (VoiceChat crewID).</summary>
    public int Seat { get; set; }

    /// <summary>Mission slot unit id (VoiceChat unitID); crew in one aircraft share it.</summary>
    public int SlotUnitId { get; set; }

    /// <summary>DCS aircraft type (e.g. "UH-1H"), from the crew intercom room VoiceChat creates for the slot; "" if unknown.</summary>
    public string AircraftType { get; set; } = "";

    /// <summary>VoiceChat mode: 0 ROOM, 1 RADIO, 2 BRIEFING. Only RADIO is ever relayed.</summary>
    public int VoiceMode { get; set; }

    /// <summary>SRS client GUID of this player's gateway client.</summary>
    public string SRSGuid { get; } = ShortGuid.NewGuid();
}

/// <summary>One cockpit radio of a DCS aircraft, from the game's network radio state.</summary>
public struct DCSRadio
{
    public bool On;
    public double Frequency; // Hz, as DCS reports it (unrounded)
    public int Modulation; // DCS wModulation: 0 AM, 1 FM
}

/// <summary>Radio state of one DCS aircraft, keyed by its object id.</summary>
public sealed class DCSAircraft
{
    public const int MaxRadios = 10;

    public DCSRadio[] Radios { get; } = new DCSRadio[MaxRadios];

    /// <summary>True between the game's start-of-transmission and finish messages.</summary>
    public bool Transmitting { get; set; }

    /// <summary>Crypto key of the current transmission (0 = clear).</summary>
    public int CryptoKey { get; set; }

    /// <summary>Bitset of radio indexes keyed for the current transmission.</summary>
    public uint KeyedRadios { get; set; }

    /// <summary>Last time DCS reported anything for this aircraft (UTC).</summary>
    public DateTime LastUpdate { get; set; } = DateTime.UtcNow;
}

/// <summary>Parses the VoiceChat messages the shim forwards (raw JSON, as DCS sends them).</summary>
public static class VoiceChatMessages
{
    private const int PeerData = 8;
    private const int SideChange = 3;
    private const int CreateRoom = 4;
    private const int SetHumanRadio = 14;
    private const int MulticrewRoom = 1; // VoiceChat room type of a cockpit's crew intercom
    private const string IntercomRoomPrefix = "[Intercom]:"; // VoiceChat names it "[Intercom]:<aircraft type>"

    /// <summary>Applies a message to <paramref name="peerFor" />'s peer. Returns that peer's id, or -1.</summary>
    /// <param name="aircraftTypes">Aircraft type per mission slot unit id, learned from intercom rooms (kept by the caller).</param>
    /// <param name="peers">All known peers (to update crew already in that slot).</param>
    public static int Apply(string json, Func<int, DCSPeer> peerFor, IDictionary<int, string> aircraftTypes,
        IEnumerable<DCSPeer> peers)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("messageType", out var typeEl) || !typeEl.TryGetInt32(out var type)) return -1;
        if (!root.TryGetProperty("content", out var content)) return -1;
        if (!content.TryGetProperty("header", out var header) ||
            !header.TryGetProperty("fromPeerID", out var fromEl) || !fromEl.TryGetInt32(out var peerId))
            return -1;
        if (!content.TryGetProperty("data", out var data)) return -1;

        // a cockpit's crew intercom room is named after the aircraft type and keyed by the slot's unit id
        if (type == CreateRoom && data.TryGetProperty("roomData", out var room) &&
            room.TryGetProperty("roomName", out var roomName) && roomName.GetString() is { } rn &&
            rn.StartsWith(IntercomRoomPrefix, StringComparison.Ordinal) &&
            room.TryGetProperty("roomKey", out var roomKey) &&
            roomKey.TryGetProperty("roomType", out var roomType) && roomType.TryGetInt32(out var rt) &&
            rt == MulticrewRoom &&
            roomKey.TryGetProperty("unitID", out var roomUnit) && roomUnit.TryGetInt32(out var ru) && ru != 0)
        {
            aircraftTypes[ru] = rn[IntercomRoomPrefix.Length..].Trim();
            foreach (var p in peers)
                if (p.SlotUnitId == ru)
                    p.AircraftType = aircraftTypes[ru];
            return peerId;
        }

        if (type != PeerData && type != SideChange && type != SetHumanRadio) return -1;

        var peer = peerFor(peerId);

        if (data.TryGetProperty("peerName", out var name) && name.ValueKind == JsonValueKind.String)
            peer.Name = name.GetString() ?? "";
        if (data.TryGetProperty("peerSide", out var side) && side.TryGetInt32(out var s))
            peer.Side = s;
        if (data.TryGetProperty("vcMode", out var mode) && mode.TryGetInt32(out var m))
            peer.VoiceMode = m;

        if (data.TryGetProperty("senderData", out var sender) &&
            sender.TryGetProperty("senderKey", out var key))
        {
            if (key.TryGetProperty("senderID", out var id) && id.TryGetUInt32(out var objectId))
                peer.ObjectId = objectId;
            if (key.TryGetProperty("crewID", out var crew) && crew.TryGetInt32(out var seat))
                peer.Seat = seat;
        }

        if (type == SetHumanRadio && data.TryGetProperty("unitID", out var unitEl) &&
            unitEl.TryGetInt32(out var slotUnit))
        {
            peer.SlotUnitId = slotUnit;
            peer.AircraftType = aircraftTypes.TryGetValue(slotUnit, out var t) ? t : "";
        }

        return peerId;
    }
}