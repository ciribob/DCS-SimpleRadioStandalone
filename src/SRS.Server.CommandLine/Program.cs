using System.Runtime;
using System.Threading.Channels;
using CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using SRS.Protocol;
using SRS.Server.Core;
using SRS.Settings;
using SRS.Updates;

namespace SRS.Server.CommandLine;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        var exitCode = 0;
        var parser = Parser.Default.ParseArguments<Options>(args);
        await parser.WithParsedAsync(async options => exitCode = await RunAsync(options));
        return exitCode;
    }

    private static async Task<int> RunAsync(Options options)
    {
        // first: the settings report lines they can't use
        SetupLogging();
        Console.WriteLine($"DCS-SRS Server Commandline {SRSVersion.Full}");

        using var settings = new ServerSettingsStore(string.IsNullOrWhiteSpace(options.ConfigFile)
            ? ServerSettingsStore.DefaultFileName
            : options.ConfigFile.Trim());

        _ = UpdaterChecker.CheckForUpdateAsync(settings.Current.CheckForBetaUpdates).ContinueWith(task =>
        {
            if (task.Result.UpdateAvailable)
                Console.WriteLine($"Update Available! Version {task.Result.Version} ({task.Result.Branch}) @ {task.Result.Url}");
        });

        Console.WriteLine($"Settings From Command Line: \n{options}");

        SentrySdk.Init("https://0935ffeb7f9c46e28a420775a7f598f4@o414743.ingest.sentry.io/5315043");

        settings.Update(options.ApplyTo);

        Console.WriteLine("Final Settings:");
        foreach (var setting in settings.Describe()) Console.WriteLine(setting);

        // stops on Ctrl+C and SIGTERM
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Services.AddSRSServer(settings);
        using var host = builder.Build();

        if (options.ConsoleLogs)
        {
            // on a thread of its own: selecting text in the window stops all writing to it, and must not stop the server
            var connections = Channel.CreateUnbounded<ConnectionEvent>();
            host.Services.GetRequiredService<SRSServer>().ConnectionChanged += connection => connections.Writer.TryWrite(connection);
            _ = Task.Run(async () =>
            {
                await foreach (var connection in connections.Reader.ReadAllAsync()) PrintConnection(connection);
            });
        }

        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping
            .Register(() => Console.WriteLine("Shutting down gracefully..."));

        try
        {
            await host.StartAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Unable to start the SRS Server on port {settings.Current.Port}: {ex.Message}");
            LogManager.Shutdown();
            return 1;
        }

        Console.WriteLine("Waiting for shutdown SIGTERM");
        await host.WaitForShutdownAsync();
        Console.WriteLine("Shutdown complete");
        return 0;
    }

    private static void PrintConnection(ConnectionEvent connection)
    {
        Console.WriteLine(connection.Connected
            ? $"SRS Client Connected: {connection.Address}"
            : $"SRS Client Disconnected: {connection.Address} - {connection.ClientGuid}");
    }

    private static void SetupLogging()
    {
        // If there is a configuration file then this will already be set
        if (LogManager.Configuration != null) return;

        var config = new LoggingConfiguration();
        var fileTarget = new FileTarget
        {
            FileName = "serverlog.txt",
            ArchiveFileName = "serverlog.old.txt",
            MaxArchiveFiles = 1,
            ArchiveAboveSize = 104857600,
            Layout =
                @"${longdate} | ${logger} | ${message} ${exception:format=toString,Data:maxInnerExceptionLevel=1}"
        };

        var wrapper = new AsyncTargetWrapper(fileTarget, 5000, AsyncTargetWrapperOverflowAction.Discard);
        config.AddTarget("asyncFileTarget", wrapper);
        config.LoggingRules.Add(new LoggingRule("*", LogLevel.Info, wrapper));

        LogManager.Configuration = config;
    }
}

