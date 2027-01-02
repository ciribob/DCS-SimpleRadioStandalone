using System.Threading;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;

namespace SRS.Server.Core.TransmissionLogging;

/// <summary>
///     The file with who talked when. It has a configuration of its own, so that it doesn't change the program's log. All
///     servers of a program share it.
/// </summary>
internal static class TransmissionLogFile
{
    private static readonly Lock OpenLock = new();
    private static readonly LogFactory Factory = new();
    private static FileTarget? _file;

    /// <summary>Starts a new file the first time.</summary>
    /// <param name="archiveFiles">How many old ones to keep.</param>
    public static void Open(int archiveFiles)
    {
        lock (OpenLock)
        {
            if (_file != null)
            {
                _file.MaxArchiveFiles = archiveFiles;
                return;
            }

            _file = new FileTarget
            {
                FileName = "${date:format=yyyy-MM-dd}-transmissionlog.csv",
                ArchiveOldFileOnStartup = true,
                ArchiveFileName = "${basedir}/TransmissionLogArchive/transmissionlog.old.csv",
                MaxArchiveFiles = archiveFiles,
                ArchiveEvery = FileArchivePeriod.Day,
                Layout = "${longdate}, ${message}"
            };
            var config = new LoggingConfiguration(Factory);
            config.AddRuleForAllLevels(new AsyncTargetWrapper(_file, 5000, AsyncTargetWrapperOverflowAction.Discard));
            Factory.Configuration = config;
        }
    }

    /// <summary>Does nothing before it is opened.</summary>
    public static void Write(string line)
    {
        Factory.GetLogger("").Info(line);
    }

    public static void Flush()
    {
        Factory.Flush();
    }
}
