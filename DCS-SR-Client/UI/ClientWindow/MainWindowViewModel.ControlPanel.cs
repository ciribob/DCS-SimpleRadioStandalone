using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.CoreAudioApi;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;

/// <summary>
///     What the SRS panel inside DCS can do. Nothing here may open a message: the player can't see it, above all in VR.
/// </summary>
public partial class MainWindowViewModel
{
    private DCSControlPanelHandler _controlPanel;
    private ControlPanelProblem _problem;
    private string _offeredServer = "";
    private int _attempt; // to connect from the panel, which Disconnect gives up

    private ControlPanelState HandleControlPanel(ControlPanelRequest request)
    {
        if (request.Command != ControlPanelCommand.Status && _problem == ControlPanelProblem.Failed) _problem = ControlPanelProblem.None;

        try
        {
            CarryOut(request);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Unable to carry out {request.Command} from DCS");
            _problem = ControlPanelProblem.Failed;
        }

        return CurrentState(request.Lists);
    }

    private void CarryOut(ControlPanelRequest request)
    {
        switch (request.Command)
        {
            case ControlPanelCommand.Connect:
                _ = ConnectFromPanelAsync(request.Address ?? "");
                break;
            case ControlPanelCommand.Disconnect:
                _problem = ControlPanelProblem.None;
                if (IsConnected)
                {
                    Stop();
                }
                else
                {
                    _attempt++;
                    ConnectIsEnabled = true;
                }

                break;
            case ControlPanelCommand.Microphone:
                SelectMicrophone(request.Index, request.Name);
                break;
            case ControlPanelCommand.Speakers:
                SelectSpeakers(request.Index, request.Name);
                break;
            case ControlPanelCommand.Volume:
                SpeakerBoost = Math.Clamp(request.Value, 0, 1);
                NotifyPropertyChanged(nameof(SpeakerBoost));
                NotifyPropertyChanged(nameof(SpeakerBoostText));
                break;
            case ControlPanelCommand.Profile:
                EventBus.Instance.PublishOnUIThreadAsync(new SelectProfileMessage { Name = request.Name });
                break;
            case ControlPanelCommand.Switch:
                ControlPanelSwitches.Set(_globalSettings, request.Name, request.On);
                EventBus.Instance.PublishOnUIThreadAsync(new SettingsChangedMessage());
                break;
            case ControlPanelCommand.RadioEffect:
                _globalSettings.ProfileSettingsStore.SetClientSettingFloat(ProfileSettingsKeys.RadioEffectsRatio, (float)Math.Clamp(request.Value, 0, 1));
                EventBus.Instance.PublishOnUIThreadAsync(new SettingsChangedMessage());
                break;
            case ControlPanelCommand.RefreshSoundDevices:
                AudioInput.Refresh();
                AudioOutput.Refresh();
                NotifyPropertyChanged(nameof(PreviewEnabled));
                break;
            case ControlPanelCommand.RescanControllers:
                InputDeviceManager.Instance.InitDevices();
                break;
        }
    }

    private ControlPanelState CurrentState(bool lists)
    {
        var state = new ControlPanelState
        {
            Connection = ClientState.IsConnected && IsConnected ? "Connected"
                : IsConnected || !ConnectIsEnabled ? "Connecting" : "Disconnected",
            Problem = _problem,
            Address = ServerAddress,
            OfferedAddress = _offeredServer,
            Players = Clients.Total,
            VoIP = IsConnected && IsVoIPConnected,
            // these only arrive while SRS is connected
            Game = IsConnected && ClientState.IsGameConnected,
            LotATC = IsConnected && ClientState.IsLotATCConnected,
            LotATCName = ClientState.ATCAWACSToolName,
            DevicesEnabled = AudioSettingsEnabled,
            Volume = SpeakerBoost,
            VolumeText = SpeakerBoostText,
            Microphone = AudioInput.InputAudioDevices.IndexOf(AudioInput.SelectedAudioInput),
            Speakers = AudioOutput.OutputAudioDevices.IndexOf(AudioOutput.SelectedAudioOutput),
            Profile = CurrentProfile,
            AutomaticProfiles = _globalSettings.GetClientSettingBool(GlobalSettingsKeys.AutoSelectSettingsProfile),
            Controls = AircraftControls.Of(ClientState.DcsPlayerRadioInfo, _globalSettings.ProfileSettingsStore),
            Switches = ControlPanelSwitches.Read(_globalSettings),
            RadioEffect = _globalSettings.ProfileSettingsStore.GetClientSettingFloat(ProfileSettingsKeys.RadioEffectsRatio)
        };
        if (!lists) return state;

        state.Servers = FavouriteServersViewModel.Addresses.Select(a => new ControlPanelServer(Short(a.Name), a.Address)).ToList();
        state.MicrophoneList = AudioInput.InputAudioDevices.Select(d => Short(d.Text)).ToList();
        state.SpeakersList = AudioOutput.OutputAudioDevices.Select(d => Short(d.Text)).ToList();
        state.ProfileList = _globalSettings.ProfileSettingsStore.ProfileNames;
        return state;
    }

