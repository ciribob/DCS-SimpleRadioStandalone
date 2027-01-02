using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Server.Core;

/// <summary>Writes the client list to a file every 5 seconds, while the settings say so.</summary>
internal sealed class ClientListExporter
{
    private const string DefaultFile = "clients-list.json";
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ConcurrentDictionary<string, ServerClient> _clients;
    private readonly string _directory;
    private readonly ISettingsStore<ServerSettings> _settings;

    /// <param name="directory">Where relative paths start.</param>
    public ClientListExporter(ConcurrentDictionary<string, ServerClient> clients,
        ISettingsStore<ServerSettings> settings, string directory)
    {
        _clients = clients;
        _settings = settings;
        _directory = directory;
    }

    public void Start(CancellationToken stopped)
    {
        var path = FilePath();
        Task.Run(() => WriteFileAsync(path, stopped));
    }

    private string FilePath()
    {
        var path = _settings.Current.ClientExportFilePath;
        var fallback = Path.Combine(_directory, DefaultFile);
        if (string.IsNullOrWhiteSpace(path)) return fallback;

        // the setting may be a file:// address
        path = Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile
            ? uri.LocalPath
            : Path.Combine(_directory, path);
        path = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        var directory = Path.GetDirectoryName(path);
        if (directory == null || Directory.Exists(directory)) return path; // or a whole drive

        Logger.Warn($"Client export directory \"{directory}\" does not exist, trying to create it");
        try
        {
            Directory.CreateDirectory(directory);
            return path;
        }
        catch (Exception ex)
        {
            Logger.Error(ex,
                $"Failed to create client export directory \"{directory}\", falling back to default path");
            return fallback;
        }
    }

    private async Task WriteFileAsync(string path, CancellationToken stopped)
    {
        while (!stopped.IsCancellationRequested)
        {
            if (_settings.Current.ClientExportEnabled)
                try
                {
                    var data = new ClientListExport { Clients = _clients.Values.ToList<ClientData>(), ServerVersion = SRSVersion.Protocol };
                    await File.WriteAllTextAsync(path, data.Encode(), new UTF8Encoding(false, true));
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Unable to write the client list to {path}");
                }

            await Task.Delay(5000, stopped).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
