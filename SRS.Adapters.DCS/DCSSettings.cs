using System;
using SRS.Settings;
using SRS.Settings.Files;

namespace SRS.Adapters.DCS;

/// <summary>How to reach DCS and the programs around it. Also in global.cfg.</summary>
public sealed record DCSSettings
{
    private const string Client = "Client Settings";
    private const string Network = "Network Settings";

    /// <summary>The names in global.cfg.</summary>
    public static readonly SettingsMap<DCSSettings> Map = CreateMap();

    public int DCSIncomingPort { get; init; } = 9084;
    public int DCSIncomingGameGuiPort { get; init; } = 5068;
    public int DCSAutoConnectPort { get; init; } = 5069;
    public int DCSOutgoingInfoPort { get; init; } = 7080;
    public int DCSOutgoingOtherPort { get; init; } = 7082;
    public int DCSLineOfSightIncomingPort { get; init; } = 9085;
    public int DCSLineOfSightOutgoingPort { get; init; } = 9086;

    public int LotATCIncomingPort { get; init; } = 10710;
    public int LotATCOutgoingPort { get; init; } = 10711;
    public double LotATCHeightOffset { get; init; } = 50;
    public int VaicomIncomingPort { get; init; } = 33501;

    public static ISettingsStore<DCSSettings> In(ClientSettingsStore store)
    {
        return store.Part(Map, new DCSSettings());
    }

    private static SettingsMap<DCSSettings> CreateMap()
    {
        var m = new SettingsMap<DCSSettings>();

        Port("DCSIncomingUDP", s => s.DCSIncomingPort, (s, v) => s with { DCSIncomingPort = v });
        Port("DCSIncomingGameGUIUDP", s => s.DCSIncomingGameGuiPort, (s, v) => s with { DCSIncomingGameGuiPort = v });
        Port("DCSAutoConnectUDP", s => s.DCSAutoConnectPort, (s, v) => s with { DCSAutoConnectPort = v });
        Port("OutgoingDCSUDPInfo", s => s.DCSOutgoingInfoPort, (s, v) => s with { DCSOutgoingInfoPort = v });
        Port("OutgoingDCSUDPOther", s => s.DCSOutgoingOtherPort, (s, v) => s with { DCSOutgoingOtherPort = v });
        Port("DCSLOSIncomingUDP", s => s.DCSLineOfSightIncomingPort,
            (s, v) => s with { DCSLineOfSightIncomingPort = v });
        Port("DCSLOSOutgoingUDP", s => s.DCSLineOfSightOutgoingPort,
            (s, v) => s with { DCSLineOfSightOutgoingPort = v });
        Port("LotATCIncomingUDP", s => s.LotATCIncomingPort, (s, v) => s with { LotATCIncomingPort = v });
        Port("LotATCOutgoingUDP", s => s.LotATCOutgoingPort, (s, v) => s with { LotATCOutgoingPort = v });
        Port("VAICOMIncomingUDP", s => s.VaicomIncomingPort, (s, v) => s with { VaicomIncomingPort = v });
        m.Double(Client, "LotATCHeightOffset", s => s.LotATCHeightOffset, (s, v) => s with { LotATCHeightOffset = v });
        return m;

        void Port(string key, Func<DCSSettings, int> get, Func<DCSSettings, int, DCSSettings> set)
        {
            m.Int(Network, key, get, set, 0, 65535);
        }
    }
}