public class Options
{
    /// <summary>
    ///     The settings with everything given on the command line changed. As in every release so far, they're then
    ///     saved to server.cfg too.
    /// </summary>
    public ServerSettings ApplyTo(ServerSettings s)
    {
        return s with
        {
            Port = Port ?? s.Port,
            BindAddress = Text(ServerBindIP, s.BindAddress),
            CoalitionAudioSecurity = CoalitionSecurity ?? s.CoalitionAudioSecurity,
            SpectatorsAudioDisabled = SpectatorAudioDisabled ?? s.SpectatorsAudioDisabled,
            ClientExportEnabled = ClientExportEnabled ?? s.ClientExportEnabled,
            ClientExportFilePath = Text(ClientExportPath, s.ClientExportFilePath),
            LineOfSightEnabled = LineOfSight ?? s.LineOfSightEnabled,
            DistanceLimitEnabled = DistanceLimit ?? s.DistanceLimitEnabled,
            RealisticRadioTx = RealRadioTX ?? s.RealisticRadioTx,
            RealisticRadioRxInterference = RealRadioRX ?? s.RealisticRadioRxInterference,
            RadioExpansion = RadioExpansion ?? s.RadioExpansion,
            ExternalAWACSMode = EnableEAM ?? s.ExternalAWACSMode,
            // spaces around a password count
            ExternalAWACSRedPassword =
                string.IsNullOrWhiteSpace(EAMRedPassword) ? s.ExternalAWACSRedPassword : EAMRedPassword,
            ExternalAWACSBluePassword =
                string.IsNullOrWhiteSpace(EAMBluePassword) ? s.ExternalAWACSBluePassword : EAMBluePassword,
            CoalitionFromPasswordOnly = EAMCoalitionFromPasswordOnly ?? s.CoalitionFromPasswordOnly,
            GatewaysAllowed = AllowGateways ?? s.GatewaysAllowed,
            GatewayAddresses = Text(GatewayAllowedIPs, s.GatewayAddresses),
            CheckForBetaUpdates = CheckBETAUpdates ?? s.CheckForBetaUpdates,
            RadioEncryptionAllowed = AllowRadioEncryption ?? s.RadioEncryptionAllowed,
            StrictRadioEncryption = StrictRadioEncryption ?? s.StrictRadioEncryption,
            ShowTunedCount = ShowTunedCount ?? s.ShowTunedCount,
            ShowTransmitterName = ShowTransmitterName ?? s.ShowTransmitterName,
            LotATCExportEnabled = LOTATCExport ?? s.LotATCExportEnabled,
            LotATCExportPort = LotATCExportPort ?? s.LotATCExportPort,
            LotATCExportAddress = Text(LotATCExportIP, s.LotATCExportAddress),
            TestFrequencies = Text(TestFrequencies, s.TestFrequencies),
            GlobalLobbyFrequencies = Text(GlobalFrequencies, s.GlobalLobbyFrequencies),
            RetransmissionNodeLimit = RetransmissionNodeLimit ?? s.RetransmissionNodeLimit,
            TransmissionLogEnabled = TransmissionLogEnabled ?? s.TransmissionLogEnabled,
            RadioEffectOverride = RadioEffectOverride ?? s.RadioEffectOverride,
            PresetsEnabled = ServerPresetChannelsEnabled ?? s.PresetsEnabled,
            ExternalAWACSRadioPresetEnabled = ServerEAMRadioPresetEnabled ?? s.ExternalAWACSRadioPresetEnabled,
            InstructorModeAllowed = AllowInstructorMode ?? s.InstructorModeAllowed,
            HttpServerEnabled = HttpServerEnabled ?? s.HttpServerEnabled,
            HttpServerPort = HttpServerPort ?? s.HttpServerPort,
            HttpServerAddress = Text(HttpServerAddress, s.HttpServerAddress)
        };

        static string Text(string option, string current)
        {
            return string.IsNullOrWhiteSpace(option) ? current : option.Trim();
        }
    }

