# SRS Wire Protocol

This document describes the wire protocol between SRS clients and the SRS server.

It covers:

- the **TCP control socket**: connection state, metadata, radio state, server settings
- the **UDP voice socket**: liveness, voice packet layout, forwarding and relaying

It does **not** cover the auxiliary integrations (HTTP client export, the client WebSocket
command listener, LotATC/VAICOM exports, or the DCS-internal Lua/UDP interfaces).

Reference implementation:

| Area | File |
| --- | --- |
| TCP envelope | `Common/Models/NetworkMessage.cs` |
| TCP client | `Common/Network/Client/TCPClientHandler.cs` |
| TCP server | `Common/Network/Server/ServerSync.cs`, `Common/Network/Server/SRSClientSession.cs` |
| UDP packet | `Common/Models/UDPVoicePacket.cs` |
| UDP server router | `Common/Network/Server/UDPVoiceRouter.cs` |
| UDP client | `Common/Network/Client/UDPVoiceHandler.cs` |
| Client state | `Common/Models/Player/` |
| Constants | `Common/Constants.cs` |

## 1. Transport and ports

SRS uses two sockets on the same port number:

| Channel | Transport | Default port | Purpose |
| --- | --- | --- | --- |
| Control | TCP | `5002` | JSON session and state messages |
| Voice | UDP | `5002` | liveness ping and Opus voice packets |

The port is the server setting `SERVER_PORT` (default `5002`). The server binds TCP to all
interfaces and UDP to `SERVER_IP` (default `0.0.0.0`).

There is no TLS and no connection authentication. The optional External AWACS Mode password
is application-level only and is sent in clear text. Treat the protocol as suitable for
trusted networks and public game servers, not for secrets.

All multi-byte binary fields are **little-endian** (the implementations use `BitConverter`
on the supported x64 platforms). TCP text is UTF-8.

## 2. Versioning and compatibility

Every TCP message carries a `Version` string, for example `"2.4.1.0"`. It is a .NET
`System.Version`-style string and is overwritten by `NetworkMessage.Encode()` on send, so it
always identifies the sender's build.

The minimum accepted protocol version is:

```text
1.9.0.0
```

Behavior:

- If a client's first message has no `Version`, the server closes the connection.
- If the client version is below the minimum, the server sends `VERSION_MISMATCH` and closes.
- If the server's `SYNC` has no `Version`, or is below the minimum, the client disconnects.
- There is no feature negotiation beyond the version check.
- Unknown JSON properties are ignored; missing properties take their default values.
- JSON property names are case-sensitive.
- The UDP layout is not negotiated. Treat it as a fixed contract for a given protocol version.

## 3. TCP control socket

### 3.1 Framing

One TCP connection carries the control session.

- Each message is exactly one JSON object encoded as UTF-8.
- Each message is terminated by a single newline (`\n`, byte `0x0A`).
- There is no length prefix and no other delimiter.
- The server buffers received bytes and splits on `\n`, so several messages may arrive in one
  TCP segment and one message may span several segments.
- The client reads the server stream line by line.
- The serialized JSON is compact (no pretty-printing).
- Property order is not significant.

`NetworkMessage.Encode()` serializes with:

- `IncludeFields = true`
- null properties omitted
- enums written as numbers
- no naming policy, so property names keep their declared casing (`Client`, `MsgType`, ...)
- public fields keep their declared casing (`ambient`, `radios`, `enc`, `freq`, ...)

### 3.2 Envelope

`NetworkMessage` is the top-level object:

| Property | Type | Notes |
| --- | --- | --- |
| `Client` | object | a single client state; omitted when not applicable |
| `MsgType` | number | message type, see below |
| `Clients` | array | client list, used by `SYNC` |
| `ServerSettings` | object | string-to-string dictionary |
| `ExternalAWACSModePassword` | string | only for EAM authentication |
| `Version` | string | sender's version; always present |

### 3.3 Message types

`MsgType` is serialized as a number. The current values are:

