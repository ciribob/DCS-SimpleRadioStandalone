using System;
using System.Runtime.InteropServices;

namespace SRS.Input.Linux;

/// <summary>
///     Our own connection to X11, which knows what is held down whatever program has the focus. On a Wayland desktop only
///     while a program that uses X11 has it, such as SRS or a game that runs in Wine.
/// </summary>
internal sealed unsafe partial class X11Display
{
    private const int MainPointer = 2; // it has the buttons of all mice
    private readonly bool _hasAllButtons;
    private readonly nint _display;
    private readonly nint _root;

    // never closed: the program needs it for as long as it runs. Only read with the lock of InputDevices
    private X11Display(nint display)
    {
        _display = display;
        _root = XDefaultRootWindow(display);
        int major = 2, minor = 0;
        _hasAllButtons = XQueryExtension(display, "XInputExtension", out _, out _, out _) != 0 &&
                         XIQueryVersion(display, ref major, ref minor) == 0;
    }

    private static X11Display? Opened { get; set; }

    /// <summary>Null without one.</summary>
    public static X11Display? TryOpen()
    {
        if (Opened != null) return Opened;

        try
        {
            var display = XOpenDisplay(null);
            return display == 0 ? null : Opened = new X11Display(display);
        }
        catch (DllNotFoundException)
        {
            return null;
        }
    }

    /// <summary>A bit for each key code.</summary>
    public void ReadKeys(Span<byte> keys)
    {
        fixed (byte* first = keys)
        {
            XQueryKeymap(_display, first);
        }
    }

    /// <summary>A bit for each button. Button 1 is the left one, 2 the middle and 3 the right.</summary>
    public uint ReadButtons()
    {
        if (!_hasAllButtons) return 0;

        ButtonState buttons = default;
        Modifiers modifiers, group;
        XIQueryPointer(_display, MainPointer, _root, out _, out _, out _, out _, out _, out _, &buttons, &modifiers, &group);
        if (buttons.Mask == null) return 0;

        uint down = 0;
        for (var i = 0; i < Math.Min(buttons.Length, 4); i++) down |= (uint)buttons.Mask[i] << (8 * i);
        XFree(buttons.Mask);
        return down;
    }

    [LibraryImport("libX11.so.6", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XOpenDisplay(string? name);

    [LibraryImport("libX11.so.6")]
    private static partial nint XDefaultRootWindow(nint display);

    [LibraryImport("libX11.so.6", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int XQueryExtension(nint display, string name, out int opcode, out int firstEvent, out int firstError);

    [LibraryImport("libX11.so.6")]
    private static partial int XQueryKeymap(nint display, byte* keys);

    [LibraryImport("libX11.so.6")]
    private static partial int XFree(void* data);

    [LibraryImport("libXi.so.6")]
    private static partial int XIQueryVersion(nint display, ref int major, ref int minor);

    [LibraryImport("libXi.so.6")]
    private static partial int XIQueryPointer(nint display, int device, nint window, out nint root, out nint child,
        out double rootX, out double rootY, out double x, out double y, ButtonState* buttons, Modifiers* modifiers,
        Modifiers* group);

    [StructLayout(LayoutKind.Sequential)]
    private struct ButtonState
    {
        public int Length;
        public byte* Mask;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Modifiers
    {
        public int Base, Latched, Locked, Effective;
    }
}
