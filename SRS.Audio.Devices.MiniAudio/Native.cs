using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

/// <summary>native/srs_miniaudio.c. Only plain types, so that nothing is converted on the way.</summary>
internal static unsafe partial class Native
{
    private const string Library = "srs_miniaudio";

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial byte* srs_audio_error(int result);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int srs_audio_create(out IntPtr context);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int srs_audio_list(IntPtr context, int microphones,
        delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, void> found, IntPtr user);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int srs_audio_open(IntPtr context, int microphone, string id, uint rate, uint channels,
        uint period, uint periods, delegate* unmanaged[Cdecl]<IntPtr, void*, uint, void> data,
        delegate* unmanaged[Cdecl]<IntPtr, void> stopped, IntPtr user, out IntPtr stream);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int srs_audio_start(IntPtr stream);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void srs_audio_close(IntPtr stream);

    public static void Check(int result, string what)
    {
        if (result != 0)
            throw new InvalidOperationException(
                $"{what}: {Marshal.PtrToStringUTF8((IntPtr)srs_audio_error(result))} ({result})");
    }
}