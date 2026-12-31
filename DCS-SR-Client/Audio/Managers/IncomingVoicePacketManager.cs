using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers
{
    internal class IncomingVoicePacketManager
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private ConnectedClientsSingleton Clients { get; init; }
        private ClientStateSingleton Client { get; init; }
        private SyncedServerSettings ServerSettings { get; init; }
        private GlobalSettingsStore GlobalSettings { get; init; }

        private UDPClientAudioProcessor VoicePackets { get; init; }

        private AudioManager AudioOut { get; init; }

        private readonly Dictionary<string, double> rxSensitivityCache = new();

        internal IncomingVoicePacketManager(ConnectedClientsSingleton clients, ClientStateSingleton client, SyncedServerSettings serverSettings, GlobalSettingsStore globalSettings, UDPClientAudioProcessor processor, AudioManager audioOut)
        {
            Clients = clients;
            Client = client;
            ServerSettings = serverSettings;
            GlobalSettings = globalSettings;
            VoicePackets = processor;
            AudioOut = audioOut;

            Task.Run(ReceiveIncomingPacketAsync, VoicePackets.StopToken);
        }

        private double ResolveRxSensitivityDbm(DCSRadio radio)
        {
            var key = radio != null && radio.modulation.IsIntercomLike()
                ? "intercom"
                : (radio?.model ?? string.Empty).Trim().ToLowerInvariant();
            if (!rxSensitivityCache.TryGetValue(key, out var sensitivityDbm))
            {
                sensitivityDbm = RadioModelFactory.Instance.GetRxSpec(key).SensitivityDbm;
                rxSensitivityCache.Add(key, sensitivityDbm);
            }

            return sensitivityDbm;
        }

        private async Task ReceiveIncomingPacketAsync()
        {
            var guid = Client.ShortGUID;
            var token = VoicePackets.StopToken;
            Logger.Info("Starting");
            try
            {
                await foreach (var packet in VoicePackets.Incoming.ReadAllAsync(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        await HandleIncomingPacketAsync(packet).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        // One bad packet must not end reception: nothing would start this loop again before reconnecting.
                        Logger.Error(e, "Failed to handle a voice packet");
                    }
                }
            }
            finally
            {
                Logger.Info("Stopping.");
            }
        }

        // #FIXME: Should send the audio to all radios that can receive it.
        private int SortRadioReceivingPriorities(RadioReceivingPriority x, RadioReceivingPriority y)
        {
            var xScore = 0;
            var yScore = 0;

            if (x.ReceivingRadio == null || x.ReceivingState == null) return 1;

            if ((y.ReceivingRadio == null) | (y.ReceivingState == null)) return -1;

            if (x.Decryptable) xScore += 16;

            if (y.Decryptable) yScore += 16;

            if (Client.DcsPlayerRadioInfo.selected == x.ReceivingState.ReceivedOn) xScore += 8;

            if (Client.DcsPlayerRadioInfo.selected == y.ReceivingState.ReceivedOn) yScore += 8;

            if (x.ReceivingRadio.volume > 0) xScore += 4;

            if (y.ReceivingRadio.volume > 0) yScore += 4;

            return yScore - xScore;
        }

        // #FIXME: Should not be there - this is not audio yet.
        // This packetized airwave data.
        // Introduce an AirwaveProcessor?
        private async ValueTask HandleIncomingPacketAsync(UDPVoicePacket udpVoicePacket)
        {
            if (udpVoicePacket != null)
            {
                if (!ShortGuid.TryDecode(udpVoicePacket.Guid, out var clientGuid)
                    || !ShortGuid.TryDecode(udpVoicePacket.OriginalClientGuid, out var originalClientGuid))
                {
                    // Not a valid client, see TCPClientHandler.
                    return;
                }

                Ambient ambient = null;
                if (Clients.TryGetValue(udpVoicePacket.Guid, out var transmittingClient))
                {
                    if (transmittingClient.Muted)
                    {
                        //skip receiving this audio
                        return;
                    }

                    ambient = transmittingClient.RadioInfo?.ambient ?? new();
                }

                var frequencyCount = udpVoicePacket.Frequencies.Length;

                var radioReceivingPriorities =
                    new List<RadioReceivingPriority>(frequencyCount);
                var blockedRadios = Client.CurrentlyBlockedRadios();

                // For consistency, store the settings as we saw them when demultiplexing.
                var strictEncryption = ServerSettings.GetSettingAsBool(ServerSettingsKeys.STRICT_RADIO_ENCRYPTION);
                var irlRxInterference = ServerSettings.GetSettingAsBool(ServerSettingsKeys.IRL_RADIO_RX_INTERFERENCE);
                var overrideEffectsOnGlobalFrequencies = ServerSettings.GetSettingAsBool(ServerSettingsKeys.RADIO_EFFECT_OVERRIDE);
                var globalFrequencies = ServerSettings.GlobalFrequencies;
                var ignoreLineOfSight = !ServerSettings.GetSettingAsBool(ServerSettingsKeys.LOS_ENABLED) ||
                                        IsHfAmLineOfSightIgnored(udpVoicePacket);

                // #TODO: Use a visitor(ish) pattern.
                // Pass the packet to the different radios, have them individually check whether they want to handle it or not.
                // If we have multiple radios tuned to the same frequency, they should all receive.
                // Then each radio can add the info to their own jitter queue.
                // We want to flip the logic from being per client to being per radio.
                // Note: we need a client queue _per radio_ for temporality and downmix.

                

                // Parse frequencies into receiving radio priority for selection below
                for (var i = 0; i < frequencyCount; i++)
                {
                    RadioReceivingState state = null;
                    bool decryptable;

                    //Check if Global
                    var globalFrequency = globalFrequencies.Contains(udpVoicePacket.Frequencies[i]);

                    if (globalFrequency)
                        //remove encryption for global
                        udpVoicePacket.Encryptions[i] = 0;

                    var radio = Client.DcsPlayerRadioInfo.CanHearTransmission(
                        udpVoicePacket.Frequencies[i],
                        (Modulation)udpVoicePacket.Modulations[i],
                        udpVoicePacket.Encryptions[i],
                        strictEncryption,
                        udpVoicePacket.UnitId,
                        blockedRadios,
                        out state,
                        out decryptable);

                    if (radio != null && state != null)
                    {
                        var receivedPowerDbm = globalFrequency? RadioCalculator.DefaultReceivedPowerDbm: double.PositiveInfinity;
                        if (
                                radio.modulation == Modulation.INTERCOM
                                || radio.modulation ==
                                Modulation
                                    .MIDS // IGNORE LOS and Distance for MIDS - we assume a Link16 Network is in place
                                || globalFrequency
                                || (
                                    HasLineOfSight(udpVoicePacket, ignoreLineOfSight)
                                    && InRange(udpVoicePacket.Guid, udpVoicePacket.Frequencies[i],
                                        !ignoreLineOfSight, ResolveRxSensitivityDbm(radio), out receivedPowerDbm)
                                    && !blockedRadios.Contains(state.ReceivedOn)
                                )
                            )
                        {
                            // This is already done in CanHearTransmission!!
                            //decryptable =
                            //    (udpVoicePacket.Encryptions[i] == radio.encKey && radio.enc) ||
                            //    (!strictEncryption && udpVoicePacket.Encryptions[i] == 0);
                            radioReceivingPriorities.Add(new RadioReceivingPriority
                            {
                                Decryptable = decryptable,
                                Encryption = udpVoicePacket.Encryptions[i],
                                Frequency = udpVoicePacket.Frequencies[i],
                                Modulation = udpVoicePacket.Modulations[i],
                                ReceivedPowerDbm = receivedPowerDbm,
                                ReceivingRadio = radio,
                                ReceivingState = state
                            });
                        }
                    }
                }

                // Sort receiving radios to play audio on correct one
                radioReceivingPriorities.Sort(SortRadioReceivingPriorities);

                if (radioReceivingPriorities.Count > 0)
                {
                    //we now WANT to duplicate through multiple pipelines ONLY if AM blocking is on
                    //this is a nice optimisation to save duplicated audio on servers without that setting
                    var countToProcess = irlRxInterference ? radioReceivingPriorities.Count : 1;
                    var receivers = new ClientAudioReceiver[countToProcess];
                    //ALL GOOD!
                    //create marker for bytes
                    for (var i = 0; i < countToProcess; i++)
                    {
                        var destinationRadio = radioReceivingPriorities[i];

                        receivers[i] = new()
                        {
                            // Radio-related
                            //Convert to Shorts!
                            Frequency = destinationRadio.Frequency,
                            Modulation = (Modulation)destinationRadio.Modulation,
                            Volume = VolumeConversionHelper.ConvertRadioVolumeSlider(destinationRadio
                                .ReceivingRadio.volume),
                            ReceivedRadio = destinationRadio.ReceivingState.ReceivedOn,

                            Encryption = destinationRadio.Encryption,
                            Decryptable = destinationRadio.Decryptable,
                            // mark if we can decrypt it
                            ReceivedPowerDbm =
                                destinationRadio
                                    .ReceivedPowerDbm,
                            IsSecondary = destinationRadio.ReceivingState.IsSecondary
                        };

                        if (overrideEffectsOnGlobalFrequencies)
                        {
                            receivers[i].NoAudioEffects = ServerSettings.GlobalFrequencies.Contains(receivers[i].Frequency);
                        }
                    }

                    var audio = new ClientAudio
                    {
                        // Packet related.
                        ClientGuid = clientGuid,
                        EncodedAudio = udpVoicePacket.AudioPart1Bytes,
                        UnitId = udpVoicePacket.UnitId,
                        PacketNumber = udpVoicePacket.PacketNumber,
                        OriginalClientGuid = originalClientGuid,
                        ReceiveTime = DateTime.Now.Ticks,
                        Ambient = ambient,
                        Receivers = receivers
                    };

                    AudioOut.AddClientAudio(audio);

                    //handle retransmission
                    await RetransmitAudioAsync(udpVoicePacket, radioReceivingPriorities).ConfigureAwait(false);
                }
            }
        }
        private async ValueTask RetransmitAudioAsync(UDPVoicePacket udpVoicePacket, List<RadioReceivingPriority> radioReceivingPriorities)
        {
            var guid = Client.ShortGUID;
            if (udpVoicePacket.Guid == guid) //|| udpVoicePacket.OriginalClientGuid == _guid
                return;
            //my own transmission - throw away - stops test frequencies
            //Hop count can limit the retransmission too
            var nodeLimit = ServerSettings.RetransmitNodeLimit;

            if (nodeLimit < udpVoicePacket.RetransmissionCount)
                //Reached hop limit - no retransmit
                return;

            //Check if Global
            var globalFrequencies = ServerSettings.GlobalFrequencies;

            // filter radios by ability to hear it AND decryption works
            var retransmitOn = new List<RadioReceivingPriority>();
            //artificially limit some retransmissions - if encryption fails dont retransmit

            //from the subset of receiving radios - find any other radios that have retransmit - and dont retransmit on any with the same frequency
            //to stop loops
            //and ignore global frequencies 
            //and only if we can decrypt it (or no encryption)
            //and not received on Guard
            var receivingWithRetransmit = radioReceivingPriorities.Where(receivingRadio =>
                (receivingRadio.Decryptable || receivingRadio.Encryption == 0)
                && receivingRadio.ReceivingRadio.retransmit
                //check global
                && !globalFrequencies.Any(freq =>
                    DCSPlayerRadioInfo.FreqCloseEnough(receivingRadio.ReceivingRadio.freq, freq))
                && !receivingRadio.ReceivingState.IsSecondary
            ).ToList();

            //didnt receive on any radios that we could decrypt
            //stop
            if (receivingWithRetransmit.Count == 0) return;

            //radios able to retransmit
            var radiosWithRetransmit = Client.DcsPlayerRadioInfo.radios.Where(radio => radio.retransmit);

            //Check we're not retransmitting through a radio we just received on?
            foreach (var receivingRadio in receivingWithRetransmit)
                radiosWithRetransmit = radiosWithRetransmit.Where(radio =>
                    !DCSPlayerRadioInfo.FreqCloseEnough(radio.freq, receivingRadio.Frequency));

            var finalList = radiosWithRetransmit.ToList();

            if (finalList.Count == 0)
                //quit
                return;

            //From the remaining list - build up a new outgoing packet
            var frequencies = new double[finalList.Count];
            var encryptions = new byte[finalList.Count];
            var modulations = new byte[finalList.Count];

            for (var i = 0; i < finalList.Count; i++)
            {
                frequencies[i] = finalList[i].freq;
                encryptions[i] = finalList[i].enc ? finalList[i].encKey : (byte)0;
                modulations[i] = (byte)finalList[i].modulation;
            }

            //generate packet
            var relayedPacket = new UDPVoicePacket
            {
                GuidBytes = Encoding.ASCII.GetBytes(guid),
                AudioPart1Bytes = udpVoicePacket.AudioPart1Bytes,
                AudioPart1Length = udpVoicePacket.AudioPart1Length,
                Frequencies = frequencies,
                UnitId = Client.DcsPlayerRadioInfo.unitId,
                Encryptions = encryptions,
                Modulations = modulations,
                PacketNumber = udpVoicePacket.PacketNumber,
                OriginalClientGuidBytes = udpVoicePacket.OriginalClientGuidBytes,
                RetransmissionCount = (byte)(udpVoicePacket.RetransmissionCount + 1u)
            };

            try
            {
                await VoicePackets.SendAsync(relayedPacket).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        private SRClientBase IsClientMetaDataValid(string clientGuid)
        {
            if (Clients.TryGetValue(clientGuid, out var client))
            {
                return client;
            }

            return null;
        }

        #region Airwave simulation

        private static bool IsHfAmLineOfSightIgnored(UDPVoicePacket udpVoicePacket)
        {
            //anything below 30 MHz and AM ignore (AM stand-in for actual HF modulations)
            for (var i = 0; i < udpVoicePacket.Frequencies.Length; i++)
                if (udpVoicePacket.Modulations[i] == (int)Modulation.AM
                    && udpVoicePacket.Frequencies[i] <= RadioCalculator.HF_FREQUENCY_LOS_IGNORED)
                    //assume HF is bouncing off the sky for now
                    return true;

            return false;
        }

        private bool HasLineOfSight(UDPVoicePacket udpVoicePacket, bool ignoreLineOfSight)
        {
            if (ignoreLineOfSight) return true;

            if (Clients.TryGetValue(udpVoicePacket.Guid, out var transmittingClient))
            {
                var myLatLng = Client.PlayerCoaltionLocationMetadata.LngLngPosition;
                var clientLatLng = transmittingClient.LatLngPosition;
                if (myLatLng == null || clientLatLng == null ||
                    !myLatLng.IsValid() || !clientLatLng.IsValid())
                    return true;

                if (transmittingClient.TerrainLegacyResult)
                    return transmittingClient.LineOfSightLoss < 1.0f;

                // DCS terrain is continuous and decided by received power. LotATC still only answers yes/no.
                return transmittingClient.LotAtcLineOfSight != false;
            }

            return false;
        }

        private bool InRange(string transmissingClientGuid, double frequencyHz, bool applyDiffraction,
            double sensitivityDbm, out double receivePowerDbm)
        {
            receivePowerDbm = double.PositiveInfinity;
            var distanceEnabled = ServerSettings.GetSettingAsBool(ServerSettingsKeys.DISTANCE_ENABLED);

            if (!distanceEnabled && !applyDiffraction)
            {
                receivePowerDbm = RadioCalculator.DefaultReceivedPowerDbm;
                return true;
            }

            if (!Clients.TryGetValue(transmissingClientGuid, out var transmittingClient))
            {
                if (distanceEnabled) return false;

                receivePowerDbm = RadioCalculator.DefaultReceivedPowerDbm;
                return true;
            }

            var myLatLng = Client.PlayerCoaltionLocationMetadata.LngLngPosition;
            var clientLatLng = transmittingClient.LatLngPosition;
            var hasValidPosition = myLatLng != null && clientLatLng != null &&
                                   myLatLng.IsValid() && clientLatLng.IsValid();

            if (distanceEnabled)
            {
                //No DCS Position - do we have LotATC Position?
                if (!hasValidPosition)
                {
                    receivePowerDbm = RadioCalculator.DefaultReceivedPowerDbm;
                    return true;
                }

                //Calculate with Haversine (distance over ground) + Pythagoras (crow flies distance)
                var dist = RadioCalculator.CalculateDistanceHaversine(myLatLng, clientLatLng);
                receivePowerDbm = RadioCalculator.ReceivedPowerDbm(dist, frequencyHz);
            }
            else
            {
                receivePowerDbm = RadioCalculator.DefaultReceivedPowerDbm;
            }

            if (applyDiffraction && hasValidPosition)
            {
                var groundDistance = RadioCalculator.CalculateGroundDistanceHaversine(myLatLng, clientLatLng);
                var smoothEarth = P526Diffraction.DiffractionLossDb(
                    groundDistance,
                    frequencyHz,
                    clientLatLng.alt,
                    myLatLng.alt);
                var freshTerrain = TerrainResultIsFresh(transmittingClient, myLatLng, clientLatLng);

                if (freshTerrain &&
                    !transmittingClient.TerrainLegacyResult &&
                    transmittingClient.TerrainGroundPath is { } groundPath)
                {
                    receivePowerDbm -= P526TerrainDiffraction.LossDb(groundDistance, frequencyHz, groundPath);
                }
                else
                {
                    receivePowerDbm -= smoothEarth;
                    if (freshTerrain &&
                        !transmittingClient.TerrainLegacyResult &&
                        transmittingClient.TerrainIsClear && transmittingClient.TerrainSeaShare > 0)
                    {
                        receivePowerDbm -= transmittingClient.TerrainSeaShare *
                                           P526TerrainDiffraction.SeaGainDb(
                                               groundDistance,
                                               frequencyHz,
                                               clientLatLng.alt,
                                               myLatLng.alt);
                    }
                }
            }

            return receivePowerDbm > sensitivityDbm;
        }

        private static bool TerrainResultIsFresh(SRClientBase client, LatLngPosition myPosition,
            LatLngPosition theirPosition)
        {
            if (client.TerrainResultTicks == 0 ||
                DateTime.UtcNow.Ticks - client.TerrainResultTicks > TimeSpan.FromSeconds(5).Ticks)
                return false;

            var capturedMine = client.TerrainMyPosition;
            var capturedTheirs = client.TerrainTheirPosition;
            if (capturedMine == null || capturedTheirs == null)
                return false;

            const double maxMovedMeters = 500;
            return RadioCalculator.CalculateDistanceHaversine(capturedMine, myPosition) <= maxMovedMeters &&
                   RadioCalculator.CalculateDistanceHaversine(capturedTheirs, theirPosition) <= maxMovedMeters;
        }

        #endregion Airwave simulation
    }
}
