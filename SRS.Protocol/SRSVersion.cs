using System.Reflection;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common;

/// <summary>The versions SRS programs tell each other.</summary>
public static class SRSVersion
{
    /// <summary>The oldest version a client or server still talks to.</summary>
    public const string MinimumProtocol = "1.9.0.0";

    /// <summary>The version of the running program.</summary>
    /// <remarks>
    ///     A DLL loaded by a native program, such as DCS, has no entry assembly and must call <see cref="SetHost" />
    ///     before connecting.
    /// </remarks>
    public static string Current { get; private set; } =
        Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0.0.0.0";

    /// <summary>Reports the version of this assembly instead.</summary>
    public static void SetHost(Assembly host)
    {
        Current = host.GetName().Version?.ToString() ?? Current;
    }
}
