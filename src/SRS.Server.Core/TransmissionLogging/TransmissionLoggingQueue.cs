using System.Collections.Concurrent;
using System.Threading;
using NLog;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Server.Core.TransmissionLogging;

internal class TransmissionLoggingQueue
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ISettingsStore<ServerSettings> _serverSettings;
    private bool _log;
    private bool _stop;

    public TransmissionLoggingQueue(ISettingsStore<ServerSettings> serverSettings)
    {
        _serverSettings = serverSettings;
        _stop = false;
    }

    private ConcurrentDictionary<ServerClient, TransmissionLog> _currentTransmissionLog { get; } = new();

    public void LogTransmission(ServerClient client)
    {
        if (!_stop)
            try
            {
                if (_log)
                    _currentTransmissionLog.AddOrUpdate(client,
                        new TransmissionLog(client.LastTransmissionReceived, client.TransmittingFrequency),
                        (k, v) => UpdateTransmission(client, v));
            }
            catch
            {
            }
    }

    private TransmissionLog UpdateTransmission(ServerClient client, TransmissionLog log)
    {
        log.TransmissionEnd = client.LastTransmissionReceived;
        return log;
    }

    public void Start()
    {
        new Thread(LogCompleteTransmissions).Start();
    }

    public void Stop()
    {
        _stop = true;
        TransmissionLogFile.Flush();
    }

    /// <summary>To the program's log too.</summary>
    private static void Write(string line)
    {
        Logger.Info(line);
        TransmissionLogFile.Write(line);
    }

    private void LogCompleteTransmissions()
    {
        while (!_stop)
        {
            Thread.Sleep(500);
            var settings = _serverSettings.Current;
            if (settings.TransmissionLogEnabled) TransmissionLogFile.Open(settings.TransmissionLogRetention);
            if (_log != settings.TransmissionLogEnabled)
            {
                _log = settings.TransmissionLogEnabled;
                Write($"EVENT, TRANSMISSION LOGGING {(_log ? "ENABLED" : "DISABLED")}");
            }

            if (_log && !_currentTransmissionLog.IsEmpty)
                foreach (var LoggedTransmission in _currentTransmissionLog)
                    if (LoggedTransmission.Value.IsComplete())
                        if (_currentTransmissionLog.TryRemove(LoggedTransmission.Key, out var completedLog))
                            Write(
                                $"TRANSMISSION, {LoggedTransmission.Key.ClientGuid}, {LoggedTransmission.Key.Name}, " +
                                $"{LoggedTransmission.Key.Coalition}, {LoggedTransmission.Value.TransmissionFrequency}. " +
                                $"{completedLog.TransmissionStart}, {completedLog.TransmissionEnd}, {LoggedTransmission.Key.VoipPort}");
        }
    }
}