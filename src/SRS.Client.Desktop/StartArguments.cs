using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NLog;

namespace SRS.Client.Desktop;

/// <summary>What the client was started with.</summary>
/// <param name="SettingsFolder">"-cfg=folder" keeps the settings elsewhere than in the current directory, which is "".</param>
/// <param name="Host">"-host=address" connects to this server.</param>
/// <param name="AllowMultiple">"-allowMultiple" lets it start beside another one.</param>
/// <param name="Language">"-lang:zh" instead of the language of the system.</param>
public sealed record StartArguments(string SettingsFolder, string? Host, bool AllowMultiple, string? Language)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <param name="args">Without the program.</param>
    public static StartArguments Parse(IReadOnlyList<string> args)
    {
        var folder = args.LastOrDefault(arg => arg.Trim().StartsWith("-cfg=", StringComparison.Ordinal))?.Trim()[5..].Trim() ?? "";
        return new StartArguments(
            // "D:" alone would be the current folder of that drive
            folder.EndsWith(':') ? folder + Path.DirectorySeparatorChar : folder,
            args.FirstOrDefault(arg => arg.StartsWith("-host=", StringComparison.Ordinal))?[6..],
            args.Any(arg => arg.Contains(Administrator.AllowMultiple)),
            args.FirstOrDefault(arg => arg.StartsWith("-lang:", StringComparison.Ordinal))?[6..]);
    }

    /// <summary>For this thread, so call it on that of the windows before there are any.</summary>
    public void UseLanguage()
    {
        if (string.IsNullOrEmpty(Language)) return;

        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(Language);
            Logger.Info($"Language from the command line: {Language}");
        }
        catch (CultureNotFoundException ex)
        {
            Logger.Error(ex.Message);
        }
    }
}
