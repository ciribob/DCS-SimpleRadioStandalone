using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Gateway;

/// <summary>
/// C entry points called by the gateway shim (Shim\, webrtc_plugin.dll) from inside the DCS server process.
/// Every entry point swallows exceptions: an exception escaping into DCS would take the server down.
/// </summary>
public static unsafe class Native
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static SRSGateway? _gateway;

    /// <summary>
    /// Starts the gateway. <paramref name="gatewayDir" /> is this DLL's folder: srs-gateway.json,
    /// opus.dll and the log live there. Returns 1 on success, 0 on failure.
    /// </summary>
    [UnmanagedCallersOnly(EntryPoint = "srsgw_start")]
    public static int Start(char* gatewayDir)
    {
        try
        {
            if (_gateway != null) return 1;
            var dir = new string(gatewayDir);
            ConfigureLogging(dir);

            // DCS is the entry point, so Common cannot find our version by itself
            SRSVersion.SetHost(typeof(Native).Assembly);

            // opus is imported by name; load it from our folder so the DllImport finds it
            var opus = Path.Combine(dir, "opus.dll");
            if (File.Exists(opus)) NativeLibrary.Load(opus);

            var config = GatewayConfig.Load(Path.Combine(dir, "srs-gateway.json"));
            Logger.Info($"SRS gateway starting: SRS server {config.SRSHost}:{config.SRSPort}");
            _gateway = new SRSGateway(config);
            _gateway.Start();
            return 1;
        }
        catch (Exception e)
        {
            Logger.Error(e, "SRS gateway failed to start");
            return 0;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "srsgw_stop")]
    public static void Stop()
    {
        try
        {
            _gateway?.Stop();
            _gateway = null;
        }
        catch (Exception e)
        {
            Logger.Error(e, "SRS gateway stop failed");
        }

        // the file target is async: write out the last lines before DCS unloads us
        LogManager.Flush(TimeSpan.FromSeconds(1));
    }

    /// <summary>A VoiceChat JSON message (UTF-8, not necessarily NUL-terminated).</summary>
    [UnmanagedCallersOnly(EntryPoint = "srsgw_voicechat_message")]
    public static void VoiceChatMessage(byte* json, int length)
    {
        try
        {
            _gateway?.OnVoiceChatMessage(Encoding.UTF8.GetString(json, length));
        }
        catch (Exception e)
        {
            Logger.Warn(e, "srsgw_voicechat_message");
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "srsgw_peer_closed")]
    public static void PeerClosed(int peerId)
    {
        try
        {
            _gateway?.OnPeerClosed(peerId);
        }
        catch (Exception e)
        {
            Logger.Warn(e, "srsgw_peer_closed");
        }
    }

    /// <summary>Decoded voice from a peer: 16-bit PCM, interleaved if more than one channel.</summary>
    [UnmanagedCallersOnly(EntryPoint = "srsgw_peer_audio")]
    public static void PeerAudio(int peerId, short* pcm, int frames, int sampleRate, int channels)
    {
        try
        {
            if (_gateway == null || channels != 1 || frames <= 0) return;
            _gateway.OnPeerAudio(peerId, new ReadOnlySpan<short>(pcm, frames), sampleRate);
        }
        catch (Exception e)
        {
            Logger.Warn(e, "srsgw_peer_audio");
        }
    }

    /// <summary>Game radio state: DCS modulation 0 AM / 1 FM, frequency in Hz.</summary>
    [UnmanagedCallersOnly(EntryPoint = "srsgw_radio_state")]
    public static void RadioState(uint objectId, int radioIndex, int on, double frequency, int modulation)
    {
        try
        {
            _gateway?.OnRadioState(objectId, radioIndex, on != 0, frequency, modulation);
        }
        catch (Exception e)
        {
            Logger.Warn(e, "srsgw_radio_state");
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "srsgw_transmit_start")]
    public static void TransmitStart(uint objectId, int cryptoKey, uint keyedRadios)
    {
        try
        {
            _gateway?.OnTransmitStart(objectId, cryptoKey, keyedRadios);
        }
        catch (Exception e)
        {
            Logger.Warn(e, "srsgw_transmit_start");
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "srsgw_transmit_finish")]
    public static void TransmitFinish(uint objectId)
    {
        try
        {
            _gateway?.OnTransmitFinish(objectId);
        }
        catch (Exception e)
        {
            Logger.Warn(e, "srsgw_transmit_finish");
        }
    }

    private static void ConfigureLogging(string dir)
    {
        // configured in code: NLog's XML config relies on reflection that NativeAOT trims
        // the gateway folder may be read-only (e.g. under Program Files): then log to %TEMP%
        var logDir = dir;
        try
        {
            var probe = Path.Combine(dir, "srs-gateway.log");
            using (new FileStream(probe, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
            }
        }
        catch (Exception)
        {
            logDir = Path.GetTempPath();
        }

        var config = new LoggingConfiguration();
        var file = new FileTarget("file")
        {
            FileName = Path.Combine(logDir, "srs-gateway.log"),
            ArchiveAboveSize = 10 * 1024 * 1024,
            MaxArchiveFiles = 2,
            Layout =
                "${longdate} | ${level:uppercase=true} | ${logger:shortName=true} | ${message} ${exception:format=toString}"
        };
        // async: log writes happen on NLog's own thread, never on a DCS thread or the gateway worker
        var async = new AsyncTargetWrapper("async", file)
        {
            OverflowAction = AsyncTargetWrapperOverflowAction.Discard,
            QueueLimit = 10000
        };
        config.AddRule(LogLevel.Info, LogLevel.Fatal, async);
        LogManager.Configuration = config;
    }
}