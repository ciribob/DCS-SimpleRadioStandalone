using System;
using System.Reflection;

namespace SRS.Protocol;

/// <summary>The versions SRS programs show, and tell each other.</summary>
public static class SRSVersion
{
    /// <summary>The oldest version a client or server still talks to.</summary>
    public const string MinimumProtocol = "1.9.0.0";

    static SRSVersion()
    {
        TakeFrom(Assembly.GetEntryAssembly());
    }

    /// <summary>The version for people, such as 2.6.0-rc.1.</summary>
    public static string Full { get; private set; } = MinimumProtocol;

    /// <summary>
    ///     The version for other SRS programs, always four numbers, such as 2.6.0.0. Older ones can't read anything else.
    /// </summary>
    public static string Protocol { get; private set; } = MinimumProtocol;

    /// <summary>
    ///     For builds without a version, in a DLL loaded by a native program such as DCS: that has no program to go by.
    /// </summary>
    public static void SetHost(Assembly host)
    {
        TakeFrom(host);
    }

    /// <remarks>
    ///     A release gives all its libraries and programs the same version, so this library knows it. Other programs have a
    ///     version of their own, which would mean nothing to a server. Only builds without a version go by the program, and call
    ///     themselves the oldest version that still works if that has none either: they could not connect to each other.
    /// </remarks>
    private static void TakeFrom(Assembly? program)
    {
        var source = typeof(SRSVersion).Assembly;
        // what a build without a version gets
        if (source.GetName().Version is null or { Major: 1, Minor: 0, Build: 0, Revision: 0 }) source = program;

        var version = source?.GetName().Version;
        if (version == null || version < Version.Parse(MinimumProtocol))
        {
            Full = Protocol = MinimumProtocol;
            return;
        }

        Protocol = FourNumbers(version);
        var full = source!.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        Full = string.IsNullOrWhiteSpace(full) ? Protocol : full;
    }

    internal static string FourNumbers(Version version)
    {
        return $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}.{Math.Max(version.Revision, 0)}";
    }
}