    private string _configFile;

    [Option("consoleLogs",
        HelpText = "Show basic console logs. Default is true",
        Default = true,
        Required = false)]
    public bool ConsoleLogs { get; set; }

    [Option('p', "port",
        HelpText = "Port - 5002 is the default",
        Required = false)]
    public int? Port { get; set; }

    [Option("coalitionSecurity",
        HelpText = "Stops radio transmissions between coalitions. Default is false.",
        Required = false)]
    public bool? CoalitionSecurity { get; set; }

    [Option("spectatorAudioDisabled",
        HelpText = "Stops spectators from talking. Default is false.",
        Required = false)]
    public bool? SpectatorAudioDisabled { get; set; }

    [Option("clientExportEnabled",
        HelpText = "Exports the current clients every second to a .json file. Default is false.",
        Required = false)]
    public bool? ClientExportEnabled { get; set; }

    [Option("lineOfSight",
        HelpText = "Terrain blocks radio transmissions. Default is false",
        Required = false)]
    public bool? LineOfSight { get; set; }

    [Option("distanceLimit",
        HelpText = "Limits the range of radio transmissions. Default is false",
        Required = false)]
    public bool? DistanceLimit { get; set; }

    [Option("realRadioTx",
        HelpText =
            "Forces radios to be half duplex (can only send or receive - not both at the same time. Default is false",
        Required = false)]
    public bool? RealRadioTX { get; set; }

    [Option("realRadioRx",
        HelpText = "Enables receiving radio interference from other transmissions. Default is false",
        Required = false)]
    public bool? RealRadioRX { get; set; }

    [Option("radioExpansion",
        HelpText = "Enables Expansion (virtual) radios for aircraft which have few to improve comms. Default is false",
        Required = false)]
    public bool? RadioExpansion { get; set; }

    [Option("enableEAM",
        HelpText =
            "Enables External AWACS Mode - allows clients to connect without DCS running once they input the correct password. Default is false",
        Required = false)]
    public bool? EnableEAM { get; set; }

    [Option("eamBluePassword",
        HelpText = "Sets the password for the Blue coalition for EAM",
        Required = false)]
    public string EAMBluePassword { get; set; }

    [Option("eamRedPassword",
        HelpText = "Sets the password for the Red coalition for EAM",
        Required = false)]
    public string EAMRedPassword { get; set; }

    [Option("clientExportPath",
        HelpText = "Sets a custom client export path. Default is the current directory. It must be the full path!",
        Required = false)]
    public string ClientExportPath { get; set; }

    [Option("betaUpdates",
        HelpText = "Checks and notifies for BETA updates. Default is false",
        Required = false)]
    public bool? CheckBETAUpdates { get; set; }

    [Option("allowRadioEncryption",
        HelpText = "Enables the ability for players to encrypt radio comms. Default is true",
        Required = false)]
    public bool? AllowRadioEncryption { get; set; }

    [Option("testFrequencies",
        HelpText = "Enables frequencies to playback transmissions to test radios",
        Required = false)]
    public string TestFrequencies { get; set; }

    [Option("showTunedCount",
        HelpText =
            "Enables the ability for players to see how many people are tuned to that frequency. Default is true",
        Required = false)]
    public bool? ShowTunedCount { get; set; }

    [Option("globalLobbyFrequencies",
        HelpText =
            "Enables frequencies to that all players can always communicate on - even if coalition security is enabled as a lobby.",
        Required = false)]
    public string GlobalFrequencies { get; set; }

    [Option("showTransmitterName",
        HelpText = "Enables the ability for players to see who's transmitting. Default is false",
        Required = false)]
    public bool? ShowTransmitterName { get; set; }

    [Option("lotATCExport",
        HelpText = "Enables the export of Transponder data to LOTATC. Default is false.",
        Required = false)]
    public bool? LOTATCExport { get; set; }

