using System;
using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Input;

/// <summary>What was down on all devices at one moment.</summary>
public sealed class InputState(IReadOnlyDictionary<Guid, IReadOnlyList<Press>> presses)
{
    // everything from Modifier... on belongs to the binding 100 before it
    private const int ModifierOffset = 100;

    private static readonly InputBinding[] Bindings = Enum.GetValues<InputBinding>()
        .Where(binding => (int)binding < (int)InputBinding.ModifierIntercom).Order().ToArray();

    public bool IsPressed(InputDevice bound)
    {
        if (!presses.TryGetValue(bound.InstanceGuid, out var down)) return false;

        foreach (var press in down)
            if (press.Button == bound.Button && (press.Position == null || press.Position == bound.ButtonValue))
                return true;
        return false;
    }

    /// <summary>
    ///     The bindings that are down with their modifiers. When one is part of another, only the longer one counts: with PTT
    ///     on space and radio 1 on space and 1, both keys together are only radio 1.
    /// </summary>
    public IReadOnlyList<InputBinding> Pressed(IReadOnlyDictionary<InputBinding, InputDevice> bound)
    {
        var active = new List<(InputBinding Binding, InputDevice Main, InputDevice Modifier)>();
        foreach (var binding in Bindings)
        {
            if (!bound.TryGetValue(binding, out var main) || !IsPressed(main)) continue;
            if (bound.TryGetValue(binding + ModifierOffset, out var modifier) && !IsPressed(modifier)) continue;

            var part = false;
            for (var i = 0; i < active.Count; i++)
            {
                var other = active[i];
                if (other.Modifier == null && modifier != null)
                {
                    if (!other.Main.IsSameBind(main) && !other.Main.IsSameBind(modifier)) continue;
                    active.RemoveAt(i);
                    break;
                }

                if (other.Modifier != null && modifier == null &&
                    (other.Main.IsSameBind(main) || other.Modifier.IsSameBind(main)))
                {
                    part = true;
                    break;
                }
            }

            if (!part) active.Add((binding, main, modifier));
        }

        return active.Select(entry => entry.Binding).ToList();
    }
}