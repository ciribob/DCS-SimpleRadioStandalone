using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

public sealed class UDPClientAudioProcessor
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    //TODO fix this
    // private UDPCommandListener _udpCommandListener;
    // private UDPStateSender _udpStateSender;
    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioManager _audioManager;
    private readonly ClientStateSingleton _clientStateSingleton = ClientStateSingleton.Instance;
    
    private CancellationTokenSource _stopFlag = new();
    private readonly UDPVoiceHandler _udpClient;

    private ulong _packetNumber = 1;

    private readonly Channel<UDPVoicePacket> _channel = Channel.CreateUnbounded<UDPVoicePacket>(new()
    {
        SingleReader = true,
        SingleWriter = true
    });

    public ChannelReader<UDPVoicePacket> Incoming => _channel.Reader;
    public CancellationToken StopToken => _stopFlag.Token;

    public UDPClientAudioProcessor(UDPVoiceHandler udpClient, AudioManager audioManager)
    {
        _udpClient = udpClient;
        _audioManager = audioManager;

        Start();
    }

    public void Dispose()
    {
        Stop();
        _stopFlag.Dispose();

        //TODO fix this
        //_udpCommandListener?.Stop();
    }

    private void Start()
    {
        _clientStateSingleton.StartPTTListening();
        Task.Run(UdpAudioDecodeAsync, _stopFlag.Token);
        
        //TODO Fix this - command listener and state sender (to DCS)
        // _udpCommandListener = new UDPCommandListener();
        // _udpCommandListener.Start();
        // _udpStateSender = new UDPStateSender();
        // _udpStateSender.Start();
    }

    public async ValueTask<bool> SendAsync(UDPVoicePacket udpVoicePacket)
    {
        return await _udpClient.SendAsync(udpVoicePacket).ConfigureAwait(false);
    }

    public async ValueTask<ClientAudio> SendAsync(byte[] bytes, int len, bool voice)
    {
        // List of radios the transmission is sent to (can me multiple if simultaneous transmission is enabled)
        List<DCSRadio> transmittingRadios;
        //if either PTT is true, a microphone is available && socket connected etc
        var sendingOn = -1;
        if (_udpClient.Ready
            && _clientStateSingleton.DcsPlayerRadioInfo.IsCurrent()
            && _audioInputSingleton.MicrophoneAvailable
            && bytes != null
            && (transmittingRadios = _clientStateSingleton.PTTPressed(out sendingOn, voice)).Count > 0)
            //can only send if DCS is connected
        {
            try
            {
                uint groupIdOverride = 0;
                if (transmittingRadios.Count > 0)
                {
                    var frequencies = new List<double>(transmittingRadios.Count);
                    var encryptions = new List<byte>(transmittingRadios.Count);
                    var modulations = new List<byte>(transmittingRadios.Count);

                    for (var i = 0; i < transmittingRadios.Count; i++)
                    {
                        var radio = transmittingRadios[i];

                        // Further deduplicate transmitted frequencies if they have the same freq./modulation/encryption (caused by differently named radios)
                        var alreadyIncluded = false;
                        for (var j = 0; j < frequencies.Count; j++)
                            if (frequencies[j] == radio.freq
                                && modulations[j] == (byte)radio.modulation
                                && encryptions[j] == (radio.enc ? radio.encKey : 0))
                            {
                                alreadyIncluded = true;
                                break;
                            }

                        if (alreadyIncluded) continue;

                        if(radio.modulation == Modulation.INTERCOM && radio.IntercomUnitId > 0)
                        {
                            //if we're sending to an intercom, we need to send to the unitId of the intercom
                            groupIdOverride = radio.IntercomUnitId;
                        }
                        
                        frequencies.Add(radio.freq);
                        encryptions.Add(radio.enc ? radio.encKey : (byte)0);
                        modulations.Add((byte)radio.modulation);
                    }

                    //generate packet
                    var udpVoicePacket = new UDPVoicePacket
                    {
                        GuidBytes = _udpClient.GuidAsAsciiBytes,
                        AudioPart1Bytes = bytes,
                        AudioPart1Length = (ushort)bytes.Length,
                        Frequencies = frequencies.ToArray(),
                        UnitId = _clientStateSingleton.DcsPlayerRadioInfo.unitId,
                        Encryptions = encryptions.ToArray(),
                        Modulations = modulations.ToArray(),
                        PacketNumber = _packetNumber++,
                        OriginalClientGuidBytes = _udpClient.GuidAsAsciiBytes
                    };

                    //Instructor mode and we've overriden the group ID for intercom
                    if (groupIdOverride > 0)
                    {
                        udpVoicePacket.UnitId = groupIdOverride;
                    }
                    
                    await _udpClient.SendAsync(udpVoicePacket).ConfigureAwait(false);

                    var currentlySelectedRadio = _clientStateSingleton.DcsPlayerRadioInfo.radios[sendingOn];

                    //not sending or really quickly switched sending
                    if (currentlySelectedRadio != null &&
                        (!_clientStateSingleton.RadioSendingState.IsSending ||
                         _clientStateSingleton.RadioSendingState.SendingOn != sendingOn))
                        _audioManager.PlaySoundEffectStartTransmit(sendingOn,
                            currentlySelectedRadio.enc && currentlySelectedRadio.encKey > 0,
                            currentlySelectedRadio.volume, currentlySelectedRadio.modulation);

                    //set radio overlay state
                    _clientStateSingleton.RadioSendingState = new RadioSendingState
                    {
                        IsSending = true,
                        LastSentAt = DateTime.Now.Ticks,
                        SendingOn = sendingOn
                    };

                    var send = new ClientAudio
                    {
                        Frequency = frequencies[0], Modulation = modulations[0],
                        EncodedAudio = bytes,
                        Encryption = encryptions[0],
                        Volume = 1,
                        Decryptable = true,
                        LineOfSightLoss = 0,
                        RecevingPower = 0,
                        ReceivedRadio = sendingOn,
                        PacketNumber = _packetNumber,
                        ReceiveTime = DateTime.Now.Ticks,
                        OriginalClientGuid = _udpClient.Guid,
                        Ambient = _clientStateSingleton.DcsPlayerRadioInfo.ambient
                    };

                    return send;
                }
            }
            catch (Exception e)
            {
                Logger.Error(e, "Exception Sending Audio Message " + e.Message);
            }
        }
        else
        {
            if (_clientStateSingleton.RadioSendingState.IsSending)
            {
                _clientStateSingleton.RadioSendingState.IsSending = false;

                if (_clientStateSingleton.RadioSendingState.SendingOn >= 0)
                {
                    var radio = _clientStateSingleton.DcsPlayerRadioInfo.radios[
                        _clientStateSingleton.RadioSendingState.SendingOn];

                    _audioManager.PlaySoundEffectEndTransmit(_clientStateSingleton.RadioSendingState.SendingOn,
                        VolumeConversionHelper.ConvertRadioVolumeSlider(radio.volume), radio.modulation);
                }
            }
        }

        return null;
    }

    private async Task UdpAudioDecodeAsync()
    {
        var token = _stopFlag.Token;
        var reader = _udpClient.Incoming;
        var writer = _channel.Writer;
        var minPacketLength = UDPVoicePacket.PacketHeaderLength + UDPVoicePacket.FixedPacketLength +
                            UDPVoicePacket.FrequencySegmentLength;
        try
        {
            await foreach (var encodedOpusAudio in reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (encodedOpusAudio != null
                    && encodedOpusAudio.Length >= minPacketLength)
                {
                    // Don't run any complex logic - Decode packets, and let the audio manager manage.
                    try
                    {
                        var voicePacket = UDPVoicePacket.DecodeVoicePacket(encodedOpusAudio);
                        if (voicePacket != null)
                        {
                            await writer.WriteAsync(voicePacket, token).ConfigureAwait(false);
                        }

                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        Logger.Error(e, "Exception Decoding Voice Packet");
                    }
                }
            }
        }
        finally
        {
            Logger.Info("UDP Audio Decode - Stopping.");
            writer.Complete();
        }
    }

    

    private void Stop()
    {
        _clientStateSingleton.StopPTTListening();
        _stopFlag?.Cancel();
        _udpClient.RequestStop();
        //TODO fix this
        // _udpCommandListener?.Stop();
        // _udpCommandListener = null;
        // _udpStateSender?.Stop();
        // _udpStateSender = null;
    }
}