using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using SharpDX.DirectInput;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Input;

/// <summary>Profiles have the place of a key in the list of all keys, which is not its DirectInput code.</summary>
public static class DirectInputKeys
{
    private static readonly Guid SystemKeyboard = new("6f1d2b61-d5a0-11cf-bfc7-444553540000");
    private static readonly Key[] All = Enum.GetValues<Key>();

    // the name of the device depends on the language of Windows
    public static bool IsKeyboard(InputDevice bound)
    {
        return bound.InstanceGuid == SystemKeyboard || bound.DeviceName?.ToLowerInvariant() == "keyboard";
    }

    public static string NameOf(int number)
    {
        return number >= 0 && number < All.Length ? All[number].ToString() : number.ToString();
    }

    internal static int NumberOf(Key key)
    {
        return Array.IndexOf(All, key);
    }
}