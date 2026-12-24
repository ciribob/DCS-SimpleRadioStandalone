# Optimisation log

Memory and performance improvements spotted while testing and moving code: allocations on hot paths, copies that could be `Span<T>`/`Memory<T>`, pooling opportunities. Like bugs, they're **flagged here, not done inside a move**. Each one is done in its own PR, with a benchmark (BenchmarkDotNet) or an allocation test before and after.

Hot paths, in order of how much they matter:
1. **Per voice packet on the server:** about 25 per second per talking client, times the number of recipients.
2. **Per voice packet on the client:** decode, effects, mixing.
3. **Per audio period on the client:** capture, encode, playback callbacks (no allocation allowed at all; see the plan, 4.3).
4. **Per sync message:** client updates, radio updates. These are rare, so they matter least.

| # | Hot path | Where | What | Idea |
|---|---|---|---|---|
| 1 | Server, per packet | `Common/Network/Server/UDPVoiceRouter.cs:160` | Allocates a `List<Task>` per packet, and one send `Task` per recipient | Send synchronously from a pooled buffer (`Socket.SendTo` with a `ReadOnlySpan<byte>`), or use pooled `SocketAsyncEventArgs`/`ValueTask` sends; no per-packet list. **Done, the simple half**: each send is awaited in turn, which allocates nothing. For 50 listeners, one packet takes the same time as before. What is left is about 200 bytes for each listener, which isn't worth more code |
| 2 | Both, per packet | `Common/Models/UDPVoicePacket.cs` (encode line 97, decode lines 205–234) | A new `byte[]` for every encoded packet, and several small arrays (GUIDs, audio part, modulations, encryptions) for every decoded packet | Encode into a caller-supplied `Span<byte>` or a pooled buffer (`ArrayPool<byte>`). Decode as a `ref struct` view over the received `ReadOnlySpan<byte>`, so the fields are read in place |
| 3 | Client, per packet | `Common/Audio/Providers/ClientAudioProvider.cs:95` | A new `float[]` for every decoded Opus frame | Decode into a pooled or per-provider reusable buffer |
| 4 | Client, per packet | `DCS-SR-Client/Audio/Managers/UDPClientAudioProcessor.cs:120, 157` | A new `List` and `byte[]` per received packet in the receive decision | Becomes allocation-free once the decision is extracted into a pure function (phase 1): use a stack-allocated span or a reusable buffer |
| 5 | Server, per sync | `Common/Network/Server/ServerSync.cs` (about 10 places), `ServerState.cs` | Copies the whole client list (`new List<SRClientBase>(_clients.Values)`) for each sync broadcast | Build the snapshot once per change and share it (immutable), or serialise once and send the same bytes to every client |
| 6 | Client, per message | `Common/Network/Client/TCPClientHandler.cs` | Built a new `JsonSerializerOptions` per message | Done in `e0a06b90` (`NetworkMessage.Decode`) |
| 7 | Sync, per radio update | `RADIO_UPDATE`/`SYNC` JSON (see `DCS-SR-CommonTests/Network/Golden/radio_update.json`) | Every client sends all 11 radio slots, unused ones included (`"freq":1,"modulation":3`), plus defaults such as `"Model":""` and `"IntercomUnitId":0`. For a two-radio aircraft that's about four times the needed bytes, multiplied by every client in every `SYNC` | Leave out disabled trailing radios and default values. Needs a protocol version check, so older clients still get the full form |
| 8 | Settings on the audio path | `Common/Audio/Providers/ClientEffectsPipeline.cs` (`RefreshSettings`), `ClientTransmissionPipelineProvider.cs` (`RefreshSettings`), `GlobalSettingsStore`/`ProfileSettingsStore` (`_settingsCache`) | Each settings read is an enum-to-string key, a `ConcurrentDictionary<string, object>` lookup and an unbox. That's slow enough that the audio pipelines copy settings into fields and refresh them every 3 s, so changes take up to 3 s to apply and the refresh code is duplicated. Fix: immutable typed settings snapshots, read once per buffer, with derived objects rebuilt on `Changed` (plan section 3.2). Removes both local caches and the store's own cache | Settings redesign (phase 4) **Done:** the typed settings are read once per buffer, and a change applies to the next one. |
| 9 | Server TCP framing | `Common/Network/Server/SRSClientSession.cs` `GetNetworkMessage` | `_receiveBuffer.ToString()` after every extracted line, plus `Substring` and `Remove`, makes reading a burst of N messages O(N²) in copying. Frame on bytes with a `PipeReader` or a byte ring buffer, decode each line once (also fixes known-bugs #23/#24) | Server networking |
| 10 | UDP messages from other programs | DCS game window, line of sight, LotATC, VAICOM and command listeners | Built a new `JsonSerializerOptions` per message, which rebuilds the type metadata each time | Done: one shared instance per adapter |
| 11 | Microphone, per sample | `SRS.Client.Core/Voice/Microphone.cs` (was `AudioManager.WasapiCaptureOnDataAvailable`) | Every sample went through a `Queue<short>` one at a time, and voice detection copied each frame twice more | Done: whole spans are copied into the frame. Still allocated per 40 ms: the resampled buffer, the encoded packet, its lists and arrays |
| 12 | Speakers, delay | `VoiceDevices.OutputBuffer` | 40 ms of sound is ready ahead of time. Measured over a virtual cable: 80 ms costs about 45 ms more than 40, and 20 ms saves about 10 | Try 20 ms on real computers with DCS running. It had no gaps here, but nothing else was running |
| 13 | Voice, delay | From `Microphone.Add` to `VoiceMixer.Output` | It was 106 to 127 ms. 50 ms of that was noise suppression, 40 on the microphone and 10 on the receiving side | **Done**: 51 to 80 ms without noise suppression, and 20 more with it. The spread comes from small hiccups when a transmission starts. What is left is the 40 ms frame and about 10 for the sound device. Frames of 20 ms would save 20 more, but double the packets, and other SRS versions have to understand them |
| 14 | Microphone, per buffer | `EventDrivenResampler` (`SRS.Audio.Devices.Wasapi`) | Three new arrays every 10 ms | Done: one array is kept and handed out as a span |
| 15 | Voice, delay after a hiccup | `JitterBufferProviderInterface` | When packets come late once, everything after that plays later for the rest of the transmission: 190 ms instead of 40 after a hiccup of 150 ms in a simulation. The next transmission is on time again | **Open, as in 2.4.1.0.** Shortening the pauses between words (`CatchUp`, commit `d8c6081d`) brought it back, but it took 150 lines of tuned rules, only helped after 3 seconds of talking, and made connections that stall often worse. Removed; it can come back from there |
| 16 | Keys, delay of push-to-talk | `KeyListener` | Keys are read every 40 ms, so push-to-talk starts up to 40 ms late, 20 on average. Every device is now read once each time instead of once per binding, so reading every 10 ms would cost little | Idea: also changes the delays in the profile by a few ms |
| 17 | Overlays | `OverlayBrushConverter` | Every light and text got a new brush every 80 ms, about 25 for each radio, and everything was set again even if nothing had changed | **Done**: views only hear about changes |

## Looked at and left alone (24 December 2026)

Measured per 40 ms of voice:

- **The client allocates about 40 KB for each person talking**, 1 MB per second. Most of it comes from the chain of effects, which is
  built anew for every buffer. It is short-lived, which is what the garbage collector is good at.
  Avoiding it means rewriting the effects, which have to sound the same.
- **The microphone and nobody talking:** the encoder allocates 109 bytes, which is the packet itself, and an idle mixer nothing.
- **Reading a voice packet** (#2 above) allocates 520 bytes. A pooled packet would save that, and somebody would have to give it back.
