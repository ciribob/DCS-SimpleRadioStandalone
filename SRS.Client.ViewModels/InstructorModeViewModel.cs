using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Turns a radio of External AWACS mode into the intercom of someone's aircraft.</summary>
public sealed partial class InstructorModeViewModel : ObservableObject
{
    private readonly object _lock = new();
    private readonly int _radioId;
    private readonly ClientSession _session;
    [ObservableProperty] private IReadOnlyList<AircraftIntercom> _aircraft = [];

    /// <summary>The radio as it was. Null when it isn't an intercom.</summary>
    private Radio _previous;

    [ObservableProperty] private AircraftIntercom _selected;

    public InstructorModeViewModel(ClientSession session, int radioId)
    {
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

        Aircraft = [new AircraftIntercom(0, "None", ["Disabled"]), .. aircraft.Values];
    }

    /// <summary>The user is done with the list, and may have chosen another aircraft.</summary>
    [RelayCommand]
    private void Apply()
    {
        if (Selected is { UnitId: > 0 } aircraft) Start(aircraft);
        else Stop();
    }

    private void Start(AircraftIntercom aircraft)
    {
        lock (_lock)
        {
            var radio = _session.Player.Radios.radios[_radioId].DeepClone();
            if (_previous == null)
            {
                _previous = radio.DeepClone();
                _session.Server.Updated += OnServerSettings;
                _session.ExternalAwacs.Stopped += Forget;
            }

            radio.IntercomUnitId = aircraft.UnitId;
            radio.rtMode = Radio.RetransmitMode.DISABLED;
            radio.modulation = Modulation.INTERCOM;
            radio.freqMode = Radio.FreqMode.COCKPIT;
            radio.guardFreqMode = Radio.FreqMode.COCKPIT;
            radio.secFreq = -1;
            radio.volMode = Radio.VolumeMode.OVERLAY;
            radio.freq = 10000;
            radio.freqMin = 1000;
            radio.freqMax = 100000;
            radio.channel = -1;
            radio.model = "INTERCOM";
            radio.name = "INTERCOM";
            radio.encMode = Radio.EncryptionMode.NO_ENCRYPTION;
            radio.rxOnly = false;
            _session.ExternalAwacs.ReplaceRadio(_radioId, radio);
        }
    }

    /// <summary>Gives the radio back. Also call it when the window closes.</summary>
    [RelayCommand]
    public void Stop()
    {
        lock (_lock)
        {
            if (_previous == null) return;

            _session.Player.Radios.radios[_radioId] = _previous.DeepClone();
            _session.ExternalAwacs.ReplaceRadio(_radioId, _previous);
            Forget();
        }
    }

    private void OnServerSettings()
    {
        if (!_session.Server.Current.InstructorModeAllowed) Stop();
    }

    /// <summary>The radios are gone when External AWACS mode ends, so there is nothing to give back.</summary>
    private void Forget()
    {
        lock (_lock)
        {
            _previous = null;
            _session.Server.Updated -= OnServerSettings;
            _session.ExternalAwacs.Stopped -= Forget;
        }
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