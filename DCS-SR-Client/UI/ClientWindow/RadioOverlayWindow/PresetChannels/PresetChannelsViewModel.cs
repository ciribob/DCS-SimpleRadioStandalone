using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow.PresetChannels;

public class PresetChannelsViewModel : INotifyPropertyChanged, IRadioPresets, IHandle<ProfileChangedMessage>,
    IHandle<ServerSettingsPresetsSettingChangedMessage>
{
    private readonly IPresetChannelsStore _channelsStore;
    private readonly RadioControls _controls;
    private readonly PlayerState _player;
    private readonly SyncedServerSettings _server;
    private readonly object _presetChannelLock = new();
    private ObservableCollection<PresetChannel> _presetChannels;
    private int _radioId;
    private Visibility _showPresetCreate = Visibility.Visible;
    private ProfileStore _profileSettings = ClientSettingsStore.Instance.Profiles;

    public PresetChannelsViewModel(IPresetChannelsStore channels, int radioId, PlayerState player, RadioControls controls,
        SyncedServerSettings server)
    {
        _player = player;
        _controls = controls;
        _server = server;
        _radioId = radioId;
        _channelsStore = channels;
        ReloadCommand = new DelegateCommand(OnReload);
        DropDownClosedCommand = new DelegateCommand(DropDownClosed);
        PresetChannels = new ObservableCollection<PresetChannel>();
        PresetCreateCommand = new DelegateCommand(CreatePreset);
        EventBus.Instance.SubscribeOnUIThread(this);
    }

    public ICommand DropDownClosedCommand { get; }

    public DelegateCommand PresetCreateCommand { get; set; }

    public Visibility ShowPresetCreate
    {
        get => _showPresetCreate;
        set
        {
            _showPresetCreate = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("ShowPresetCreate"));
        }
    }

    public ObservableCollection<PresetChannel> PresetChannels
    {
        get => _presetChannels;
        set
        {
            _presetChannels = value;
            BindingOperations.EnableCollectionSynchronization(_presetChannels, _presetChannelLock);
        }
    }

    public int RadioId
    {
        private get => _radioId;
        set
        {
            _radioId = value;
            Reload();
        }
    }


    public ICommand ReloadCommand { get; }

    IReadOnlyList<PresetChannel> IRadioPresets.Channels => PresetChannels;

    public PresetChannel SelectedPresetChannel { get; set; }

    public double Max { get; set; }
    public double Min { get; set; }

    public event PropertyChangedEventHandler PropertyChanged;

    private void DropDownClosed()
    {
        if (SelectedPresetChannel != null
            && SelectedPresetChannel.Value is double
            && (double)SelectedPresetChannel.Value > 0 && RadioId > 0)
            _controls.SelectRadioChannel(SelectedPresetChannel, RadioId);
    }

    public void Load(double min, double max)
    {
        Min = min;
        Max = max;
        Reload();
    }

    public void Reload()
    {
        PresetChannels.Clear();
        ShowPresetCreate = Visibility.Collapsed;

        var radio = _player.Radios.radios[_radioId];
        var serverPresets =
            _server.GetPresetChannels(FilePresetChannelsStore.NormaliseString(radio.name));
        foreach (var channel in PresetList.Build(radio.name, radio.modulation, Min, Max,
                     _profileSettings.Current.ServerPresets, _channelsStore, serverPresets))
            PresetChannels.Add(channel);

        if (PresetChannels.Count == 0) ShowPresetCreate = Visibility.Visible;
    }

    private void OnReload()
    {
        Reload();
    }

    private void CreatePreset()
    {
        var radios = _player.Radios.radios;

        var radio = radios[_radioId];

        if (radio.modulation != Modulation.DISABLED &&
            radio.modulation != Modulation.INTERCOM)
        {
            var path = _channelsStore.CreatePresetFile(radio.name);
            if (path != null)
            {
                var res = MessageBox.Show($"Created presets file at path:\n {path} \n\nOpen the file?",
                    "Created Preset File", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No);
                if (res == MessageBoxResult.Yes)
                    try
                    {
                        Process.Start(new ProcessStartInfo(path)
                            { UseShellExecute = true });
                    }
                    catch (Exception)
                    {
                    }
            }
        }
    }

    public void Clear()
    {
        PresetChannels.Clear();
    }

    public Task HandleAsync(ProfileChangedMessage message, CancellationToken cancellationToken)
    {
        ReloadCommand.Execute(null);
        return Task.CompletedTask;
    }

    public Task HandleAsync(ServerSettingsPresetsSettingChangedMessage message, CancellationToken cancellationToken)
    {
        ReloadCommand.Execute(null);
        return Task.CompletedTask;
    }
}