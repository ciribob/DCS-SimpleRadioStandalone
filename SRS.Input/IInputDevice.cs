using System;
using System.Collections.Generic;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Input;

/// <summary>A keyboard, mouse, joystick or anything else with buttons.</summary>
public interface IInputDevice : IDisposable
{
    /// <summary>Stays the same as long as the device exists. Profiles store it.</summary>
    Guid Id { get; }

    string Name { get; }

    /// <summary>What is down right now. An exception means that the device is gone.</summary>
    IReadOnlyList<Press> Read();

    /// <summary>Whether something can be bound to this button. The left mouse button is needed for the window.</summary>
    bool MayBind(int button)
    {
        return true;
    }
}

/// <param name="Button">The number of the button in profiles.</param>
/// <param name="Position">For a hat switch, where it points. Null for everything that is only up or down.</param>
public readonly record struct Press(int Button, int? Position = null);

/// <summary>Finds the devices of a system.</summary>
public interface IInputBackend
{
    /// <summary>Opens every device that can be used. Those that can't be opened are left out.</summary>
    IReadOnlyList<IInputDevice> Open();
}