using System;
using System.Reflection;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common;

/// <summary>The versions SRS programs tell each other.</summary>
public static class SRSVersion
{
    /// <summary>The oldest version a client or server still talks to.</summary>
    public const string MinimumProtocol = "1.9.0.0";

    /// <summary>The version of SRS, whatever program uses it.</summary>
    /// <remarks>
    ///     A release gives all its libraries and programs the same version, so this library knows it. Other programs have a
    ///     version of their own, which would mean nothing to a server. Only builds without a version go by the program, and call
    ///     themselves the oldest version that still works if that has none either: they could not connect to each other.
    /// </remarks>
    public static string Current { get; private set; } =
        Released(typeof(SRSVersion).Assembly) ??
        Usable(Assembly.GetEntryAssembly());

    /// <summary>
    ///     For builds without a version, in a DLL loaded by a native program such as DCS: that has no program to go by.
    /// </summary>
    public static void SetHost(Assembly host)
    {
        if (Released(typeof(SRSVersion).Assembly) == null) Current = Usable(host);
    }

    private static string Usable(Assembly program)
    {
        var version = program?.GetName().Version;
        return version == null || version < Version.Parse(MinimumProtocol) ? MinimumProtocol : version.ToString();
    }

    private static string Released(Assembly assembly)
    {
        // what a build without a version gets
        var version = assembly.GetName().Version;
        return version == null || version == new Version(1, 0, 0, 0) ? null : version.ToString();
    }
}