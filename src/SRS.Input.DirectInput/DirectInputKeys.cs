using System;
using SharpDX.DirectInput;
using SRS.Settings.Input;

namespace SRS.Input.DirectInput;

/// <summary>Profiles have the place of a key in the list of all keys, which is not its DirectInput code.</summary>
public static class DirectInputKeys
{
    /// <summary>The id that Windows gives to all keyboards together.</summary>
    public static readonly Guid SystemKeyboard = new("6f1d2b61-d5a0-11cf-bfc7-444553540000");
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

    public static int NumberOf(Key key)
    {
        return Array.IndexOf(All, key);
    }
}