# Optimisation log

Memory and performance improvements spotted while testing and moving code: allocations on hot paths, copies that could be `Span<T>`/`Memory<T>`, pooling opportunities. Like bugs, they're **flagged here, not done inside a move**. Each one is done in its own PR, with a benchmark (BenchmarkDotNet) or an allocation test before and after.

Hot paths, in order of how much they matter:
1. **Per voice packet on the server:** about 25 per second per talking client, times the number of recipients.
2. **Per voice packet on the client:** decode, effects, mixing.
3. **Per audio period on the client:** capture, encode, playback callbacks (no allocation allowed at all; see the plan, 4.3).
4. **Per sync message:** client updates, radio updates. These are rare, so they matter least.

| # | Hot path | Where | What | Idea |
|---|---|---|---|---|
| 1 | Server, per packet | `Common/Network/Server/UDPVoiceRouter.cs:160` | Allocates a `List<Task>` per packet, and one send `Task` per recipient | Send synchronously from a pooled buffer (`Socket.SendTo` with a `ReadOnlySpan<byte>`), or use pooled `SocketAsyncEventArgs`/`ValueTask` sends; no per-packet list |
| 2 | Both, per packet | `Common/Models/UDPVoicePacket.cs` (encode line 97, decode lines 205–234) | A new `byte[]` for every encoded packet, and several small arrays (GUIDs, audio part, modulations, encryptions) for every decoded packet | Encode into a caller-supplied `Span<byte>` or a pooled buffer (`ArrayPool<byte>`). Decode as a `ref struct` view over the received `ReadOnlySpan<byte>`, so the fields are read in place |
| 3 | Client, per packet | `Common/Audio/Providers/ClientAudioProvider.cs:95` | A new `float[]` for every decoded Opus frame | Decode into a pooled or per-provider reusable buffer |
| 4 | Client, per packet | `DCS-SR-Client/Audio/Managers/UDPClientAudioProcessor.cs:120, 157` | A new `List` and `byte[]` per received packet in the receive decision | Becomes allocation-free once the decision is extracted into a pure function (phase 1): use a stack-allocated span or a reusable buffer |
| 5 | Server, per sync | `Common/Network/Server/ServerSync.cs` (about 10 places), `ServerState.cs` | Copies the whole client list (`new List<SRClientBase>(_clients.Values)`) for each sync broadcast | Build the snapshot once per change and share it (immutable), or serialise once and send the same bytes to every client |
| 6 | Client, per message | `Common/Network/Client/TCPClientHandler.cs` | Built a new `JsonSerializerOptions` per message | Done in `e0a06b90` (`NetworkMessage.Decode`) |
| 7 | Sync, per radio update | `RADIO_UPDATE`/`SYNC` JSON (see `DCS-SR-CommonTests/Network/Golden/radio_update.json`) | Every client sends all 11 radio slots, unused ones included (`"freq":1,"modulation":3`), plus defaults such as `"Model":""` and `"IntercomUnitId":0`. For a two-radio aircraft that's about four times the needed bytes, multiplied by every client in every `SYNC` | Leave out disabled trailing radios and default values. Needs a protocol version check, so older clients still get the full form |
| 8 | Settings on the audio path | `Common/Audio/Providers/ClientEffectsPipeline.cs` (`RefreshSettings`), `ClientTransmissionPipelineProvider.cs` (`RefreshSettings`), `GlobalSettingsStore`/`ProfileSettingsStore` (`_settingsCache`) | Each settings read is an enum-to-string key, a `ConcurrentDictionary<string, object>` lookup and an unbox. That's slow enough that the audio pipelines copy settings into fields and refresh them every 3 s, so changes take up to 3 s to apply and the refresh code is duplicated. Fix: immutable typed settings snapshots, read once per buffer, with derived objects rebuilt on `Changed` (plan section 3.2). Removes both local caches and the store's own cache | Settings redesign (phase 4) |
| 9 | Server TCP framing | `Common/Network/Server/SRSClientSession.cs` `GetNetworkMessage` | `_receiveBuffer.ToString()` after every extracted line, plus `Substring` and `Remove`, makes reading a burst of N messages O(N²) in copying. Frame on bytes with a `PipeReader` or a byte ring buffer, decode each line once (also fixes known-bugs #23/#24) | Server networking |
