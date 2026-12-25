using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SRS.Input;
using SRS.Input.DirectInput;
using Device = SRS.Input.IInputDevice;
using Key = SharpDX.DirectInput.Key;

namespace SRS.Client.Avalonia;

/// <summary>
///     The keyboard as the windows of this program see it, for systems without DirectInput. So keys only work while one
///     of them has the focus. They have the same numbers as on Windows, so that the profiles of both can be used.
/// </summary>
public sealed class WindowKeys : IInputBackend, Device
{
    private static readonly Dictionary<PhysicalKey, int> Numbers = Enum.GetValues<PhysicalKey>().Distinct()
        .Select(key => (key, number: ToDirectInput(key) is { } known ? DirectInputKeys.NumberOf(known) : -1))
        .Where(pair => pair.number >= 0).ToDictionary(pair => pair.key, pair => pair.number);

    private readonly HashSet<PhysicalKey> _down = [];

    public WindowKeys()
    {
        const RoutingStrategies first = RoutingStrategies.Tunnel;
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, e) => Set(e.PhysicalKey, true), first, true);
        InputElement.KeyUpEvent.AddClassHandler<TopLevel>((_, e) => Set(e.PhysicalKey, false), first, true);
        // nobody says when a key comes up while another program has the focus
        WindowBase.IsActiveProperty.Changed.AddClassHandler<WindowBase>((window, _) =>
        {
            if (!window.IsActive) ReleaseAll();
        });
    }

    public IReadOnlyList<Device> Open()
    {
        return [this];
    }

    public Guid Id => DirectInputKeys.SystemKeyboard;
    public string Name => "Keyboard";

    public IReadOnlyList<Press> Read()
    {
        lock (_down)
        {
            return _down.Select(key => new Press(Numbers[key])).ToList();
        }
    }

    /// <summary>It goes on: a new scan closes the old devices, and this is both.</summary>
    public void Dispose()
    {
    }

    /// <summary>What profiles call this key. Null if Windows doesn't know it.</summary>
    public static int? NumberOf(PhysicalKey key)
    {
        return Numbers.TryGetValue(key, out var number) ? number : null;
    }

    private void Set(PhysicalKey key, bool down)
    {
        if (!Numbers.ContainsKey(key)) return;

        lock (_down)
        {
            if (down) _down.Add(key);
            else _down.Remove(key);
        }
    }

    private void ReleaseAll()
    {
        lock (_down)
        {
            _down.Clear();
        }
    }

    private static Key? ToDirectInput(PhysicalKey key)
    {
        var name = key.ToString();
        if (key is >= PhysicalKey.A and <= PhysicalKey.Z || name is ['F', >= '1' and <= '9', ..])
            return Enum.TryParse<Key>(name, out var same) ? same : null;
        if (name.StartsWith("Digit")) return Enum.Parse<Key>("D" + name[5..]);
        if (name is ['N', 'u', 'm', 'P', 'a', 'd', >= '0' and <= '9']) return Enum.Parse<Key>("NumberPad" + name[6..]);

        return key switch
        {
            PhysicalKey.Escape => Key.Escape,
            PhysicalKey.Minus => Key.Minus,
            PhysicalKey.Equal => Key.Equals,
            PhysicalKey.Backspace => Key.Back,
            PhysicalKey.Tab => Key.Tab,
            PhysicalKey.BracketLeft => Key.LeftBracket,
            PhysicalKey.BracketRight => Key.RightBracket,
            PhysicalKey.Enter => Key.Return,
            PhysicalKey.ControlLeft => Key.LeftControl,
            PhysicalKey.ControlRight => Key.RightControl,
            PhysicalKey.ShiftLeft => Key.LeftShift,
            PhysicalKey.ShiftRight => Key.RightShift,
            PhysicalKey.AltLeft => Key.LeftAlt,
            PhysicalKey.AltRight => Key.RightAlt,
            PhysicalKey.MetaLeft => Key.LeftWindowsKey,
            PhysicalKey.MetaRight => Key.RightWindowsKey,
            PhysicalKey.ContextMenu => Key.Applications,
            PhysicalKey.Semicolon => Key.Semicolon,
            PhysicalKey.Quote => Key.Apostrophe,
            PhysicalKey.Backquote => Key.Grave,
            PhysicalKey.Backslash => Key.Backslash,
            PhysicalKey.IntlBackslash => Key.Oem102,
            PhysicalKey.Comma => Key.Comma,
            PhysicalKey.Period => Key.Period,
            PhysicalKey.Slash => Key.Slash,
            PhysicalKey.Space => Key.Space,
            PhysicalKey.CapsLock => Key.Capital,
            PhysicalKey.NumLock => Key.NumberLock,
            PhysicalKey.ScrollLock => Key.ScrollLock,
            PhysicalKey.Pause => Key.Pause,
            PhysicalKey.PrintScreen => Key.PrintScreen,
            PhysicalKey.NumPadMultiply => Key.Multiply,
            PhysicalKey.NumPadDivide => Key.Divide,
            PhysicalKey.NumPadSubtract => Key.Subtract,
            PhysicalKey.NumPadAdd => Key.Add,
            PhysicalKey.NumPadDecimal => Key.Decimal,
            PhysicalKey.NumPadEnter => Key.NumberPadEnter,
            PhysicalKey.Home => Key.Home,
            PhysicalKey.End => Key.End,
            PhysicalKey.PageUp => Key.PageUp,
            PhysicalKey.PageDown => Key.PageDown,
            PhysicalKey.Insert => Key.Insert,
            PhysicalKey.Delete => Key.Delete,
            PhysicalKey.ArrowUp => Key.Up,
            PhysicalKey.ArrowDown => Key.Down,
            PhysicalKey.ArrowLeft => Key.Left,
            PhysicalKey.ArrowRight => Key.Right,
            _ => null
        };
    }
}
