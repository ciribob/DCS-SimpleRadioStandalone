using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Audio;
using NLog;
using Timer = Cabhishek.Timers.Timer;

namespace Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Client;

/// <summary>Joins the server on this computer, sends one file or text, and leaves.</summary>
public class ExternalAudioClient
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan FrameLength = TimeSpan.FromMilliseconds(40);

    // whoever listens throws away what they have not played yet when a client leaves
    private static readonly TimeSpan PlayedByOthers = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan VoiceTimeout = TimeSpan.FromSeconds(30);

    private readonly double[] _frequencies;
    private readonly byte[] _modulations;
    private readonly Program.Options _options;

    /// <param name="frequencies">In Hz.</param>
    /// <param name="modulations">One for each frequency.</param>
    public ExternalAudioClient(double[] frequencies, Modulation[] modulations, Program.Options options)
    {
        _frequencies = frequencies;
        _modulations = modulations.Select(modulation => (byte)modulation).ToArray();
        _options = options;
    }

    /// <returns>Whether everything was sent.</returns>
    public async Task<bool> RunAsync()
    {
        Logger.Info("Starting with params:");
        for (var i = 0; i < _frequencies.Length; i++)
            Logger.Info($"Frequency: {_frequencies[i]} Hz - {(Modulation)_modulations[i]} ");

        var self = Self();
        var client = new SendOnlyClient(self, new IPEndPoint(IPAddress.Loopback, _options.Port));
        client.Connect();
        try
        {
            if (!await client.Connected)
            {
                Logger.Error($"Could not connect to the server at {client.Server}");
                return false;
            }

            Logger.Info("Sending Audio... Please Wait");
            // only now: others learn about this client while the speech is made
            var frames = await Task.Run(() => new AudioGenerator(_options).GetOpusBytes());
            if (!await VoiceReadyAsync(client)) return false;

            if (!await SendAsync(client, new VoiceSender(self.ClientGuid), frames))
            {
                Logger.Error("Client Disconnected");
                return false;
            }

            Logger.Info("Finished Sending Audio");
            await Task.Delay(PlayedByOthers);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Could not send the audio: {ex.Message}");
            return false;
        }
        finally
        {
            Logger.Info("Finished - Closing");
            client.Leave();
            await Task.WhenAny(client.Ended, Task.Delay(TimeSpan.FromSeconds(2)));
        }
    }

    private SRClientBase Self()
    {
        // the server only needs one of the frequencies: each packet says where it is sent
        var radios = new PlayerRadioInfoBase
        {
            unitId = _options.UnitId,
            ambient = new Ambient
            {
                abType = _options.AmbientCockpit.ToLowerInvariant().Trim(), vol = _options.AmbientCockpitVolume
            }
        };
        radios.radios[1].freq = _frequencies[0];
        radios.radios[1].modulation = (Modulation)_modulations[0];

        return new SRClientBase
        {
            ClientGuid = ShortGuid.NewGuid(),
            Name = _options.Name,
            Coalition = _options.Coalition,
            AllowRecord = _options.Record,
            LatLngPosition = new LatLngPosition
                { lat = _options.Latitude, lng = _options.Longitude, alt = _options.Altitude },
            RadioInfo = radios
        };
    }

    private static async Task<bool> VoiceReadyAsync(SendOnlyClient client)
    {
        for (var waited = TimeSpan.Zero; !client.VoiceReady; waited += TimeSpan.FromMilliseconds(100))
        {
            if (!client.IsConnected)
            {
                Logger.Error("Client Disconnected");
                return false;
            }

            if (waited >= VoiceTimeout)
            {
                Logger.Error($"Voice doesn't get through to the server. Is UDP port {client.Server.Port} blocked?");
                return false;
            }

            await Task.Delay(100);
        }

        return true;
    }

    private async Task<bool> SendAsync(SendOnlyClient client, VoiceSender sender, List<byte[]> frames)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var encryptions = new byte[_frequencies.Length];
        var count = 0;

        // the timers of .NET are too uneven for this
        using var timer = new Timer(() =>
        {
            if (!client.IsConnected)
            {
                done.TrySetResult(false);
                return;
            }

            if (count >= frames.Count)
            {
                done.TrySetResult(true);
                return;
            }

            client.Send(sender, frames[count], _frequencies, _modulations, encryptions, _options.UnitId);
            count++;
            if (count % 50 == 0)
                Logger.Info($"Playing audio - sent {count * 40}ms - {count / (float)frames.Count * 100.0:F0}% ");
        }, FrameLength);
        timer.Start();
        return await done.Task;
    }
}