using System;
using System.Collections.Generic;
using SharpDX.DirectInput;
using SharpDX.XInput;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Input;

internal abstract class DirectInputDevice(Device device) : IInputDevice
{
    public Guid Id { get; } = device.Information.InstanceGuid;
    public string Name { get; } = device.Information.ProductName.Trim().Replace("\0", "");

    public abstract IReadOnlyList<Press> Read();

    public virtual bool MayBind(int button)
    {
        return true;
    }

    public void Dispose()
    {
        try
        {
            device.Unacquire();
        }
        finally
        {
            device.Dispose();
        }
    }

    protected static List<Press> Down(bool[] buttons)
    {
        var down = new List<Press>();
        for (var i = 0; i < buttons.Length; i++)
            if (buttons[i])
                down.Add(new Press(i));
        return down;
    }
}

internal sealed class JoystickDevice(Joystick joystick) : DirectInputDevice(joystick)
{
    public const int FirstHat = 128;

    public override IReadOnlyList<Press> Read()
    {
        var state = joystick.GetCurrentState();
        var down = Down(state.Buttons);
        for (var i = 0; i < state.PointOfViewControllers.Length; i++)
            if (state.PointOfViewControllers[i] is var position and not -1)
                down.Add(new Press(FirstHat + i, position));
        return down;
    }
}

internal sealed class KeyboardDevice(Keyboard keyboard) : DirectInputDevice(keyboard)
{
    public override IReadOnlyList<Press> Read()
    {
        var down = new List<Press>();
        foreach (var key in keyboard.GetCurrentState().PressedKeys)
            if (DirectInputKeys.NumberOf(key) is var number and >= 0)
                down.Add(new Press(number));
        return down;
    }
}

internal sealed class MouseDevice(Mouse mouse) : DirectInputDevice(mouse)
{
    public override IReadOnlyList<Press> Read()
    {
        return Down(mouse.GetCurrentState().Buttons);
    }

    public override bool MayBind(int button)
    {
        return button != 0;
    }
}

/// <summary>The first Xbox controller, whether it is there or not.</summary>
internal sealed class XboxController : IInputDevice
{
    private static readonly GamepadButtonFlags[] Buttons = Enum.GetValues<GamepadButtonFlags>();
    private readonly Controller _controller = new(UserIndex.One);

    // made up, but profiles have it
    public Guid Id { get; } = new("bb78c26f-9bfd-41c1-81f0-2f1258d25075");
    public string Name => "XInputController";

    public IReadOnlyList<Press> Read()
    {
        var down = new List<Press>();
        if (!_controller.GetState(out var state)) return down;

        foreach (var button in Buttons)
            if (button != GamepadButtonFlags.None && state.Gamepad.Buttons.HasFlag(button))
                down.Add(new Press((int)button));
        return down;
    }

    public void Dispose()
    {
    }
}