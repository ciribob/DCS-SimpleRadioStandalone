using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace SRS.Input.Linux;

/// <summary>
///     Which buttons of a joystick are down. The kernel only tells what changes, but starts with how everything is.
/// </summary>
internal sealed class JoystickState(IReadOnlyList<int> axes)
{
    public const int EventSize = 8;

    // profiles have hat switches after the 128 buttons that DirectInput knows
    private const int FirstHat = 128;

    // from linux/input-event-codes.h and linux/joystick.h
    private const int FirstHatAxis = 0x10;
    private const int LastHatAxis = 0x17;
    private const byte Button = 1;
    private const byte Axis = 2;
    private const byte Start = 0x80;

    private readonly SortedSet<int> _down = [];
    private readonly (int X, int Y)[] _hats = new (int, int)[(LastHatAxis - FirstHatAxis + 1) / 2];

    /// <param name="change">One struct js_event.</param>
    public void Apply(ReadOnlySpan<byte> change)
    {
        var value = Math.Sign(BinaryPrimitives.ReadInt16LittleEndian(change[4..]));
        var number = change[7];
        switch (change[6] & ~Start)
        {
            case Button when number < FirstHat:
                if (value != 0) _down.Add(number);
                else _down.Remove(number);
                break;
            case Axis when number < axes.Count && axes[number] is >= FirstHatAxis and <= LastHatAxis and var axis:
                ref var hat = ref _hats[(axis - FirstHatAxis) / 2];
                if (axis % 2 == 0) hat.X = value;
                else hat.Y = value;
                break;
        }
    }

    public IReadOnlyList<Press> Presses()
    {
        var presses = new List<Press>();
        foreach (var button in _down) presses.Add(new Press(button));
        for (var i = 0; i < _hats.Length; i++)
            if (Direction(_hats[i]) is { } position)
                presses.Add(new Press(FirstHat + i, position));
        return presses;
    }

    /// <summary>As DirectInput has it: hundredths of a degree, clockwise from the top.</summary>
    private static int? Direction((int X, int Y) hat)
    {
        return hat switch
        {
            (0, -1) => 0,
            (1, -1) => 4500,
            (1, 0) => 9000,
            (1, 1) => 13500,
            (0, 1) => 18000,
            (-1, 1) => 22500,
            (-1, 0) => 27000,
            (-1, -1) => 31500,
            _ => null
        };
    }
}
