# Where the sound differs from 2.5.0.0

For deciding what to keep. The aim for a first release is to sound like 2.5.0.0, so each difference needs a reason. Nobody has judged any of
this by ear yet. The numbers are from simulations with the code of both versions, 25 December 2026.

## The same

Decoding and encoding (Opus, 40 ms), radio models, filters, clipping, background and encryption noise, tones and their volumes, volume
and balance, range and terrain losses, mixing and the final limit, microphone boost, voice activation, push-to-talk delays, and the 40 ms
of sound the speakers have ready. The recordings in `RadioEffectsTests` and `ReceivedVoiceTests` compare most of it sample by sample.

**Back to 2.5.0.0 since 25 December:** how the voice catches up after a hiccup, or when the sender's sound card runs faster (#188). After a
stall of 400 ms both versions stay 0.4 s late for 10 to 40 s and are back to 0.08 s after that. Both can leave out 40 ms in the middle of a word when they
catch up (#86).

## Different

| | 2.5.0.0 | Now | Suggestion |
|---|---|---|---|
| **A. Lost packets** (#85, #126) | The next packet plays at once, or there is a hole. With 5% lost, 15 s of speech had 92 empty moments of 10 ms, each of which can play the end and the start tone | 40 ms of silence, faded in and out, and none of those moments. The first 5 ms after every break are also faded in | **The one to decide.** It is the biggest change in the pipeline. I'd keep it, because the tones in the middle of a sentence are what people complain about, but going back is easy |
| **B. End of a transmission** (#87) | The end tone comes at once | 80 ms later, with background noise until then. It has to wait whether another packet comes | Belongs to A: keep or undo both |
| **C. Noise suppression of the microphone** (#82) | Frames of 40 ms, which also delay the voice when it is off | Frames of 10 ms, as Speex is made for. The voice arrives 30 to 40 ms earlier. The remaining noise can sound a little different | Keep, after comparing with a real headset |
| **D. Incoming volume control and noise suppression** (#81) | Works on whatever the sound device asks for, so some devices click | Works on whole packets. 10 ms less delay when both are off | Keep |
| **E. After a time without speakers** (#76, #196) | Silence until reconnecting | The default speakers take over, and old sound is dropped | Keep |
| **F. MIDS tones** (#44) | Those of a normal radio, unless the player last sent on MIDS | No start tone and the MIDS end tone, as before August 2025 | Keep, or ask the MIDS users |
| **G. Two FM callers with interference** (#158) | The farther one is heard | The nearer one | Decided |
| **H. Which radio plays a call that two receive** (#30) | The lowest numbered, even if it is muted | The selected one, then an audible one | Decided |
| **I. HAVEQUICK with realistic TX** (#29) | Deaf while sending | Hears while sending | Decided |
| **J. Guard** (#10) | Any modulation | That of its radio; HAVEQUICK radios also hear AM | Decided |
| **K. HF and VHF sent together** (#28) | VHF is heard through terrain | It isn't | Keep |
| **L. Changed effect settings** (#15) | After 3 to 5 s | At once | Keep |
| **M. Cockpit sounds** (#43) | Skip a few samples where they repeat | They don't | Keep: hardly audible |
| **N. Several packets waiting to be sent** | Newest first | In order | Keep |

## Ideas for later, not in the code

- **Catch up only in quiet moments.** The delay would go away as fast, without cutting words, unless somebody never pauses. It needs a listening test.
- **#203:** hearing someone on a radio they haven't used for an hour stops all sound for a moment, in both versions. Skipping to their newest packet
  instead of stepping there would end that.
- **#204:** on lobby frequencies without effects the volume knob does nothing, in both versions.
- **#83:** one decoder for each sender and radio, instead of one for each sender.

## How to undo A and B

`MissingPackets` has all of it. `VoiceJitterBuffer.Fill` returning 0 undoes A, and leaving out `PlayEnd` in `Read` undoes B.
`LatePacketsTests` says what changes with it.
