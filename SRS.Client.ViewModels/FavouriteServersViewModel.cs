using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.Favourites;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The servers the user goes back to. Every change is saved at once.</summary>
public sealed partial class FavouriteServersViewModel : ObservableObject
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IDialogs _dialogs;
    private readonly ISettingsStore<ClientSettings> _settings;
    private readonly CsvFavouriteServerStore _store;
    [ObservableProperty] private string _newAddress;
    [ObservableProperty] private string _newName;
    [ObservableProperty] private string _newPassword;
    [ObservableProperty] private ServerAddress _selected;

    public FavouriteServersViewModel(CsvFavouriteServerStore store, ISettingsStore<ClientSettings> settings,
        IDialogs dialogs)
    {
        _store = store;
        _settings = settings;
        _dialogs = dialogs;
        Addresses.CollectionChanged += OnAddressesChanged;
        try
        {
            foreach (var address in store.LoadFromStore()) Addresses.Add(address);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to load favourite servers");
            _ = dialogs.ShowErrorAsync("Favourite servers", $"Failed to load favourite servers: {ex.Message}");
        }
    }

    public ObservableCollection<ServerAddress> Addresses { get; } = [];

    /// <summary>The one to start with.</summary>
    public ServerAddress Default =>
        Addresses.FirstOrDefault(address => address.IsDefault) ?? Addresses.FirstOrDefault();

    /// <summary>Puts a server in the place of another.</summary>
    public void Move(ServerAddress address, ServerAddress to)
    {
        var from = Addresses.IndexOf(address);
        var target = Addresses.IndexOf(to);
        if (from >= 0 && target >= 0) Addresses.Move(from, target);
    }

    [RelayCommand]
    private void Add()
    {
        Addresses.Add(new ServerAddress(NewName, NewAddress,
            string.IsNullOrWhiteSpace(NewPassword) ? null : NewPassword, Addresses.Count == 0));
        Save();
    }

    [RelayCommand]
    private void Remove()
    {
        if (Selected == null) return;

        Addresses.Remove(Selected);

        var last = _settings.Current.LastServer;
        if (Addresses.Count == 0 && !string.IsNullOrEmpty(last))
            Addresses.Add(new ServerAddress(last, last, null, true));

        Save();
    }

    [RelayCommand]
    private void MakeDefault(ServerAddress address)
    {
        if (address == null || address.IsDefault) return;

        foreach (var other in Addresses) other.IsDefault = other == address;
        Save();
    }

    private void Save()
    {
        if (!_store.SaveToStore(Addresses))
            _ = _dialogs.ShowErrorAsync("Favourite server save failure",
                "Failed to save favourite servers. Please check logs for details.");
    }

    private void OnAddressesChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Move)
        {
            Save();
            return;
        }

        foreach (ServerAddress address in e.NewItems ?? Array.Empty<ServerAddress>())
            address.PropertyChanged += OnAddressChanged;
        foreach (ServerAddress address in e.OldItems ?? Array.Empty<ServerAddress>())
            address.PropertyChanged -= OnAddressChanged;
    }

    private void OnAddressChanged(object sender, PropertyChangedEventArgs e)
    {
        // MakeDefault changes several, and saves once
        if (e.PropertyName != nameof(ServerAddress.IsDefault)) Save();
    }
}