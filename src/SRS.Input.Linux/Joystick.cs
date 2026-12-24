using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace SRS.Input.Linux;

/// <summary>A joystick, throttle, set of pedals or gamepad.</summary>
internal sealed partial class Joystick : IInputDevice
{
    private const int ReadOnly = 0;
    private const int NonBlocking = 0x800;
    private const int CloseOnExec = 0x80000;
    private const int NothingNew = 11; // EAGAIN
    private const int Interrupted = 4; // EINTR

    private readonly byte[] _changes = new byte[64 * JoystickState.EventSize];
    private readonly JoystickState _state;
    private int _file;

    public Joystick(JoystickInfo info, string path)
    {
        Id = info.Id;
        Name = info.Name;
        _state = new JoystickState(info.Axes);
        _file = open(path, ReadOnly | NonBlocking | CloseOnExec);
        if (_file < 0) throw Problem();
    }

    public Guid Id { get; }
    public string Name { get; }

    public IReadOnlyList<Press> Read()
    {
        ObjectDisposedException.ThrowIf(_file < 0, this);
        while (true)
        {
            var length = (int)read(_file, _changes, _changes.Length);
            if (length < 0 && Marshal.GetLastPInvokeError() is not (NothingNew or Interrupted)) throw Problem();

            for (var i = 0; i + JoystickState.EventSize <= length; i += JoystickState.EventSize)
                _state.Apply(_changes.AsSpan(i, JoystickState.EventSize));
            if (length < _changes.Length) return _state.Presses();
        }
    }

    public void Dispose()
    {
        if (_file >= 0) close(_file);
        _file = -1;
    }

    private static IOException Problem()
    {
        return new IOException(Marshal.GetLastPInvokeErrorMessage());
    }

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int open(string path, int flags);

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint read(int file, [Out] byte[] buffer, nint length);

    [LibraryImport("libc")]
    private static partial int close(int file);
}
