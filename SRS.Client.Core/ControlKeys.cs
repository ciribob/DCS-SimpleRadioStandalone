using System;
using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>What keys do to the radios, apart from push-to-talk. Each does it once when it is pressed.</summary>
public sealed class ControlKeys(ClientSession session)
{
    private readonly object _lock = new();
    private HashSet<InputBinding> _down = [];

    /// <summary>A key was pressed, also one that isn't for the radios, such as those for windows.</summary>
    public event Action<InputBinding> Pressed;

    /// <param name="pressed">Everything that is down.</param>
    public void Update(IReadOnlyCollection<InputBinding> pressed)
    {
        List<InputBinding> now;
        lock (_lock)
        {
            now = pressed.Where(binding => !_down.Contains(binding)).ToList();
            _down = [.. pressed];
        }

        foreach (var binding in now)
        {
            if (session.Player.Radios.IsCurrent()) Do(binding);
            Pressed?.Invoke(binding);
        }
    }

    private void Do(InputBinding binding)
    {
        var controls = session.Controls;
        var radio = session.Player.Radios.selected;
        switch (binding)
        {
            case InputBinding.Up100: controls.UpdateRadioFrequency(100, radio); break;
            case InputBinding.Up10: controls.UpdateRadioFrequency(10, radio); break;
            case InputBinding.Up1: controls.UpdateRadioFrequency(1, radio); break;
            case InputBinding.Up01: controls.UpdateRadioFrequency(0.1, radio); break;
            case InputBinding.Up001: controls.UpdateRadioFrequency(0.01, radio); break;
            case InputBinding.Up0001: controls.UpdateRadioFrequency(0.001, radio); break;
            case InputBinding.Down100: controls.UpdateRadioFrequency(-100, radio); break;
            case InputBinding.Down10: controls.UpdateRadioFrequency(-10, radio); break;
            case InputBinding.Down1: controls.UpdateRadioFrequency(-1, radio); break;
            case InputBinding.Down01: controls.UpdateRadioFrequency(-0.1, radio); break;
            case InputBinding.Down001: controls.UpdateRadioFrequency(-0.01, radio); break;
            case InputBinding.Down0001: controls.UpdateRadioFrequency(-0.001, radio); break;
            case InputBinding.ToggleGuard: controls.ToggleGuard(radio); break;
            case InputBinding.ToggleEncryption: controls.ToggleEncryption(radio); break;
            case InputBinding.EncryptionKeyIncrease: controls.IncreaseEncryptionKey(radio); break;
            case InputBinding.EncryptionKeyDecrease: controls.DecreaseEncryptionKey(radio); break;
            case InputBinding.NextRadio: controls.SelectNextRadio(); break;
            case InputBinding.PreviousRadio: controls.SelectPreviousRadio(); break;
            case InputBinding.RadioChannelUp: controls.RadioChannelUp(radio); break;
            case InputBinding.RadioChannelDown: controls.RadioChannelDown(radio); break;
            case InputBinding.RadioVolumeUp: controls.RadioVolumeUp(radio); break;
            case InputBinding.RadioVolumeDown: controls.RadioVolumeDown(radio); break;
            case InputBinding.TransponderIDENT: session.Transponder.ToggleIdent(); break;
            case InputBinding.TransponderPowerToggle: session.Transponder.TogglePower(); break;
        }
    }
}