| Value | Name | Direction | Meaning |
| --- | --- | --- | --- |
| 0 | `UPDATE` | both | metadata update, no radio state |
| 1 | `PING` | reserved | currently a no-op on both sides |
| 2 | `SYNC` | both | handshake / full client-list snapshot |
| 3 | `RADIO_UPDATE` | both | full update including radio state |
| 4 | `SERVER_SETTINGS` | server to client | settings broadcast |
| 5 | `CLIENT_DISCONNECT` | server to client | a client left |
| 6 | `VERSION_MISMATCH` | server to client | incompatible version |
| 7 | `EXTERNAL_AWACS_MODE_PASSWORD` | both | EAM authentication request/response |
| 8 | `EXTERNAL_AWACS_MODE_DISCONNECT` | client to server | leave EAM |
| 9 | `GATEWAY_CLIENT_FULL_UPDATE` | client to server | gateway: full update for a proxied client |
| 10 | `GATEWAY_CLIENT_METADATA_UPDATE` | client to server | gateway: metadata update for a proxied client |
| 11 | `GATEWAY_CLIENT_DISCONNECT` | client to server | gateway: a proxied client left |

New values may be added. Receivers should ignore unknown message types.

### 3.4 Client state schema

`SRClientBase` is the per-client object used by `Client`, `Clients[]`, `UPDATE`,
`RADIO_UPDATE`, and `CLIENT_DISCONNECT`.

| Property | Type | Notes |
| --- | --- | --- |
| `ClientGuid` | string | client identity, 22-character ShortGuid |
| `Name` | string | display name |
| `Coalition` | number | `0` spectator, `1` red, `2` blue |
| `AllowRecord` | boolean | whether the client permits recording |
| `Seat` | number | seat index |
| `RadioInfo` | object / null | radio state; omitted from `UPDATE` |
| `LatLngPosition` | object | position |
| `Gateway` | boolean | receives all forwarded voice |
| `DISEntityId` | number | DIS entity id, `-1` when unknown |
| `GatewayClient` | boolean | client is proxied by a gateway; excluded from UDP forwarding |

Local-only fields are not serialized: `Muted`, `VoipPort`, `LineOfSightLoss`,
`TransmittingFrequency`, `LastTransmissionReceived`, `ClientSession`, `AllowRecordingStatus`.

`RadioInfo` is a `PlayerRadioInfoBase`:

| Field | Type | Notes |
| --- | --- | --- |
| `ambient` | object | `{ "abType": string, "vol": number }` |
| `iff` | object | transponder state |
| `radios` | array | always 11 entries |
| `unit` | string | DCS unit type, for example `FA-18C_hornet` |
| `unitId` | number | DCS unit id |

`radios[0]` is the intercom; `radios[1..10]` are the ten radios (`Constants.MAX_RADIOS = 11`).

Each radio is a `RadioBase`:

| Field | Type | Notes |
| --- | --- | --- |
| `IntercomUnitId` | number | target unit for intercom/instructor mode; `0` = none |
| `Model` | string | radio model name, lower-case alphanumeric, max 32 characters |
| `Name` | string | radio display name, lower-case alphanumeric, max 32 characters |
| `enc` | boolean | encryption enabled |
| `encKey` | number | encryption key byte; `0` = none |
| `freq` | number | primary frequency in Hz |
| `modulation` | number | `Modulation` enum, see below |
| `retransmit` | boolean | this radio may relay received voice |
| `secFreq` | number | guard/secondary frequency in Hz |

Defaults for an unused radio are `freq = 1`, `secFreq = 1`, `modulation = 3` (`DISABLED`).

`iff` is a `Transponder`:

| Field | Type | Notes |
| --- | --- | --- |
| `control` | number | `0` cockpit, `1` overlay, `2` disabled |
| `mic` | number | mode 1 mic setting, `-1` = off |
| `mode1` | number | mode 1 code, `-1` = off |
| `mode2` | number | mode 2 code, `-1` = off |
| `mode3` | number | mode 3 code, `-1` = off |
| `mode4` | boolean | mode 4 on/off |
| `status` | number | `0` off, `1` normal, `2` ident |

`LatLngPosition` has `lat`, `lng`, and `alt`. Values are rounded to five decimal places;
zero stays zero.

`Modulation` values:

| Value | Name |
| --- | --- |
| 0 | `AM` |
| 1 | `FM` |
| 2 | `INTERCOM` |
| 3 | `DISABLED` |
| 4 | `HAVEQUICK` |
| 5 | `SATCOM` |
| 6 | `MIDS` |
| 7 | `SINCGARS` |

Frequencies are always in **Hz**, not MHz. For example, 251 MHz is `251000000`.

Example client object, as sent in the client's initial `SYNC` (the `radios` array is
abbreviated to two entries; a real message always contains 11):

