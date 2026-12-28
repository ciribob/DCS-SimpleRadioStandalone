# The audio pipeline of pull request 1062

gcask's draft [#1062](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1062) reworks the sound of SRS. The maintainer decided on
28 December 2026 that its logic comes before that of the rebuild. This is what came over from `067cbb37`, and where the rebuild differs
on purpose. The PR is a draft: later changes have to be compared again.

The effects of sender and receiver give **exactly the same samples** as the library built from the PR, in 20 cases: every modulation,
encryption, clipping, half and no effects, with and without gain control, weak signals, and interference between callers. What clients send over the network is unchanged: 891 recorded packets are identical to before.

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

## Where the rebuild differs from the pull request

Each of these would lose something that 2.5.0.0 can do, or was a bug.

| In the pull request | In the rebuild |
|---|---|
| A lost packet costs 240 ms with devices that read 10 ms at a time | It costs itself, 40 ms, or less if the next packet is there |
| A broken packet ends playback | It is skipped |
| A jump in the packet numbers is filled in for as long as it is | After a second it is skipped |
| What comes during a start tone is mixed on top of each other | It waits for the end of the tone, as in 2.5.0.0 |
| The new loudness replaces the old one in the settings file. 2.5.0.0 would be almost silent with it | It has its own name, `IncomingAudioAGCTargetDB` |
| The switch for background noise and the slider for HF noise do nothing | They work |
| MP3 recordings lose up to half a second at the end | They don't |
| The tones of a received call are those of what you last sent on | Those of the call (#44) |
| Someone without a position is as noisy as at the edge of the range | As if distance didn't matter |
| 200 ms of delay for speakers without low latency | 40 ms, as before |
| A radio shows as sending although the microphone is gone | Only while the microphone works and the server answers |
| A HAVEQUICK radio is silent while you talk on it (realistic TX) | It isn't (#29) |
| External Audio sends with a timer of .NET | With a multimedia timer, which is more even |
| Strong types for ids, observable settings stores | Not needed: settings are snapshots here |

## What players notice, compared with 2.5.0.0

Measured with real speech through both versions:

| | 2.5.0.0 | Now |
|---|---|---|
| AM and FM nearby | -22 dB | -16 dB |
| Intercom | -27 dB | -15 dB |
| At the edge of the range: voice / pauses | -63 / -63 dB | -13 / -16 dB, so mostly noise |
| Noise in the pauses, AM nearby | -37 dB | -26 dB |
| Speakers to microphone, on a virtual cable | 101 ms | 91 ms |
| Microphone to mixer, without noise suppression | 59 ms | 59 ms |
| Noise suppression of the microphone | 10 ms | 32 ms |

- The louder sound is intended: it was one of the reasons for the pull request.
- About 3 dB of the loudness comes from the balance: a radio in the middle is louder on both sides.
- About 5% of the random calls in our recordings are no longer heard, because of the horizon.
- Other programs are not turned down while SRS uses the microphone. This was tested on a virtual cable only.
- Flight panel programs that read the two old fields need an update.

**Not checked yet:** by ear, with a second person, with a real headset, and in DCS. Wine and Linux have only been built, not listened to.