    [Option("lotATCExportPort",
        HelpText = "Sets the port to set the Transponder data to on LotATC",
        Required = false)]
    public int? LotATCExportPort { get; set; }

    [Option("lotATCExportIP",
        HelpText = "Sets the IP to set the Transponder data to on LotATC",
        Required = false)]
    public string LotATCExportIP { get; set; }

    [Option("retransmitNodeLimit",
        HelpText =
            "Sets the maximum number of nodes that a transmission can pass through. Default 0 disables retransmission",
        Required = false)]
    public int? RetransmissionNodeLimit { get; set; }

    [Option("strictRadioEncryption",
        HelpText =
            "If enabled and radio encryption is on, players can only hear encrypted radio transmissions. Default is false.",
        Required = false)]
    public bool? StrictRadioEncryption { get; set; }

    [Option("transmissionLogEnabled",
        HelpText = "Log all transmissions to a CSV. Default is false.",
        Required = false)]
    public bool? TransmissionLogEnabled { get; set; }

    [Option("httpServerEnabled",
        HelpText = "Enables the HTTP Server. Default is false.",
        Required = false)]
    public bool? HttpServerEnabled { get; set; }

    [Option("httpServerPort",
        HelpText = "Sets the HTTP Server Port if Enabled. Default is 8080.",
        Required = false)]
    public int? HttpServerPort { get; set; }

    [Option("httpServerAddress",
       HelpText = "Sets the HTTP Server Address if Enabled. Default is localhost.",
       Required = false)]
    public string HttpServerAddress { get; set; }

    [Option("radioEffectOverride",
        HelpText = "Disables Radio Effects on the global frequency (for Music etc). Default is false",
        Required = false)]
    public bool? RadioEffectOverride { get; set; }

    [Option("serverBindIP",
        HelpText = "Server Bind IP. Default is 0.0.0.0. Dont change unless you know what you're doing!",
        Required = false)]
    public string ServerBindIP { get; set; }

    [Option('c', "cfg", Required = false,
        HelpText =
            "Configuration file path. Must be the full path to the config file. i.e -cfg=C:\\some-path\\server.cfg")]
    public string ConfigFile
    {
        get => _configFile;
        set
        {
            //tidy up if the value is  fg=xxxxx as it strips -c of the -cfg with a single -
            _configFile = value;

            if (_configFile != null)
            {
                _configFile = _configFile.Trim();
                if (_configFile.StartsWith("fg=")) _configFile = _configFile.Replace("fg=", "");
            }
        }
    }

    [Option("serverPresetChannelsEnabled",
        HelpText =
            "Enables Server Channel Presets to be used by clients - put the *.txt files in a folder called Presets alongside your server.cfg file",
        Required = false)]
    public bool? ServerPresetChannelsEnabled { get; set; }
    
    [Option("serverEAMRadioPresetEnabled",
        HelpText =
            $"Enables Server EAM Presets to be used by clients - put the awacs-radios-custom.json file in a folder called Presets alongside your server.cfg file",
        Required = false)]
    public bool? ServerEAMRadioPresetEnabled { get; set; }
    
     
    [Option("allowInstructorMode",
        HelpText =
            $"Allows anyone in EAM to be able to use the instructor mode and tune to an aircraft intercom. Default is false.",
        Required = false)]
    public bool? AllowInstructorMode { get; set; }

    [Option("allowGateways",
        HelpText =
            "Allows gateways from any address. They hear every side. Those on this computer and in gatewayAllowedIPs always work. Default is false.",
        Required = false)]
    public bool? AllowGateways { get; set; }

    [Option("gatewayAllowedIPs",
        HelpText =
            "IP addresses and ranges gateways may connect from, such as 10.0.0.5,192.168.1.0/24,10.0.0.10-10.0.0.20",
        Required = false)]
    public string GatewayAllowedIPs { get; set; }

