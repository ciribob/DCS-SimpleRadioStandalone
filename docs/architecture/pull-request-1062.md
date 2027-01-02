# The audio pipeline of pull request 1062

gcask's [#1062](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1062) reworks the sound of SRS, and
[#1063](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1063) has our fixes for it. Both were merged into master on
29 December 2026. The maintainer decided that gcask's logic comes before that of the rebuild. This is what came over, up to `28792614` on
master (with #1066 to #1068 of 30 December, and #1071 to #1074 of 31 December and 1 January), and where the rebuild differs on purpose. Master is merged into this branch as well, but only to record that: its files have other
names and another structure here, so the changes were taken over by hand. The rebuild already had what
[#1064](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1064) fixes.

The rebuild gives **exactly the same samples** as the library of master: in 13 of 14 cases for the radio of the sender (the other is in the table of differences
below), 10 for the receiver (weak signals, interference between callers, HF, lobby frequencies), 27 radio models, 48 whole senders from the packets
to a radio (12 cockpits, seats and settings on 4 kinds of radio), and in the jitter buffer for 210 random connections with lost, late and broken
packets, pauses, jumps in the numbers and seven buffer sizes. What clients send over the network is unchanged.

## What came over

| | Before, as in 2.5.0.0 | Now |
|---|---|---|
| Libraries | NAudio 2, SpeexDSP, LAME, WebRTC voice detection | NAudio 3.4, libsndfile |
| Order | Decoded when a packet comes, effects for each radio | Decoded when it is its turn. One pass for the sender, then one for each radio of the player |
| Lost packets | Left out | Opus makes up for them |
| Noise | A fixed amount for each radio | From models of the ITU: more for HF and for weak signals |
| Range and terrain | The voice fades at the edge | Received power in dBm, with the horizon. The voice stays, and noise covers it |
| Several callers | FM: the nearest. AM: mixed | FM: the strongest. AM: they disturb each other, with a whistle (realistic RX interference) |
| Loudness | Speex, before the effects | Gain control after the effects of the sender, and a limiter |
| Microphone | Speex, its own resampler | NAudio's suppression, in Windows' mode for conversations |
| "Sending" and its tones | With the first packet | As soon as the key is down |
| "Receiving" | When a packet comes | While it is played |
| Recordings | MP3, Opus | Also FLAC and Ogg |
| External Audio | Prepares everything, then sends. MP3 and Ogg | Sends while it prepares. Most sound files. `--caching`, `--model` |
| Muting somebody | Your radio still retransmitted them for others | It doesn't (agreed) |
| What DCS and panels are told | `RadioSendingState`, `RadioReceivingState` | Five fields for each radio, and `TransmitterNames` |

## Decided for both

- **Voice waits for the start tone**, so nothing at the start of a call is garbled (#272, fixed on master on 30 December). The call comes later by
  the length of the tone.
- **Loudness follows faster** (30 December): the gain control no longer waits for something it takes for a voice, so noise is evened out as well. How fast
  it lowers and raises is in the settings now: 20 and 80 ms.
- **Cockpit sounds** are relative to the voice, see below.
- **Radio models:** the threshold of a saturation counts now, and each model has the `postGain` of DCS at its end. Models that players made themselves
  sound different if they use saturation.
- **Going back to 2.5.0.0** leaves everyone almost silent: the new loudness has the name of the old one, and is next to nothing there.
- **The jitter buffer** is that of master. It isn't asked while nothing waits, as in 2.5.0.0: asking made it drop what came next, such as the
  start of a call soon after another. A gap is filled in whole packets, up to the next one that waits, without the part that was silent
  already. A packet that can't be decoded only costs itself, a lock keeps somebody who leaves from freeing a decoder in use, and a packet
  number more than 400 ms away from the last one, either way, starts a new transmission instead of being filled in (#229).
- **An open microphone** doesn't fall behind: under 0.1 s of delay in 6 simulated hours with a sender whose sound card runs 0.03% fast, and
  a stall of 400 ms is made up again (#188).
- **Calls without the right key** light up the radio, with the name of the caller, as in 2.5.0.0.
- **Lobby frequencies** have no noise and no filter if the server asks for no effects there.
- **Without a position**, a caller is as loud and noisy as with the distance limit off.
- **Player ids** are Guids. Valid is any 22 characters that stand for 16 bytes, so SkyEye and DCS Olympus work. A client with another id is
  ignored, in the player list and for voice; the others and the server settings still arrive (gcask's review, 29 December).
- **Realistic TX:** every half-duplex radio (AM, FM, HAVEQUICK, SINCGARS) is silent while you talk on it, selected or in a simultaneous
  transmission. In the rebuild, HAVEQUICK could be heard until then (#29); its conference mode is for after the release. MIDS is still heard (#169).
- **MIDS tones** go by the modulation of the radio, no longer by what you last sent. That is what the rebuild did for #44.
- **Lobby frequencies** are plain numbers in MHz, such as `250.213`: `1e3` or `(248)` in the list is ignored. The rebuild
  rounds them to whole hertz (#273). The tolerance is the same: exact on the client, less than 500 Hz on the server.
- **HF noise** has no volume of its own any more.
- **External Audio** sends with a timer of .NET, and waits 200 ms before it leaves.

## Since 31 December 2026

| | What changed | Where |
|---|---|---|
| Stations (#1071) | The microphone is no longer part of the radio. Each cockpit and seat has a model of its own: the mask or microphone, and what it picks up of the cockpit. Without one it is a modern jet | `StationModels`, `StationModelFactory`, `ClientAudioProvider` |
| Cockpit sounds (#1071) | In dB from what is usual in that cockpit, measured after the microphone, and never louder than the voice. Not everybody's starts at the same place | `Ambient`, `AmbientProvider` |
| Setting for it (#1071) | A slider from -60 to 20 dB. The old value is converted when a profile is opened, and removed from the file | `ProfileSettings.TakeOverAmbientVolume` |
| Noise (#1071) | From the noise floor of each radio, and relative to how loud the voice is at the moment. It doesn't jump when a caller without a known distance talks | `ClientEffectsPipeline`, `RxRadioSpec` |
| Range (#1071) | Each radio has its own sensitivity. An ARC-210 receives 5.7 dB less than before: about 580 km instead of 300 at 251 MHz | `ReceiveDecision`, `RadioModelFactory` |
| Radio models (#1071) | Version 2 of the files. Those of version 1 that players made are converted in memory | `RadioModelFactory` |
| Terrain (#1073) | DCS finds the highest ridges in between, and ITU-R P.526 says what they cost at that frequency. LotATC still says yes or no | `DCSLineOfSight`, `P526TerrainDiffraction` |
| Versions (#1072) | `2.6.0-rc.1` for people, `2.6.0.0` for other programs | `SRSVersion`, `ReleaseChooser` |
| Auto Connect (#1061) | The rebuild did this already | |

The rebuild limits how many cockpits other players can make up (1000), as it does for their sounds. Terrain loss is the same as on master in 300,000 random
places, to within 0.000000000001 dB.

## Where the rebuild still differs

| On master | In the rebuild |
|---|---|
| A radio shows as sending although the microphone is gone | Only while the microphone works and the server answers |
| MP3, FLAC and Ogg recordings lose up to half a second at the end (read, not run) | They don't |
| With automatic gain control off, it still fades out over the first 0.09 s that somebody talks | It is off from the start |
| A recording loses its place by a moment if more sound arrives than time has passed (read, not run) | It doesn't |
| Observable settings stores | Not needed: settings are snapshots here |

## What players notice, compared with 2.5.0.0

Measured with real speech through both versions, before the changes of 30 December. With those, simulated speech is louder again: AM by 2.5 dB, FM
by 4 dB, the intercom by 3 dB and MIDS by 8 dB.

| | 2.5.0.0 | Now |
|---|---|---|
| AM and FM nearby | -22 dB | -16 dB |
| Intercom | -27 dB | -15 dB |
| At the edge of the range: voice / pauses | -63 / -63 dB | -13 / -16 dB, so mostly noise |
| Noise in the pauses, AM nearby | -37 dB | -26 dB |
| Longest range at 251 MHz | 380 km | 580 km, usually less because of the horizon |
| Speakers to microphone, on a virtual cable | 101 ms | 91 ms |
| Microphone to mixer, without noise suppression | 59 ms | 59 ms |
| Noise suppression of the microphone | 10 ms | 32 ms |

- The louder sound is intended: it was one of the reasons for the pull request.
- About 3 dB of the loudness comes from the balance: a radio in the middle is louder on both sides.
- About 5% of the random calls in our recordings are no longer heard, because of the horizon.
- Other programs are not turned down while SRS uses the microphone. This was tested on a virtual cable only.
- Flight panel programs that read the two old fields need an update.

**Not checked yet:** by ear, with a second person, with a real headset, and in DCS. Wine and Linux have only been built, not listened to.