```json
{
  "Client": {
    "ClientGuid": "ufYS_WlLVkmFPjqCgxz6GA",
    "Name": "Test Pilot",
    "Coalition": 2,
    "AllowRecord": true,
    "Seat": 1,
    "RadioInfo": {
      "ambient": { "abType": "FA18", "vol": 0.5 },
      "iff": { "control": 2, "mic": -1, "mode1": -1, "mode2": -1, "mode3": -1, "mode4": false, "status": 0 },
      "radios": [
        { "IntercomUnitId": 0, "Model": "", "Name": "", "enc": false, "encKey": 0, "freq": 1, "modulation": 2, "retransmit": false, "secFreq": 1 },
        { "IntercomUnitId": 3, "Model": "arc210", "Name": "comm1", "enc": true, "encKey": 7, "freq": 251000000, "modulation": 0, "retransmit": false, "secFreq": 121500000 }
      ],
      "unit": "FA-18C_hornet",
      "unitId": 42
    },
    "LatLngPosition": { "alt": 1234.56789, "lat": 50.12346, "lng": -0.98765 },
    "Gateway": false,
    "DISEntityId": 123,
    "GatewayClient": false
  },
  "MsgType": 2,
  "Version": "2.4.1.0"
}
```

### 3.5 Server settings

`ServerSettings` is a `Dictionary<string, string>` sent in `SYNC` and `SERVER_SETTINGS`.
Keys are `ServerSettingsKeys` enum names. Values are strings and are interpreted by key:

- booleans are `"true"`/`"false"` or `"True"`/`"False"` and are parsed case-insensitively
- frequencies are comma-separated **MHz** values, for example `"248.22,120.3"`
- `SERVER_PRESETS` and `SERVER_EAM_RADIO_PRESET` are JSON documents encoded as strings

A key that is absent from the dictionary falls back to the same built-in default on the
client that the server uses.

The dictionary contains the server's `General Settings` section plus the two preset
documents. It does **not** contain the bind address, port, HTTP server settings, or the
External AWACS Mode passwords.

Settings that affect protocol behavior:

| Key | Meaning |
| --- | --- |
| `COALITION_AUDIO_SECURITY` | only forward voice between clients of the same coalition |
| `SPECTATORS_AUDIO_DISABLED` | do not forward voice from coalition `0` clients |
| `STRICT_RADIO_ENCRYPTION` | require matching encryption keys; unencrypted voice no longer matches encrypted radios |
| `RETRANSMISSION_NODE_LIMIT` | maximum relay hop count; `0` disables relaying |
| `GLOBAL_LOBBY_FREQUENCIES` | frequencies delivered to everyone, bypassing radio/coalition checks |
| `TEST_FREQUENCIES` | frequencies echoed back to the sender |
| `DISTANCE_ENABLED` | client applies distance loss to received audio |
| `LOS_ENABLED` | client applies line-of-sight loss to received audio |
| `ALLOW_RADIO_ENCRYPTION` | whether clients may use radio encryption |
| `IRL_RADIO_TX` | client models half-duplex transmit blocking |
| `IRL_RADIO_RX_INTERFERENCE` | client mixes interference from simultaneous transmissions |
| `SHOW_TRANSMITTER_NAME` | client may display transmitter names |
| `RADIO_EFFECT_OVERRIDE` | client applies radio audio effects |
| `SERVER_PRESETS_ENABLED` | server includes channel presets in `SERVER_PRESETS` |
| `SERVER_EAM_RADIO_PRESET_ENABLED` | server includes custom EAM radios in `SERVER_EAM_RADIO_PRESET` |

### 3.6 Session lifecycle

1. The client opens the TCP control connection and sends `SYNC`.
2. The server validates `Version` and registers the client by `ClientGuid`.
3. The server replies with `SYNC` to that session:
   - `Clients`: all known clients, including the newly registered one
   - `ServerSettings`: the settings dictionary
   - `Version`: the server version
4. The server broadcasts a `RADIO_UPDATE` for the new client to every session, including the
   new one.
5. The session is then in steady state.

Steady state:

- The client sends `UPDATE` when metadata changes, or at least every 180 seconds
  (`Constants.CLIENT_UPDATE_INTERVAL_LIMIT`).
- The client sends `RADIO_UPDATE` when radio state changes, or at least every 180 seconds.
- The server broadcasts `UPDATE` or `RADIO_UPDATE` when the corresponding state changed, or
  when its own refresh threshold (175 seconds) is reached.
- The server may send a full `RADIO_UPDATE` in response to an `UPDATE` if the full radio state
  has become stale.