    [Option("eamCoalitionFromPasswordOnly",
        HelpText =
            "With External AWACS Mode on, everybody is on the side of the password they gave, and on none without one. Not for servers with DCS players. Default is false.",
        Required = false)]
    public bool? EAMCoalitionFromPasswordOnly { get; set; }

    public override string ToString()
    {
        return
            $"{nameof(ConfigFile)}: {ConfigFile}, \n" +
            $"{nameof(ConsoleLogs)}: {ConsoleLogs}, \n" +
            $"{nameof(Port)}: {Port}, \n" +
            $"{nameof(CoalitionSecurity)}: {CoalitionSecurity}, \n" +
            $"{nameof(SpectatorAudioDisabled)}: {SpectatorAudioDisabled}, \n" +
            $"{nameof(ClientExportEnabled)}: {ClientExportEnabled}, \n" +
            $"{nameof(LineOfSight)}: {LineOfSight}, \n" +
            $"{nameof(DistanceLimit)}: {DistanceLimit}, \n" +
            $"{nameof(RealRadioTX)}: {RealRadioTX}, \n" +
            $"{nameof(RealRadioRX)}: {RealRadioRX}, \n" +
            $"{nameof(RadioExpansion)}: {RadioExpansion}, \n" +
            $"{nameof(EnableEAM)}: {EnableEAM}, \n" +
            $"{nameof(ClientExportPath)}: {ClientExportPath}, \n" +
            $"{nameof(EAMRedPassword)}: {Hidden(EAMRedPassword)}, \n" +
            $"{nameof(CheckBETAUpdates)}: {CheckBETAUpdates}, \n" +
            $"{nameof(EAMBluePassword)}: {Hidden(EAMBluePassword)}, \n" +
            $"{nameof(AllowRadioEncryption)}: {AllowRadioEncryption}, \n" +
            $"{nameof(TestFrequencies)}: {TestFrequencies}, \n" +
            $"{nameof(GlobalFrequencies)}: {GlobalFrequencies}, \n" +
            $"{nameof(ShowTunedCount)}: {ShowTunedCount}, \n" +
            $"{nameof(ShowTransmitterName)}: {ShowTransmitterName}, \n" +
            $"{nameof(LOTATCExport)}: {LOTATCExport}, \n" +
            $"{nameof(LotATCExportPort)}: {LotATCExportPort}, \n" +
            $"{nameof(LotATCExportIP)}: {LotATCExportIP}, \n" +
            $"{nameof(RetransmissionNodeLimit)}: {RetransmissionNodeLimit}, \n" +
            $"{nameof(StrictRadioEncryption)}: {StrictRadioEncryption}, \n" +
            $"{nameof(TransmissionLogEnabled)}: {TransmissionLogEnabled}, \n" +
            $"{nameof(RadioEffectOverride)}: {RadioEffectOverride}, \n" +
            $"{nameof(ServerPresetChannelsEnabled)}: {ServerPresetChannelsEnabled}, \n" +
            $"{nameof(ServerEAMRadioPresetEnabled)}: {ServerEAMRadioPresetEnabled}, \n" +
            $"{nameof(AllowInstructorMode)}: {AllowInstructorMode}, \n" +
            $"{nameof(HttpServerEnabled)}: {HttpServerEnabled}, \n" +
            $"{nameof(HttpServerPort)}: {HttpServerPort}, \n" +
            $"{nameof(AllowGateways)}: {AllowGateways}, \n" +
            $"{nameof(GatewayAllowedIPs)}: {GatewayAllowedIPs}, \n" +
            $"{nameof(EAMCoalitionFromPasswordOnly)}: {EAMCoalitionFromPasswordOnly}, \n" +
            $"{nameof(ServerBindIP)}: {ServerBindIP}";

        // people pass this on when they ask for help
        static string Hidden(string secret)
        {
            return string.IsNullOrEmpty(secret) ? "" : "***";
        }
    }
}