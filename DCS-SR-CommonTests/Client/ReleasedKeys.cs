using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Client;

/// <summary>
///     How 2.4.1.0 decided which bindings are active, copied from the loop of InputDeviceManager.StartPTTListening. Only the
///     calls to the devices were replaced.
/// </summary>
internal static class ReleasedKeys
{
    public static List<InputBinding> Pressed(IReadOnlyDictionary<InputBinding, InputDevice> profile,
        Func<InputDevice, bool> getButtonState)
    {
        var bindStates = new List<State>();
        for (var i = (int)InputBinding.Intercom; i <= (int)InputBinding.AwacsOverlayToggle; i++)
        {
            if (!profile.ContainsKey((InputBinding)i)) continue;
            var bindState = new State { MainDevice = profile[(InputBinding)i] };
            if (profile.ContainsKey((InputBinding)i + 100))
                bindState.ModifierDevice = profile[(InputBinding)i + 100];
            bindStates.Add(bindState);
        }

        for (var i = 0; i < bindStates.Count; i++)
        {
            var bindState = bindStates[i];
            bindState.IsActive = getButtonState(bindState.MainDevice);
            if (bindState.ModifierDevice != null)
                bindState.IsActive = bindState.IsActive && getButtonState(bindState.ModifierDevice);

            if (bindState.IsActive)
                for (var j = 0; j < i; j++)
                {
                    var previousBind = bindStates[j];
                    if (!previousBind.IsActive) continue;

                    if (previousBind.ModifierDevice == null && bindState.ModifierDevice != null)
                    {
                        if (previousBind.MainDevice.IsSameBind(bindState.MainDevice))
                        {
                            previousBind.IsActive = false;
                            break;
                        }

                        if (previousBind.MainDevice.IsSameBind(bindState.ModifierDevice))
                        {
                            previousBind.IsActive = false;
                            break;
                        }
                    }
                    else if (previousBind.ModifierDevice != null && bindState.ModifierDevice == null)
                    {
                        if (previousBind.MainDevice.IsSameBind(bindState.MainDevice))
                        {
                            bindState.IsActive = false;
                            break;
                        }

                        if (previousBind.ModifierDevice.IsSameBind(bindState.MainDevice))
                        {
                            bindState.IsActive = false;
                            break;
                        }
                    }
                }
        }

        var active = new List<InputBinding>();
        foreach (var bindState in bindStates)
            if (bindState.IsActive)
                active.Add(bindState.MainDevice.InputBind);
        return active;
    }

    private sealed class State
    {
        public InputDevice MainDevice { get; init; }
        public InputDevice ModifierDevice { get; set; }
        public bool IsActive { get; set; }
    }
}