- There is no application-level TCP heartbeat. TCP keepalive is enabled. The client also
  disconnects itself if it has sent nothing for its idle timeout (default 600 seconds).
- A server disconnect removes the client and broadcasts `CLIENT_DISCONNECT` to the other
  sessions, with the departed client's `Client` object.
- A reconnecting client should use the same `ClientGuid` to remain the same identity.

### 3.7 External AWACS Mode

External AWACS Mode (EAM) lets a client join a coalition with a password instead of DCS.

1. The client sends `EXTERNAL_AWACS_MODE_PASSWORD` with:
   - `Client.Name` set to the requested name
   - `ExternalAWACSModePassword` set to the password
2. The server checks the password:
   - blue password -> `Coalition = 2`
   - red password -> `Coalition = 1`
   - EAM disabled or wrong/empty password -> `Coalition = 0`
3. The server updates the stored client, broadcasts an `UPDATE` with the new coalition and
   name, and replies to the requesting session with
   `EXTERNAL_AWACS_MODE_PASSWORD` and `Client.Coalition` set to the result.
4. `Coalition = 0` means failure or EAM disabled. `1` and `2` mean success.
5. `EXTERNAL_AWACS_MODE_DISCONNECT` resets the client to coalition `0`, clears its name, and
   broadcasts a `RADIO_UPDATE` with an empty radio state to the other sessions.

### 3.8 Gateway clients

A connected client can act as a gateway for other clients (for example a relay or bridge).

- It sends `GATEWAY_CLIENT_FULL_UPDATE` or `GATEWAY_CLIENT_METADATA_UPDATE` with the proxied
  client's `Client` object and `Client.GatewayClient = true`.
- The server creates or updates that client and broadcasts a normal `RADIO_UPDATE` or `UPDATE`
  for it.
- `GATEWAY_CLIENT_DISCONNECT` removes one proxied client.
- When the gateway's own TCP session closes, the server removes all clients that session
  proxied and broadcasts `CLIENT_DISCONNECT` for each.
- Gateway clients do not receive UDP voice (`GatewayClient = true` is skipped by the router).
- A client with `Gateway = true` receives all voice the server forwards.

### 3.9 Error handling

- Malformed JSON lines are dropped. The server logs at trace level; the client counts
  consecutive decode failures and disconnects after more than five.
- A client connecting from a banned IP is disconnected immediately.
- A server session with more than 50 MB of pending send data is disconnected as too slow.
- A missing or invalid `Version` prevents session registration.

## 4. UDP voice socket

### 4.1 Liveness and NAT discovery

The client uses a UDP socket connected to the server's voice endpoint. On Windows, SRS also
enables NAT traversal on the socket.

Liveness uses a fixed-size packet containing only the client GUID:

- Exactly **22 bytes** of ASCII `ClientGuid` (a ShortGuid).
- The client sends it as soon as the voice handler starts (after the TCP connection is
  established), then every **15 seconds**.
- The server treats any exactly-22-byte datagram as a ping:
  - it uses the GUID to find the registered client
  - it records the datagram's source endpoint as the client's voice endpoint
  - it echoes the same 22 bytes back to the source endpoint
- A ping is echoed even if the GUID is unknown, but the endpoint is only recorded for a known,
  TCP-registered client.
- The client becomes `Ready` when it receives a 22-byte response. It sends no voice packets
  until then.
- If the client receives nothing for **42 seconds**, it recreates the UDP socket and starts
  pinging again.
- Any received UDP datagram counts as a heartbeat and resets the 42-second timer.

The server also learns or refreshes a client's voice endpoint from the trailing GUID of any
voice packet it receives.

### 4.2 Voice packet layout

A voice datagram has this layout. All offsets are from the start of the datagram.

| Offset | Size | Type | Field |
| --- | --- | --- | --- |
| 0 | 2 | `uint16` | `PacketLength`: total datagram length |
| 2 | 2 | `uint16` | `AudioPart1Length`: length of the Opus payload |
| 4 | 2 | `uint16` | `FrequencyPartLength`: bytes used by the frequency segment |
| 6 | `AudioPart1Length` | bytes | Opus audio payload |
| 6 + `AudioPart1Length` | `FrequencyPartLength` | repeated | frequency segments, 10 bytes each |
| 6 + `AudioPart1Length` + `FrequencyPartLength` | 4 | `uint32` | `UnitId` |
| 10 + `AudioPart1Length` + `FrequencyPartLength` | 8 | `uint64` | `PacketNumber` |
| 18 + `AudioPart1Length` + `FrequencyPartLength` | 1 | `uint8` | `RetransmissionCount` |
| 19 + `AudioPart1Length` + `FrequencyPartLength` | 22 | ASCII | transmission GUID (original sender) |
| 41 + `AudioPart1Length` + `FrequencyPartLength` | 22 | ASCII | client GUID (sender of this datagram) |

