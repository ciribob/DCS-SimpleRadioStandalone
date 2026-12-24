using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;

namespace SRS.Input.Linux;

/// <summary>The keyboard, the mouse and all joysticks. They work whatever program has the focus.</summary>
public sealed class LinuxInputBackend : IInputBackend
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public IReadOnlyList<IInputDevice> Open()
    {
        var devices = new List<IInputDevice>();
        if (X11Display.TryOpen() is { } display)
        {
            devices.Add(new X11Keyboard(display));
            devices.Add(new X11Mouse(display));
        }
        else
        {
            Logger.Warn("No X11 display: the keyboard and mouse can't be used for the radios");
        }

        foreach (var found in JoystickInfo.Find("/sys/class/input"))
            try
            {
                devices.Add(new Joystick(found, Path.Combine("/dev/input", found.File)));
                Logger.Info($"Added {found.File}: {found.Name} {found.Id}");
            }
            catch (IOException ex)
            {
                Logger.Warn(ex, $"Could not open {found.File}: {found.Name}");
            }

        return devices;
    }
}
