using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The controls page: the keys and buttons of the selected profile.</summary>
public sealed partial class KeysViewModel : ObservableObject
{
    private readonly ISettingsDialogs _dialogs;
    private readonly IKeys _keys;
    private readonly ProfileStore _profiles;
    private readonly UIThread _thread = new();
    private CancellationTokenSource _waiting;

    public KeysViewModel(ClientSettingsStore settings, IKeys keys, ISettingsDialogs dialogs)
    {
        _profiles = settings.Profiles;
        _keys = keys;
        _dialogs = dialogs;
        Actions = keys.Actions.Select(action => new KeyActionViewModel(
            new KeyViewModel(this, action.Binding, action.Name),
            new KeyViewModel(this, action.Modifier, action.ModifierName))).ToList();

        _profiles.Selected += () => _ = _thread.RunAsync(() =>
        {
            foreach (var action in Actions)
            {
                action.Key.Refresh();
                action.Modifier.Refresh();
            }

            return Task.CompletedTask;
        });
    }

    public IReadOnlyList<KeyActionViewModel> Actions { get; }

    [RelayCommand]
    private async Task Rescan()
    {
        await _dialogs.ShowRescanAsync();
        _keys.Rescan();
    }

    internal InputDevice Bound(InputBinding binding)
    {
        return _profiles.Bindings.GetValueOrDefault(binding);
    }

    internal string NameOf(InputDevice bound)
    {
        return _keys.NameOf(bound);
    }

    internal void Clear(InputBinding binding)
    {
        _profiles.RemoveBinding(binding);
    }

    /// <summary>Only one can wait at a time: the last one that was asked for.</summary>
    internal async Task SetAsync(InputBinding binding)
    {
        _waiting?.Cancel();
        var waiting = _waiting = new CancellationTokenSource();
        try
        {
            var device = await _keys.WaitForPressAsync(waiting.Token);
            device.InputBind = binding;
            _profiles.SetBinding(device);
        }
        catch (OperationCanceledException)
        {
            // another one is being set instead
        }
    }
}

/// <summary>An action, with the key for it and the one that has to be held down as well.</summary>
public sealed record KeyActionViewModel(KeyViewModel Key, KeyViewModel Modifier);

public sealed partial class KeyViewModel : ObservableObject
{
    private readonly InputBinding _binding;
    private readonly KeysViewModel _keys;

    /// <summary>What is written on the key or button. Null without one.</summary>
    [ObservableProperty] private string _button;

    /// <summary>Not while it waits for a press.</summary>
    [ObservableProperty] private bool _canChange = true;

    /// <summary>Null without one.</summary>
    [ObservableProperty] private string _device;

    internal KeyViewModel(KeysViewModel keys, InputBinding binding, string name)
    {
        _keys = keys;
        _binding = binding;
        Name = name;
        Refresh();
    }

    public string Name { get; }

    internal void Refresh()
    {
        var bound = _keys.Bound(_binding);
        Device = bound?.DeviceName;
        Button = bound == null ? null : _keys.NameOf(bound);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Set()
    {
        CanChange = false;
        try
        {
            await _keys.SetAsync(_binding);
        }
        finally
        {
            CanChange = true;
        }

        Refresh();
    }

    [RelayCommand]
    private void Clear()
    {
        _keys.Clear(_binding);
        Refresh();
    }
}