using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

/// <summary>A user who always gives the same answers.</summary>
public class FakeDesktop : ISettingsDialogs, IClientWindows
{
    public ConcurrentQueue<string> Log { get; } = new();
    public bool Answer { get; set; }

    /// <summary>What is typed in one after the other, until one isn't taken. Then the user gives up.</summary>
    public Queue<string> Names { get; } = new();

    public void ToggleRadioOverlay()
    {
        Add("radio overlay");
    }

    public void ToggleAwacsOverlay()
    {
        Add("awacs overlay");
    }

    public void ToggleServerSettings()
    {
        Add("server settings");
    }

    public void ToggleClientList()
    {
        Add("client list");
    }

    public void ResetRadioOverlay()
    {
        Add("reset overlay");
    }

    public void UseDarkTheme(bool dark)
    {
        Add(dark ? "dark" : "light");
    }

    public Task ShowErrorAsync(string title, string text)
    {
        return Add($"error {text}");
    }

    public Task<bool> AskAsync(string title, string text)
    {
        return Task.FromResult(Answer);
    }

    public void Open(string target)
    {
        Add($"open {target}");
    }

    public Task ShowRestartForControlsAsync()
    {
        return Add("restart for controls");
    }

    public Task ShowRestartForControllersAsync()
    {
        return Add("restart for controllers");
    }

    public Task<bool> AskToRequireAdminAsync()
    {
        Add("admin?");
        return Task.FromResult(Answer);
    }

    public Task<bool> AskToDeleteProfileAsync(string name)
    {
        Add($"delete {name}?");
        return Task.FromResult(Answer);
    }

    public Task<string> AskProfileNameAsync(string renaming, Func<string, bool> isTaken)
    {
        Add($"name for {renaming ?? "new"}?");
        while (Names.TryDequeue(out var name))
            if (!isTaken(name)) return Task.FromResult(name);
            else Add($"{name} is taken");
        return Task.FromResult<string>(null);
    }

    public Task SaveFolderAsync()
    {
        return Add("folder");
    }

    public Task ShowRescanAsync()
    {
        return Add("rescan");
    }

    protected Task Add(string entry)
    {
        Log.Enqueue(entry);
        return Task.CompletedTask;
    }
}

public sealed class FakeKeys : IKeys
{
    private TaskCompletionSource<InputDevice> _press = new();

    public int Rescans { get; private set; }

    public IReadOnlyList<KeyAction> Actions { get; } =
    [
        new(InputBinding.Ptt, "PTT", "PTT Modifier"), new(InputBinding.Switch1, "Radio 1", "Radio 1 Modifier")
    ];

    public string NameOf(InputDevice bound)
    {
        return $"key {bound.Button}";
    }

    public Task<InputDevice> WaitForPressAsync(CancellationToken cancellationToken)
    {
        _press = new TaskCompletionSource<InputDevice>();
        return _press.Task.WaitAsync(cancellationToken);
    }

    public void Rescan()
    {
        Rescans++;
    }

    public void Press(string device, int button)
    {
        _press.SetResult(new InputDevice { DeviceName = device, Button = button, ButtonValue = 1 });
    }
}