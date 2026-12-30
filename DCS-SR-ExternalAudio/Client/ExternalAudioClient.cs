

using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Audio;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Client;

public class ExternalAudioClient : IHandle<TCPClientStatusMessage>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private double[] freq;
    private Modulation[] modulation;
    private byte[] modulationBytes;

    private readonly ShortGuid Guid = ShortGuid.NewGuid();

    private TaskCompletionSource completedTCS = new();
    private CancellationTokenSource finished;
    private Program.Options opts;
    private IPEndPoint endPoint;
    private readonly byte[] encryptionBytes;
    private uint unitId = 100000;

    public ExternalAudioClient(double[] freq, Modulation[] modulation, Program.Options opts)
    {
        this.unitId = opts.UnitId;
        this.freq = freq;
        this.modulation = modulation;
        this.opts = opts;
        this.modulationBytes = new byte[modulation.Length];
        for (int i = 0; i < modulationBytes.Length; i++)
        {
            modulationBytes[i] = (byte)modulation[i];
        }
        
        encryptionBytes = new byte[modulation.Length];
        for (var i = 0; i < encryptionBytes.Length; i++) encryptionBytes[i] = 0;
        
        endPoint = new IPEndPoint(IPAddress.Loopback, opts.Port);
        
        EventBus.Instance.SubscribeOnUIThread(this);
    }
    
    public async Task HandleAsync(TCPClientStatusMessage message, CancellationToken cancellationToken)
    {
        if (message.Connected)
            await ReadyToSendAsync();
        else
            Disconnected();
    }

    public async Task StartAsync()
    {
        var radioInfoBase = new PlayerRadioInfoBase();
        radioInfoBase.radios[1].modulation = modulation[0];
        radioInfoBase.radios[1].freq = freq[0]; // get into Hz
        radioInfoBase.radios[1].Model = opts.Model;
        radioInfoBase.unitId = unitId;

        Logger.Info($"Starting with params:");
        for (int i = 0; i < freq.Length; i++)
        {
            Logger.Info($"Frequency: {freq[i]} Hz - {modulation[i]} ");
        }

        LatLngPosition position = new LatLngPosition()
        {
            alt = opts.Altitude,
            lat = opts.Latitude,
            lng = opts.Longitude
        };

        radioInfoBase.ambient = new Ambient
        {
            abType = opts.AmbientCockpit.ToLowerInvariant().Trim(),
            GainOffsetDB = opts.AmbientCockpitGainOffsetDb ?? Ambient.FromLegacyVolume(opts.AmbientCockpitVolume)
        };

        var srClient = new SRClientBase
        {
            LatLngPosition = position,
            AllowRecord = opts.Record,
            ClientGuid = Guid,
            Coalition = opts.Coalition,
            Name = opts.Name,
            RadioInfo = radioInfoBase
        };
        var srsClientSyncHandler = new TCPClientHandler(Guid, srClient);

        using (finished = new CancellationTokenSource())
        {
            srsClientSyncHandler.TryConnect(endPoint);

            //wait for it to end
            await completedTCS.Task;
        }
       
        Logger.Info("Finished - Closing");
        srsClientSyncHandler?.RequestDisconnectAsync();
    }

    private async Task ReadyToSendAsync()
    {
        Logger.Info($"Connecting UDP VoIP {endPoint}");
        var udpVoiceHandler = new UDPVoiceHandler(Guid, endPoint);
        await SendAudioAsync(udpVoiceHandler);
        udpVoiceHandler.RequestStop();
    }

    private void Disconnected()
    {
        completedTCS.SetResult();
    }

    private async Task SendAudioAsync(UDPVoiceHandler udpVoiceHandler)
    {
        Logger.Info("Sending Audio... Please Wait");
        var audioGenerator = new AudioGenerator(opts);
        var count = 0;
        var finishedToken = finished.Token;
       
        //Wait until voip is ready and we're not cancelled
        while(!udpVoiceHandler.Ready && !finishedToken.IsCancellationRequested)
        {
            finishedToken.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromMilliseconds(100), finishedToken);
        }

        var incomingPackets = await audioGenerator.StartEncodingAsync().ConfigureAwait(false);

        uint packetNumber = 1;
        var requiredInterval = TimeSpan.FromMilliseconds(AudioGenerator.INPUT_AUDIO_LENGTH_MS);

        // Task.Delay() would be oh so very nice, but it doesn't have anywhere near the accuracy required.
        // See https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task.delay?view=net-10.0#remarks
        // Resolution is 15ms(!).
        using var timer = new PeriodicTimer(requiredInterval);

        var disposeTimer = Task.WhenAny([incomingPackets.Completion, completedTCS.Task]).ContinueWith((_) => timer.Dispose());
        while (await timer.WaitForNextTickAsync(finishedToken).ConfigureAwait(false))
        {
            finishedToken.ThrowIfCancellationRequested();
            // We need to poll because our main driver is the timer, not the list.

            if (incomingPackets.TryRead(out var opusPacket))
            {
                var udpVoicePacket = new UDPVoicePacket
                {
                    AudioPart1Bytes = opusPacket,
                    AudioPart1Length = (ushort)opusPacket.Length,
                    Frequencies = freq,
                    UnitId = unitId,
                    Encryptions = encryptionBytes,
                    Modulations = modulationBytes,
                    RetransmissionCount = 0,
                    PacketNumber = packetNumber++
                };

                await udpVoiceHandler.SendAsync(udpVoicePacket).ConfigureAwait(false);
                count++;
                if (count % 50 == 0)
                {
                    Logger.Info($"Playing audio - sent {count * 40}ms");
                }
            }
        }

        await disposeTimer.ConfigureAwait(false);

        // When we disconnect, the other clients throw away any of our audio they haven't played yet.
        // Wait a moment first, or they miss the end of the message.
        await Task.Delay(TimeSpan.FromMilliseconds(200), finishedToken).ConfigureAwait(false);

        Logger.Info("Finished Sending Audio");
        Disconnected();
    }
}