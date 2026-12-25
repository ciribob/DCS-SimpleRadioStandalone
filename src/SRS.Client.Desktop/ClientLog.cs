using System;
using System.Collections.Generic;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using SRS.Protocol;

namespace SRS.Client.Desktop;

public static class ClientLog
{
    /// <summary>
    ///     Writes to a file in the current directory. An NLog.config beside the program goes before it. That of the WPF
    ///     client says the same as this, so change both.
    /// </summary>
    /// <param name="name">Without an extension.</param>
    public static void Start(string name, IReadOnlyList<string> args)
    {
        if (LogManager.Configuration == null)
        {
            var file = new FileTarget
            {
                FileName = name + ".txt",
                ArchiveFileName = name + ".old.txt",
                MaxArchiveFiles = 1,
                ArchiveAboveSize = 104857600,
                Layout = "${longdate} | ${logger} | ${message} ${exception:format=toString,Data:maxInnerExceptionLevel=1}"
            };
            var config = new LoggingConfiguration();
            config.LoggingRules.Add(new LoggingRule("*", LogLevel.Info,
                new AsyncTargetWrapper(file, 5000, AsyncTargetWrapperOverflowAction.Discard)));
            LogManager.Configuration = config;
        }

        LogManager.GetCurrentClassLogger().Info($"SRS Client {SRSVersion.Current}, arguments: {string.Join(' ', args)}");
    }
}
