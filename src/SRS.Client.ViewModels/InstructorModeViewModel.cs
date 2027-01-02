using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SRS.Client.Core;

namespace SRS.Client.ViewModels;

/// <summary>Turns a radio of External AWACS mode into the intercom of someone's aircraft.</summary>
public sealed partial class InstructorModeViewModel : ObservableObject
{
    private readonly int _radioId;
    private readonly ClientSession _session;
    private readonly ClientWords _words;
    [ObservableProperty] private IReadOnlyList<AircraftIntercom> _aircraft = [];

    [ObservableProperty] private AircraftIntercom? _selected;

    public InstructorModeViewModel(ClientSession session, int radioId, ClientWords? words = null)
    {
        _words = words ?? new ClientWords();
        _session = session;
        _radioId = radioId;
        Reload();
    }

    [RelayCommand]
    private void Reload()
    {
        var aircraft = new Dictionary<uint, AircraftIntercom>();
        foreach (var client in _session.Clients.Values)
        {
            // it can be replaced meanwhile
            var radios = client.RadioInfo;
            if (radios == null || radios.unitId == 0 || client.ClientGuid == _session.Guid) continue;

            if (aircraft.TryGetValue(radios.unitId, out var known)) known.Crew.Add(client.Name);
            else aircraft[radios.unitId] = new AircraftIntercom(radios.unitId, radios.unit, [client.Name]);
        }

        Aircraft = [new AircraftIntercom(0, _words.NoAircraft, [_words.NoCrew]), .. aircraft.Values];
    }

    /// <summary>The user is done with the list, and may have chosen another aircraft.</summary>
    [RelayCommand]
    private void Apply()
    {
        if (Selected is { UnitId: > 0 } aircraft) _session.ExternalAWACS.JoinIntercom(_radioId, aircraft.UnitId);
        else Stop();
    }

    /// <summary>Gives the radio back. Also call it when the window closes.</summary>
    [RelayCommand]
    public void Stop()
    {
        if (Selected is { UnitId: > 0 }) Selected = null; // or opening the list would start it again
        _session.ExternalAWACS.LeaveIntercom(_radioId);
    }
}

/// <param name="Crew">Everyone in it who is on the server.</param>
public sealed record AircraftIntercom(uint UnitId, string Type, List<string> Crew)
{
    public override string ToString()
    {
        return $"{Type}: {string.Join(' ', Crew).Trim()}";
    }
}