Each frequency segment is:

| Offset within segment | Size | Type | Field |
| --- | --- | --- | --- |
| 0 | 8 | `double` | frequency in Hz |
| 8 | 1 | `uint8` | modulation |
| 9 | 1 | `uint8` | encryption key (`0` = none) |

The frequency segment count is `FrequencyPartLength / 10`.

The fixed trailer is 57 bytes:

```text
4 (unit id) + 8 (packet number) + 1 (retransmission count) + 22 (transmission GUID) + 22 (client GUID)
```

Total size:

```text
6 + AudioPart1Length + FrequencyPartLength + 57
```

A voice datagram is always **longer than 22 bytes**. Clients only process datagrams at least
73 bytes long, which is the minimum with one frequency segment and no audio:

```text
6 header + 0 audio + 10 frequency + 57 trailer = 73
```

`PacketLength` is redundant with the datagram size. The current decoder does not validate it,
but new implementations should set it correctly and may validate it.

### 4.3 Field semantics

`PacketNumber`

- 64-bit sequence number, starting at `1` for a client session and incrementing per voice
  frame.
- Preserved when a packet is relayed.
- Used by receivers for ordering and jitter handling.

`UnitId`

- 32-bit DCS unit id of the transmitter.
- Used for intercom matching.
- A relay rewrites it to the relay's own unit id.

`RetransmissionCount`

- `0` for an original transmission.
- Incremented by each relaying client.
- The server drops packets with `RetransmissionCount > RETRANSMISSION_NODE_LIMIT`.
- The default limit is `0`, which disables relaying.

GUIDs

- Both GUIDs are 22 ASCII characters, no terminator.
- ShortGuid encoding: base64 of the 16 GUID bytes, `/` replaced by `_`, `+` replaced by `-`,
  truncated to 22 characters.
- The **last 22 bytes** identify the sender of this datagram. The server uses this to look up
  the client, and it changes when a packet is relayed.
- The **transmission GUID** before it identifies the original transmitter and stays constant
  across relays. Receivers use it to group audio from the same transmission.

Frequency segment

- Frequency is a `double` in Hz.
- Modulation is one of the `Modulation` values in section 3.4.
- Encryption is the key byte; `0` means unencrypted.
- A packet may carry several frequencies, one per radio used for simultaneous transmission.
- A radio matches a frequency when the absolute difference is less than **500 Hz**
  (`RadioBase.FreqCloseEnough`). Two cases are checked:
  - primary frequency: `radio.freq` within 500 Hz, the radio frequency is above 10 kHz, and
    `radio.modulation` equals the packet modulation;
  - guard/secondary frequency: `radio.secFreq` within 500 Hz and above 10 kHz. Guard matching
    does **not** compare modulation, so any modulation can be heard on a guard frequency.
- Radios with modulation `DISABLED` never match.

Audio

- `AudioPart1Bytes` is an Opus packet.
- The microphone is encoded as 16 kHz mono with `Application.Voip`, in 40 ms frames
  (640 samples).
- Playback is decoded at 48 kHz mono.
- There is no per-packet codec negotiation or codec identifier in the datagram.

### 4.4 Server forwarding

For a voice datagram (`length > 22`), the server:

1. Reads the trailing 22-byte GUID and looks up the sender.
2. Ignores the packet if the sender is unknown.
3. Updates the sender's voice endpoint, unless it is a `GatewayClient`.
4. Drops the packet if the sender is muted, or if `SPECTATORS_AUDIO_DISABLED` is set and the
   sender's coalition is `0`.
5. Decodes the packet and applies the relay hop limit.
6. Builds the recipient set and forwards the **original datagram bytes unchanged**.
   `PacketNumber`, GUIDs, audio, and `RetransmissionCount` are not rewritten.

Recipient selection, per connected client other than the sender:

- Skip clients with no known voice endpoint.
- Skip `GatewayClient` clients.
- If any transmitted frequency is within 500 Hz of a `GLOBAL_LOBBY_FREQUENCIES` value, send to
  the client, bypassing coalition and radio checks.
