using NuGet.Versioning;
using System;
using System.Reflection;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

/// <summary>
/// Resolves the two versions an SRS process has: the full display version (including any SemVer
/// prerelease suffix such as 2.6.0-rc.1) and the four-part numeric version sent over the network.
/// </summary>
public static class AppVersion
{
    public const string Fallback = "0.0.0.0";

    /// <summary>
    /// Full version for UI and logs, including any SemVer prerelease suffix and build metadata
    /// (local builds may append a +commit hash; publish.ps1 disables that for release builds).
    /// </summary>
    public static string FullVersion(Assembly assembly)
    {
        var informational = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational;

        return assembly?.GetName().Version?.ToString() ?? Fallback;
    }

    /// <summary>
    /// Four-part numeric version sent over the wire. Must stay parseable by <see cref="System.Version"/>
    /// because older peers call Version.Parse on it, so a prerelease suffix must never be included.
    /// Three-part release versions are padded with a fixed fourth component (e.g. 2.6.0 -> 2.6.0.0).
    /// </summary>
    public static string WireProtocolVersion(Assembly assembly)
    {
        return FormatWireProtocolVersion(assembly?.GetName().Version);
    }

    internal static string FormatWireProtocolVersion(Version version)
    {
        if (version == null)
            return Fallback;

        var build = Math.Max(version.Build, 0);
        var revision = Math.Max(version.Revision, 0);
        return $"{version.Major}.{version.Minor}.{build}.{revision}";
    }

    /// <summary>
    /// Parses a release tag such as 2.6.0, 2.6.0-rc.1 or v1.0.0.0 using SemVer 2.0 precedence.
    /// New releases use standard three-part SemVer; legacy four-part tags are still accepted.
    /// </summary>
    public static NuGetVersion ParseTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        var trimmed = tag.Trim();
        if (trimmed.Length > 1 && (trimmed[0] == 'v' || trimmed[0] == 'V') && char.IsDigit(trimmed[1]))
            trimmed = trimmed.Substring(1);

        return NuGetVersion.TryParse(trimmed, out var version) ? version : null;
    }

    /// <summary>Parses a version string (tag, informational version, or product version).</summary>
    public static NuGetVersion ParseVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return null;

        return NuGetVersion.TryParse(version.Trim(), out var parsed) ? parsed : null;
    }

    /// <summary>
    /// Parses the version of an installed executable. ProductVersion carries the full version
    /// (with prerelease suffix); FileVersion is numeric and only used as a fallback.
    /// </summary>
    public static NuGetVersion ParseInstalledVersion(string productVersion, string fileVersion)
    {
        return ParseVersion(productVersion) ?? ParseVersion(fileVersion);
    }
}
