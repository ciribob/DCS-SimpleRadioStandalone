# Where the sound differs from 2.5.0.0

> **Out of date since 28 December 2026.** The sound is now that of [pull request 1062](pull-request-1062.md). This describes the version
> before, `dae0546b`.

For deciding what to keep. The aim for a first release is to sound like 2.5.0.0, so each difference needs a reason. Nobody has judged any of
this by ear yet. The numbers are from simulations with the code of both versions, 25 December 2026.

## The same

Decoding and encoding (Opus, 40 ms), radio models, filters, clipping, background and encryption noise, tones and their volumes, volume
and balance, range and terrain losses, mixing and the final limit, microphone boost, voice activation, push-to-talk delays, and the 40 ms
of sound the speakers have ready. The recordings in `RadioEffectsTests` and `ReceivedVoiceTests` compare most of it sample by sample.

**Back to 2.5.0.0 since 25 December:** lost packets and the end of a transmission (#85, #87, see below), and how the voice catches up after a hiccup, or when the sender's sound card runs faster (#188). After a
stall of 400 ms both versions stay 0.4 s late for 10 to 40 s and are back to 0.08 s after that. Both can leave out 40 ms in the middle of a word when they
catch up (#86).

## Different

| | 2.5.0.0 | Now | Suggestion |
|---|---|---|---|
| **C. Noise suppression of the microphone** (#82) | Frames of 40 ms, which also delay the voice when it is off | Frames of 10 ms, as Speex is made for. The voice arrives 30 to 40 ms earlier. The remaining noise can sound a little different | Keep, after comparing with a real headset |
| **D. Incoming volume control and noise suppression** (#81) | Works on whatever the sound device asks for, so some devices click | Works on whole packets. 10 ms less delay when both are off | Keep |
| **E. After a time without speakers** (#76, #196) | Silence until reconnecting | The default speakers take over, and old sound is dropped | Keep |
| **F. MIDS tones** (#44) | Those of a normal radio, unless the player last sent on MIDS | No start tone and the MIDS end tone, as before August 2025 | Decided: keep |
| **G. Two FM callers with interference** (#158) | The farther one is heard | The nearer one | Decided |
| **H. Which radio plays a call that two receive** (#30) | The lowest numbered, even if it is muted | The selected one, then an audible one | Decided |
| **I. HAVEQUICK with realistic TX** (#29) | Deaf while sending, but not in a simultaneous transmission | Hears one other in both. More are garbled if realistic RX interference is on | Decided |
| **J. Guard** (#10) | Any modulation | That of its radio; HAVEQUICK radios also hear AM | Decided |
| **K. HF and VHF sent together** (#28) | VHF is heard through terrain | It isn't | Keep |
| **L. Changed effect settings** (#15) | After 3 to 5 s | At once | Keep |
| **M. Cockpit sounds** (#43) | Skip a few samples where they repeat | They don't | Keep: hardly audible |
| **N. Several packets waiting to be sent** | Newest first | In order | Keep |

## After the release: lost packets

**What is wrong now, as in 2.5.0.0.** When a packet is missing, the next one plays at once. Everything after it comes 40 ms earlier, with a jump, and what
was waiting for late packets is used up. Once nothing is waiting, each lost packet leaves a hole, even of only 10 ms. The radio takes
a hole for the end of the transmission, so it plays the end tone and then the start tone in the middle of a sentence. In a simulation with 5% of the packets lost, 15 s of speech had 92 empty moments of 10 ms. On a very uneven
connection (packets up to 120 ms late, none lost) half a minute has about 25 of them, and 0.6 s of speech is never heard.

**What worked.** From 22 to 25 December the rebuild left the place of a lost packet empty instead. In the same simulation there were no empty moments. The code
is in git, at `d18b59cc`:

```sh
git show d18b59cc:src/SRS.Audio/Receiving/MissingPackets.cs
git diff d18b59cc -- src/SRS.Audio/Receiving src/SRS.Audio/ThirdParty/Speex src/SRS.Client.Core/Voice/Microphone.cs tests/SRS.Audio.Tests
```

1. **Fill the gap (#85).** The packet numbers say how much is missing. Put in silence in steps of 10 ms, so that a packet that is only late can still be used.
   The last 10 ms before the gap fade out backwards, and the first 5 ms after it fade in, so nothing clicks.
2. **Wait before the end tone (#87).** A transmission only ends after 80 ms without sound. The price is that every end tone comes 80 ms later, and with interference on, an FM
   caller who was suppressed is heard 80 ms later.
3. **Leave alone what isn't a lost packet.** A gap over 200 ms means the radio was on another frequency or out of range.

**What to watch out for.** Both of these went wrong the first time:

- **#126:** some programs may skip numbers without losing anything. Noticing that by comparing numbers with a clock switched the filling off for nearly everybody. Counting
  worked: eight packets in a row that each skip one.
- **#127:** our own voice (mic output and recordings) has no lost packets. A gap there only means that we talked on another radio, so it must not be filled.

**Worth trying as well.** Opus can hide a lost packet by itself: decoding nothing gives 40 ms that continue the voice, which should sound better than silence. SRS never tried it. It would
have to happen when the gap is noticed, not when the next packet is decoded.

**How to decide.** Two people on bad Wi-Fi, with both ways, and someone listening to whether the later end tone bothers them. The tests to turn around are
`ALostPacketUsesUpWhatIsWaiting` and `ALostPacketPlaysTheTones`.

## Other ideas for later

- **Catch up only in quiet moments (#86, #188).** The delay would go away as fast, without cutting words, unless somebody never pauses. It needs a listening test.
- **#203:** hearing someone on a radio they haven't used for an hour stops all sound for a moment, in both versions. Skipping to their newest packet
  instead of stepping there would end that.
- **#204:** on lobby frequencies without effects the volume knob does nothing, in both versions.
- **#83:** one decoder for each sender and radio, instead of one for each sender.
