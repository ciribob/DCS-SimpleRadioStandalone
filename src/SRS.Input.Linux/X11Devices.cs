using System;
using System.Collections.Generic;
using System.Linq;
using SRS.Input.DirectInput;
using Key = SharpDX.DirectInput.Key;

namespace SRS.Input.Linux;

/// <summary>All keyboards together, with the id and numbers they have on Windows. So a profile works on both.</summary>
internal sealed class X11Keyboard(X11Display display) : IInputDevice
{
    // X11 has the key codes of the kernel, plus 8
    private const int Offset = 8;

    // the keys that have another code on Windows
    private static readonly Dictionary<int, Key> Moved = new()
    {
        [96] = Key.NumberPadEnter, [97] = Key.RightControl, [98] = Key.Divide, [99] = Key.PrintScreen, [100] = Key.RightAlt,
        [102] = Key.Home, [103] = Key.Up, [104] = Key.PageUp, [105] = Key.Left, [106] = Key.Right, [107] = Key.End,
        [108] = Key.Down, [109] = Key.PageDown, [110] = Key.Insert, [111] = Key.Delete, [113] = Key.Mute,
        [114] = Key.VolumeDown, [115] = Key.VolumeUp, [119] = Key.Pause, [125] = Key.LeftWindowsKey,
        [126] = Key.RightWindowsKey, [127] = Key.Applications, [183] = Key.F13, [184] = Key.F14, [185] = Key.F15
    };

    private readonly byte[] _keys = new byte[32];

    public Guid Id => DirectInputKeys.SystemKeyboard;
    public string Name => "Keyboard";

    public IReadOnlyList<Press> Read()
    {
        display.ReadKeys(_keys);
        return Down(_keys);
    }

    public void Dispose()
    {
    }

    /// <param name="keys">A bit for each key code of X11.</param>
    internal static IReadOnlyList<Press> Down(ReadOnlySpan<byte> keys)
    {
        var down = new List<Press>();
        for (var code = Offset; code < keys.Length * 8; code++)
            if ((keys[code / 8] >> (code % 8) & 1) != 0 && NumberOf(code - Offset) is { } number)
                down.Add(new Press(number));
        return down;
    }

    /// <param name="code">Of the kernel, from linux/input-event-codes.h.</param>
    internal static int? NumberOf(int code)
    {
        // the oldest keys have the same code everywhere
        var key = Moved.TryGetValue(code, out var moved) ? moved : code is > 0 and <= (int)Key.F12 ? (Key)code : Key.Unknown;
        return key != Key.Unknown && DirectInputKeys.NumberOf(key) is var number and >= 0 ? number : null;
    }
}

/// <summary>All mice together, with the id and numbers they have on Windows.</summary>
internal sealed class X11Mouse(X11Display display) : IInputDevice
{
    // the button of X11 for each button of Windows: left, right, middle and the two at the side. 4 to 7 are the wheel
    private static readonly int[] Buttons = [1, 3, 2, 8, 9, 10, 11, 12];

    public Guid Id { get; } = new("6f1d2b60-d5a0-11cf-bfc7-444553540000");
    public string Name => "Mouse";

    public IReadOnlyList<Press> Read()
    {
        return Down(display.ReadButtons());
    }

    public bool MayBind(int button)
    {
        return button != 0;
    }

    public void Dispose()
    {
    }

    internal static IReadOnlyList<Press> Down(uint buttons)
    {
        return Enumerable.Range(0, Buttons.Length).Where(i => (buttons >> Buttons[i] & 1) != 0).Select(i => new Press(i)).ToList();
    }
}