    private static string Short(string text)
    {
        return text is { Length: > 60 } ? text[..60] : text ?? "";
    }

    private async Task ConnectFromPanelAsync(string address)
    {
        if (IsConnected || !ConnectIsEnabled) return;

        address = address.Trim();
        _problem = ControlPanelProblem.None;
        ConnectIsEnabled = false;
        var attempt = ++_attempt;
        bool valid;
        try
        {
            valid = await IsServerAddressAsync(address);
        }
        finally
        {
            if (attempt == _attempt) ConnectIsEnabled = true;
        }

        if (attempt != _attempt) return;

        if (!valid)
        {
            _problem = ControlPanelProblem.InvalidAddress;
            return;
        }

        // DCS may have connected us meanwhile, and ConnectAsync would end that
        if (IsConnected) return;

        ServerAddress = address;
        var favourite = FavouriteServersViewModel.Addresses.FirstOrDefault(a => a.Address == address);
        if (favourite != null) EAMPassword = favourite.EAMCoalitionPassword;
        await ConnectAsync(false);
    }

    /// <summary>Finds out beforehand what ConnectAsync would open a message for.</summary>
    private static async Task<bool> IsServerAddressAsync(string address)
    {
        var parts = address.Split(':');
        if (parts.Length > 2 || parts[0].Length is 0 or > 255 || !parts[0].All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_')) return false;
        if (parts.Length == 2 && (!int.TryParse(parts[1], out var port) || port is < 1 or > 65535)) return false;

        try
        {
            var found = await Dns.GetHostAddressesAsync(parts[0]);
            return found.Any(ip => ip.AddressFamily == AddressFamily.InterNetwork);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            return false;
        }
    }

    /// <param name="name">As the panel showed it, in case the list has changed since.</param>
    private void SelectMicrophone(int index, string name)
    {
        var device = AudioInput.InputAudioDevices.ElementAtOrDefault(index);
        if (!AudioSettingsEnabled || device == null || Short(device.Text) != name || device == AudioInput.SelectedAudioInput) return;

        if (Works(ControlPanelProblem.Microphone, () => AudioManager.CheckMicrophone((MMDevice)device.Value)))
            AudioInput.SelectedAudioInput = device;
    }

    /// <inheritdoc cref="SelectMicrophone" />
    private void SelectSpeakers(int index, string name)
    {
        var device = AudioOutput.OutputAudioDevices.ElementAtOrDefault(index);
        if (!AudioSettingsEnabled || device == null || Short(device.Text) != name || device == AudioOutput.SelectedAudioOutput) return;

        if (Works(ControlPanelProblem.Speakers, () => AudioManager.CheckSpeakers((MMDevice)device.Value)))
            AudioOutput.SelectedAudioOutput = device;
    }

    /// <summary>A device that can't be opened closes SRS when it connects, so it is tried first.</summary>
    private bool Works(ControlPanelProblem problem, Action check)
    {
        try
        {
            check();
            _problem = ControlPanelProblem.None;
            return true;
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "The device chosen in DCS can't be used");
            _problem = problem;
            return false;
        }
    }
}
