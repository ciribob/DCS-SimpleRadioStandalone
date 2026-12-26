using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///     What the updater and the installer are told on the command line. Both have this file: the updater of one release
///     starts the installer of the next.
/// </summary>
/// <param name="IsUpdate">Started by the updater.</param>
/// <param name="IsServer">Unattended, for a server: no questions, no messages, and no scripts for DCS.</param>
/// <param name="Path">Where SRS is, for a server. Empty if it isn't given.</param>
/// <param name="Restart">Start a server afterwards even if none ran.</param>
internal sealed record UpdateOptions(bool IsUpdate, bool IsServer, string Path, bool Restart)
{
    private const string PathOption = "-path=";

    public static UpdateOptions Parse(IEnumerable<string> arguments)
    {
        var all = arguments.Select(argument => argument.Trim()).ToList();
        // -path="C:\srs\" ends in a quote, because Windows takes \" as one
        var path = all.FirstOrDefault(argument => argument.StartsWith(PathOption, StringComparison.Ordinal))?[PathOption.Length..]
            .Split('"')[0] ?? "";
        return new UpdateOptions(all.Contains("-autoupdate"), all.Contains("-server"), path, all.Contains("-restart"));
    }

    /// <summary>For the installer.</summary>
    public IEnumerable<string> ToArguments()
    {
        yield return "-autoupdate";
        if (!IsServer) yield break;

        yield return "-server";
        yield return PathOption + Path;
        if (Restart) yield return "-restart";
    }
}