- Otherwise, if `Gateway = true`, send the packet.
- Otherwise, if `COALITION_AUDIO_SECURITY` is enabled and the coalitions differ, skip.
- Otherwise, send if any transmitted frequency can be heard by one of the recipient's radios
  (see section 4.3) and is decryptable:
  - the receiving radio's effective key equals the packet key, where an unencrypted radio has
    effective key `0`; or
  - the packet is unencrypted (`0`) and `STRICT_RADIO_ENCRYPTION` is disabled.
- Intercom transmissions (both sides `INTERCOM` modulation) match only when the sender's
  `UnitId` equals the recipient's `unitId`, or equals a receiving radio's `IntercomUnitId`.

Test frequencies:

- If the sender transmits on a `TEST_FREQUENCIES` value, the server echoes the packet back to
  the sender's own endpoint, so the client can hear its own transmission.

If no recipient matches, nothing is sent.

### 4.5 Client-side relaying

A client with a receiving radio where `retransmit = true` can relay a received packet:

- It ignores its own transmissions for relay purposes (`Guid == own GUID`).
- It only relays packets it can decrypt, and only if they were not received on a guard
  frequency and not on a global lobby frequency.
- It skips a packet whose `RetransmissionCount` already exceeds the server's hop limit.
- It builds a new packet with:
  - its own GUID as the datagram sender
  - the original transmission GUID preserved
  - the same `PacketNumber` and audio
  - the relay radio's frequency and modulation, and its key byte (`encKey` when `enc` is set,
    otherwise `0`)
  - its own `UnitId`
  - `RetransmissionCount + 1`
- It sends the new packet back to the server, which forwards it to any newly matching
  recipients. If the incremented count exceeds the hop limit, the server drops it.

This allows radio retransmission through intermediate clients while bounding loops with the
hop count.

## 5. Timing and limits

| Item | Value |
| --- | --- |
| Default control/voice port | `5002` |
| UDP ping interval | 15 s |
| UDP silence timeout | 42 s |
| TCP connect timeout | 10 s |
| TCP keepalive | enabled |
| Client idle timeout | 600 s (default) |
| Client state update interval | 180 s |
| Server refresh threshold | 175 s |
| Maximum radios per client | 11 (index 0 intercom + 10 radios) |
| Microphone audio | 16 kHz mono, 40 ms frames |
| Playback audio | 48 kHz mono, 40 ms frames |
| Frequency match tolerance | < 500 Hz |
| Default relay hop limit | 0 (relaying disabled) |
| Slow-client send buffer limit | 50 MB |

## 6. Worked UDP example

This is the 79-byte packet from `DCS-SR-CommonTests/Network/UDPVoicePacketTests.cs`
(`EncodeInitialVoicePacket`):

- one frequency: 100 Hz
- modulation `4` (HAVEQUICK)
- encryption `0`
- unit id `1`
- packet number `1`
- retransmission count `4`
- both GUIDs: `ufYS_WlLVkmFPjqCgxz6GA`

```text
4F 00                         PacketLength = 79
06 00                         AudioPart1Length = 6
0A 00                         FrequencyPartLength = 10
00 01 02 03 04 05             audio
00 00 00 00 00 00 59 40       frequency = 100.0 (double, little-endian)
04                            modulation = HAVEQUICK
00                            encryption = none
01 00 00 00                   UnitId = 1
01 00 00 00 00 00 00 00       PacketNumber = 1
04                            RetransmissionCount = 4
75 66 59 53 5F 57 6C 4C ...   transmission GUID = "ufYS_WlLVkmFPjqCgxz6GA"
75 66 59 53 5F 57 6C 4C ...   client GUID = "ufYS_WlLVkmFPjqCgxz6GA"
```

Both GUIDs are 22 ASCII bytes. The text form is shown above for readability; on the wire they
are the raw ASCII bytes, without quotes or a terminator.

## 7. Implementation notes

- A minimal client must open TCP, send `SYNC`, read the `SYNC` response, and send periodic
  `UPDATE`/`RADIO_UPDATE` messages. It must also send the 22-byte UDP ping before voice can
  flow.
- A minimal server must register clients from TCP, track the latest radio state per
  `ClientGuid`, learn UDP endpoints from the 22-byte ping or voice packets, and forward voice
  according to the rules above.
- Do not change the UDP layout or GUID order without treating it as a breaking protocol
  change: existing clients and servers will not interoperate.
- When adding fields to the TCP models, keep JSON names and casing stable. New fields are
  safe only if older peers can ignore them.
