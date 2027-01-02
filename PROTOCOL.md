# SRS Wire Protocol

*This is an informal specification for the DCS-SimpleRadioStandalone (SRS) wire protocol. It is
not an IETF standard. Requirement keywords are used as defined in RFC 2119.*

## Abstract

SRS uses two protocols between clients and servers: a TCP **control protocol** that carries
session state, client metadata, radio state, and server settings as newline-delimited JSON, and a
UDP **voice protocol** that carries liveness probes and Opus-encoded voice datagrams.

This document specifies both protocols independently of any implementation. Appendix A describes
how the reference .NET implementation (Section 8.2) realizes them; it is informative and not part
of the protocol.

## 1. Introduction

### 1.1 Scope

This document specifies:

- the transport assumptions and port usage of the protocol;
- version negotiation and compatibility rules;
- the framing, encoding, message envelope, message types, and object schemas of the control
  protocol;
- session establishment and steady-state state synchronization;
- External AWACS Mode and gateway-client control messages;
- UDP liveness, endpoint discovery, voice packet format, forwarding, and relaying.

### 1.2 Non-Goals

The following are outside the scope of this specification:

- the HTTP client-export interface;
- the WebSocket command interface exposed by some clients;
- LotATC and VAICOM exports;
- the DCS-internal Lua and UDP interfaces;
- server administration, persistence, and user-interface behavior.

### 1.3 Terminology

Client
: An endpoint that connects to a server, typically the SRS radio client.

Server
: An endpoint that maintains client state and relays control and voice traffic between clients.

Peer
: A client or a server.

Control connection
: The TCP connection that carries control messages.

Voice socket
: The UDP endpoint used for liveness and voice datagrams.

Sender
: The client whose voice datagram is being processed.

Transmission
: One voice stream, identified by the transmission GUID carried in its voice datagrams.

Gateway client
: A client that is announced to the server by another client and has no control connection of
  its own.

### 1.4 Conventions

The key words MUST, MUST NOT, REQUIRED, SHALL, SHALL NOT, SHOULD, SHOULD NOT, RECOMMENDED,
MAY, and OPTIONAL are to be interpreted as described in RFC 2119.

All multi-byte binary fields in the voice protocol are **little-endian**. Frequencies are always
expressed in **Hz**, never MHz; 251 MHz is `251000000`.

Control messages are JSON objects as defined by RFC 8259, encoded as UTF-8. Object member names
are case-sensitive. Member order is not significant.

Enumerated values are carried as JSON numbers, not strings. Defined values are listed with their
respective fields.

## 2. Transport

### 2.1 Ports

A server listens on one TCP port for control and one UDP port for voice. By default both use port
`5002`. The port number is deployment-specific, but the same number is used for both transports.

### 2.2 Connection Model

The control connection is a single, long-lived, reliable, ordered byte stream. A client normally
maintains one control connection to a server at a time.

The voice socket is connectionless. There is no handshake at the UDP layer. A client's identity is
its `ClientGuid`. A server MAY also require datagrams to come from the IP address of the client's
control connection (Section 7). A server learns a client's voice endpoint from the
source address of UDP datagrams that carry the client's GUID, so NAT rebinding is handled by
re-learning the endpoint (Section 5.1).

A server MAY serve multiple clients concurrently. Control and voice state for a client is keyed by
`ClientGuid` and persists for the lifetime of its control connection.

### 2.3 Transport Security

The protocol provides no transport confidentiality, integrity, or peer authentication. See
Section 7.

## 3. Protocol Versioning

Every control message carries a `Version` member. Its value is the sender's protocol version as a
dotted decimal string with one to four non-negative integer components, for example `"2.6.0.0"`.
SRS senders always emit four components: three-part release versions are padded with a trailing
`.0` (release `2.6.0-rc.1` sends `"2.6.0.0"`).

The minimum accepted protocol version is **`1.9.0.0`**.

A server MUST reject a control message from an unregistered client if:

- `Version` is absent, or
- `Version` is not a valid dotted decimal version, or
- the version is lower than the minimum.

For a version below the minimum, the server SHOULD send a `VERSION_MISMATCH` message before
closing the control connection. A client MUST close the control connection if the server's `SYNC`
message has a missing, invalid, or below-minimum `Version`.

There is no feature negotiation beyond this check. A peer MUST NOT assume that a feature added
after the minimum version is available. The UDP voice format is not version-negotiated; it is a
fixed contract for a given protocol version.

Unknown JSON members MUST be ignored. New message types MAY be added; receivers MUST ignore
message types they do not recognize.

## 4. Control Protocol

### 4.1 Framing

Each control message is exactly one JSON object encoded as UTF-8, terminated by a single line feed
(`LF`, byte `0x0A`). There is no length prefix and no other delimiter.

- Senders MUST terminate every message with LF.
- Senders MUST NOT emit a byte-order mark.
- Receivers MUST buffer incoming bytes until an LF is found, then process the preceding bytes as
  one message.
- A single TCP segment MAY contain several messages.
- A single message MAY span several TCP segments.
- Receivers SHOULD tolerate optional JSON whitespace, including a trailing carriage return, before
  the LF.

The JSON MUST be compact: senders MUST NOT insert line breaks, because LF is the message
delimiter.

### 4.2 Message Encoding

A control message is a JSON object whose members are defined by the message envelope (Section 4.3)
and the message type (Section 4.4).

- Object member names are case-sensitive and MUST match the names in this document exactly.
- Unknown members MUST be ignored.
- A member with no value MUST be omitted rather than sent as JSON `null`, unless this document
  explicitly permits `null`.
- A receiver MUST treat an absent member as having its defined default value.
- Enumerated values are JSON numbers, not strings.
- Booleans are JSON `true` and `false`.
- Frequencies and positions are JSON numbers, not strings.

### 4.3 Message Envelope

Every control message is an envelope object with the following members:

| Member | Type | Presence | Meaning |
| --- | --- | --- | --- |
| `Client` | object | conditional | One client object (Section 4.5). |
| `MsgType` | number | required | Message type (Section 4.4). |
| `Clients` | array | conditional | Array of client objects, used by `SYNC`. |
| `ServerSettings` | object | conditional | String-to-string settings dictionary (Section 4.7). |
| `ExternalAWACSModePassword` | string | conditional | Password for External AWACS Mode authentication. |
| `Version` | string | required | Sender's protocol version (Section 3). |

A sender MUST include `Client` where the message type requires it. A sender MUST omit `Client`
where the message type does not use it. A sender SHOULD omit other members that do not apply.

### 4.4 Message Types

`MsgType` is a number. The following values are defined:

| Value | Name | Direction | Meaning |
| --- | --- | --- | --- |
| 0 | `UPDATE` | both | Client metadata update; no radio state. |
| 1 | `PING` | reserved | Reserved. Receivers MUST ignore it. |
| 2 | `SYNC` | both | Handshake request or full state snapshot. |
| 3 | `RADIO_UPDATE` | both | Client state update including radio state. |
| 4 | `SERVER_SETTINGS` | server to client | Server settings broadcast. |
| 5 | `CLIENT_DISCONNECT` | server to client | A client has left. |
| 6 | `VERSION_MISMATCH` | server to client | Incompatible protocol version. |
| 7 | `EXTERNAL_AWACS_MODE_PASSWORD` | both | External AWACS Mode authentication request or result. |
| 8 | `EXTERNAL_AWACS_MODE_DISCONNECT` | client to server | Leave External AWACS Mode. |
| 9 | `GATEWAY_CLIENT_FULL_UPDATE` | client to server | Gateway: full update for a proxied client. |
| 10 | `GATEWAY_CLIENT_METADATA_UPDATE` | client to server | Gateway: metadata update for a proxied client. |
| 11 | `GATEWAY_CLIENT_DISCONNECT` | client to server | Gateway: a proxied client has left. |

### 4.5 Client Object

The client object describes one client's identity, metadata, and radio state. It is used in
`Client`, in `Clients[]`, and in `UPDATE`, `RADIO_UPDATE`, and `CLIENT_DISCONNECT`.

| Member | Type | Presence | Meaning |
| --- | --- | --- | --- |
| `ClientGuid` | string | required | Client identity: exactly 22 characters of `A-Z a-z 0-9 - _`. The reference client ignores clients with any other id. |
| `Name` | string | required | Display name. |
| `Coalition` | number | required | `0` spectator, `1` red, `2` blue. |
| `AllowRecord` | boolean | required | Whether the client permits voice recording. |
| `Seat` | number | optional | Seat index. |
| `RadioInfo` | object | conditional | Radio state (Section 4.6). Required in `SYNC` and `RADIO_UPDATE`; MUST be absent in `UPDATE`. |
| `LatLngPosition` | object | optional | Position (Section 4.6.2). Clients SHOULD always send it: reference servers up to 2.5.0.0 drop later updates of a client that joined without it. |
| `Gateway` | boolean | optional | When true, the client receives all voice the server forwards. |
| `DISEntityId` | number | optional | DIS entity identifier; `-1` when unknown. |
| `GatewayClient` | boolean | optional | When true, the client is proxied by a gateway and does not receive UDP voice. |

A client SHOULD reuse the same `ClientGuid` when reconnecting so that it retains its identity.

The protocol does not carry local-only state. In particular, mute status, the source endpoint
observed by the server, line-of-sight loss, the last transmitting frequency, last-transmission
timestamps, the server-side session identifier, and recording-status display state are not
transmitted, and a receiver MUST NOT depend on them.

Example client object, as sent in a client `SYNC` request. The `radios` array is abbreviated to
two entries; a real message always contains 11:

```json
{
  "Client": {
    "ClientGuid": "ufYS_WlLVkmFPjqCgxz6GA",
    "Name": "Test Pilot",
    "Coalition": 2,
    "AllowRecord": true,
    "Seat": 1,
    "RadioInfo": {
      "ambient": { "abType": "FA18", "vol": 0.112, "gainOffsetdB": -2.5 },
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

### 4.6 Radio State

`RadioInfo` is an object with the following fields:

| Member | Type | Meaning |
| --- | --- | --- |
| `ambient` | object | Ambient audio: `{ "abType": string, "vol": number, "gainOffsetdB"?: number }`. `gainOffsetdB` is an offset from the receiver station profile's ambient reference and takes precedence when present. Current DCS Lua senders emit `gainOffsetdB` directly. Legacy senders may provide only `vol`; it falls back to `20 * log10(vol / 0.15)` dB, clamped to `[-60, 40]`. Senders that also need compatibility with older clients should emit both fields. The final ambient level is capped at `0` dB relative to speech. |
| `iff` | object | Transponder state (see below). |
| `radios` | array | Exactly 11 radio objects. |
| `unit` | string | DCS unit type, for example `FA-18C_hornet`. |
| `unitId` | number | DCS unit identifier. |

`radios[0]` represents the intercom. `radios[1]` through `radios[10]` represent the ten radios.

Each radio object has the following fields:

| Member | Type | Meaning |
| --- | --- | --- |
| `IntercomUnitId` | number | Target unit for intercom or instructor mode; `0` means none. |
| `Model` | string | Opaque radio-model identifier; SHOULD be at most 32 alphanumeric characters. |
| `Name` | string | Opaque radio display name; SHOULD be at most 32 alphanumeric characters. |
| `enc` | boolean | Whether encryption is enabled. |
| `encKey` | number | Encryption key byte; `0` means none. |
| `freq` | number | Primary frequency in Hz. |
| `modulation` | number | Modulation value (Section 4.6.1). |
| `retransmit` | boolean | Whether this radio may relay received voice. |
| `secFreq` | number | Guard/secondary frequency in Hz. |

An unused radio slot is encoded with `freq = 1`, `secFreq = 1`, and `modulation = 3`
(`DISABLED`).

`iff` has the following fields:

| Member | Type | Meaning |
| --- | --- | --- |
| `control` | number | `0` cockpit, `1` overlay, `2` disabled. |
| `mic` | number | Mode 1 microphone setting; `-1` means off. |
| `mode1` | number | Mode 1 code; `-1` means off. |
| `mode2` | number | Mode 2 code; `-1` means off. |
| `mode3` | number | Mode 3 code; `-1` means off. |
| `mode4` | boolean | Mode 4 on or off. |
| `status` | number | `0` off, `1` normal, `2` ident. |

#### 4.6.1 Modulation Values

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

Receivers MUST treat an unknown modulation value as unusable.

#### 4.6.2 Position

`LatLngPosition` has the following fields:

| Member | Type | Meaning |
| --- | --- | --- |
| `lat` | number | Latitude in decimal degrees. |
| `lng` | number | Longitude in decimal degrees. |
| `alt` | number | Altitude. |

Senders SHOULD round position values to at most five decimal places. A latitude and
longitude of both `0` mean the position is unknown.

### 4.7 Server Settings

`ServerSettings` is a JSON object mapping string keys to string values. It is sent in `SYNC` and
`SERVER_SETTINGS`. Keys are upper-case identifiers. Unknown keys MUST be ignored. A missing key
means the receiver MUST assume the server's default for that key (Section 6).

Values are interpreted according to their key:

- boolean settings use `"true"`/`"false"` or `"True"`/`"False"` and are parsed case-insensitively;
- frequency lists are comma-separated **MHz** values, for example `"248.22,120.3"`;
- `SERVER_PRESETS` and `SERVER_EAM_RADIO_PRESET` contain JSON documents encoded as strings.

The following keys affect protocol behavior:

| Key | Meaning |
| --- | --- |
| `COALITION_AUDIO_SECURITY` | Only forward voice between clients of the same coalition. |
| `SPECTATORS_AUDIO_DISABLED` | Do not forward voice from coalition `0` clients. |
| `STRICT_RADIO_ENCRYPTION` | Require matching encryption keys; unencrypted voice no longer matches encrypted radios. |
| `RETRANSMISSION_NODE_LIMIT` | Maximum relay hop count; `0` disables relaying. |
| `GLOBAL_LOBBY_FREQUENCIES` | Frequencies delivered to every client, bypassing radio and coalition checks. |
| `TEST_FREQUENCIES` | Frequencies echoed back to the sender. |
| `DISTANCE_ENABLED` | Clients apply distance loss to received audio. |
| `LOS_ENABLED` | Clients apply line-of-sight loss to received audio. |
| `ALLOW_RADIO_ENCRYPTION` | Whether clients may use radio encryption. |
| `IRL_RADIO_TX` | Clients model half-duplex transmit blocking. |
| `IRL_RADIO_RX_INTERFERENCE` | Clients mix interference from simultaneous transmissions. |
| `SHOW_TRANSMITTER_NAME` | Clients may display transmitter names. |
| `RADIO_EFFECT_OVERRIDE` | Clients turn off radio audio effects on the global lobby frequencies. |
| `SERVER_PRESETS_ENABLED` | The `SERVER_PRESETS` document contains channel presets. |
| `SERVER_EAM_RADIO_PRESET_ENABLED` | The `SERVER_EAM_RADIO_PRESET` document contains custom EAM radios. |

### 4.8 Session Establishment

A client establishes a control session as follows:

1. The client opens the TCP control connection and sends `SYNC` with its `Client` object and
   `Version`.
2. The server validates `Version` (Section 3) and registers the client by `ClientGuid`.
3. The server replies to that session with `SYNC` containing:
   - `Clients`: all known client objects, including the newly registered client;
   - `ServerSettings`: the settings dictionary;
   - `Version`: the server's version.
4. The server sends a `RADIO_UPDATE` for the new client to every connected client, including the
   new one.
5. The session enters steady state (Section 4.9).

A client MAY send `SYNC` again at any time to request a fresh snapshot. The server replies to the
requesting session and re-announces the client's state as in steps 3 and 4.

### 4.9 State Synchronization

Two message types carry client state:

- `UPDATE` carries metadata only. `Client.RadioInfo` MUST be absent.
- `RADIO_UPDATE` carries metadata and radio state. `Client.RadioInfo` MUST be present.

A client MUST send `UPDATE` or `RADIO_UPDATE` when its transmitted state changes, and SHOULD send
one of them at least every 180 seconds even if nothing changed. The server MUST update its stored
state when it accepts a change and SHOULD broadcast the corresponding message to all clients. The
server MAY refresh stale state periodically.

A server broadcasts `CLIENT_DISCONNECT` to the remaining clients when a client leaves, with the
departed client's object in `Client`.

There is no application-level control heartbeat. Implementations MAY rely on TCP keepalive and on
their own idle policy.

### 4.10 External AWACS Mode

External AWACS Mode (EAM) allows a client to join a coalition by presenting a password instead of
being driven by DCS.

1. The client sends `EXTERNAL_AWACS_MODE_PASSWORD` with `Client.Name` set to the requested name
   and `ExternalAWACSModePassword` set to the password.
2. The server classifies the password:
   - the blue password grants `Coalition = 2`;
   - the red password grants `Coalition = 1`;
   - a wrong or empty password, or disabled EAM, yields `Coalition = 0`.
3. The server stores the new coalition and name, broadcasts an `UPDATE` with them, and replies to
   the requesting session with `EXTERNAL_AWACS_MODE_PASSWORD` whose `Client` contains only
   `Coalition`.
4. A result of `0` means failure or disabled EAM. `1` and `2` mean success.
5. `EXTERNAL_AWACS_MODE_DISCONNECT` resets the client to coalition `0` and clears its name. The
   server broadcasts a `RADIO_UPDATE` with an empty radio state to the other clients; the
   requesting client is excluded. `Coalition` and `Name` in it are those of the request, so the
   request should carry `0`. The server has cleared the name, so the SRS client then sends a `RADIO_UPDATE` with it.

The password is sent in clear text; see Section 7.

### 4.11 Gateway Clients

A connected client MAY act as a gateway for other clients, for example a relay or bridge.

- The gateway sends `GATEWAY_CLIENT_FULL_UPDATE` or `GATEWAY_CLIENT_METADATA_UPDATE` with the
  proxied client's object and `Client.GatewayClient = true`.
- The gateway must have joined with `SYNC` first. The reference server only lets it update and remove
  clients that it created itself, and ignores the rest.
- The reference server only accepts gateways from its own computer, from the addresses in `GATEWAY_ALLOWED_IPS`
  (IP addresses, `192.168.1.0/24` or `10.0.0.10-10.0.0.20`, separated by commas), or from anywhere if `ALLOW_GATEWAYS` is on. It
  ignores the gateway messages of others and treats them as `Gateway = false`. Releases up to 2.5.0.0 accept all.
- `RadioInfo.radios` SHOULD have 11 entries. The reference server accepts fewer, but releases up to 2.5.0.0 don't.
- The server creates or updates that client and broadcasts a normal `RADIO_UPDATE` or `UPDATE` for
  it.
- `GATEWAY_CLIENT_DISCONNECT` removes one proxied client.
- When the gateway's own control connection closes, the server removes all clients that session
  proxied and broadcasts `CLIENT_DISCONNECT` for each.
- A gateway client has no control connection of its own and does not receive UDP voice.
- A client with `Gateway = true` receives all voice the server forwards.

### 4.12 Error Handling

- A line that is not valid JSON MUST be ignored. The control connection MAY remain open.
- A client message without a valid `Version` MUST NOT register a session.
- A below-minimum version SHOULD produce `VERSION_MISMATCH` followed by connection closure.
- An unknown `MsgType` MUST be ignored.
- A message that is valid JSON but violates a schema rule SHOULD be ignored.
- A client that cannot parse a server message MAY close the connection; see Appendix A for the
  reference policy.

## 5. Voice Protocol

### 5.1 Liveness and Endpoint Discovery

A voice socket is not usable until the client learns that the server can reach it.

A **ping datagram** is exactly 22 bytes of ASCII `ClientGuid` and contains nothing else.

- A client MUST send a ping datagram when its voice socket starts and at least every
  **15 seconds**.
- A server MUST treat every exactly-22-byte datagram as a ping and MUST echo the same 22 bytes to
  the source endpoint. It MAY ignore one that carries the GUID of a registered client but comes from
  another IP address than that client's control connection.
- If the `ClientGuid` belongs to a registered client, the server SHOULD record the datagram's
  source endpoint as that client's voice endpoint. For an unknown GUID, the server MAY still echo
  the datagram but MUST NOT create client state.
- A client becomes **ready** when it receives a 22-byte datagram from the server. A client MUST
  NOT send voice datagrams before it is ready.
- If a client receives no datagram for **42 seconds**, it SHOULD consider the path dead and
  re-establish liveness, for example by recreating its socket and resuming pings.
- Any received datagram counts as liveness and resets the 42-second timer.

A server SHOULD refresh a client's voice endpoint from the trailing sender GUID of any voice
datagram it receives. This allows voice to resume after a NAT rebinding without waiting for the
next control update.

### 5.2 Voice Packet Format

A voice datagram has the layout below. Offsets are in bytes from the start of the datagram.

| Offset | Size | Type | Field |
| --- | --- | --- | --- |
| 0 | 2 | `uint16` | `PacketLength`: reserved. Ignore its value (Section 5.3). |
| 2 | 2 | `uint16` | `AudioPart1Length`: length of the Opus payload. |
| 4 | 2 | `uint16` | `FrequencyPartLength`: bytes used by the frequency segments. |
| 6 | `AudioPart1Length` | bytes | Opus audio payload. |
| 6 + `AudioPart1Length` | `FrequencyPartLength` | segments | Frequency segments, 10 bytes each. |
| 6 + `AudioPart1Length` + `FrequencyPartLength` | 4 | `uint32` | `UnitId`. |
| 10 + `AudioPart1Length` + `FrequencyPartLength` | 8 | `uint64` | `PacketNumber`. |
| 18 + `AudioPart1Length` + `FrequencyPartLength` | 1 | `uint8` | `RetransmissionCount`. |
| 19 + `AudioPart1Length` + `FrequencyPartLength` | 22 | ASCII | Transmission GUID (original sender). |
| 41 + `AudioPart1Length` + `FrequencyPartLength` | 22 | ASCII | Sender GUID (sender of this datagram). |

```
+----------------+---------------------+------------------------+
| PacketLength   | AudioPart1Length    | FrequencyPartLength    |
| 2 bytes        | 2 bytes             | 2 bytes                |
+----------------+---------------------+------------------------+
| AudioPart1 (AudioPart1Length bytes)                          |
+--------------------------------------------------------------+
| Frequency segment 1 (10 bytes)                               |
| ...                                                          |
+--------------------------------------------------------------+
| UnitId (4) | PacketNumber (8) | RetransmissionCount (1)       |
| Transmission GUID (22) | Sender GUID (22)                    |
+--------------------------------------------------------------+
```

Each frequency segment is:

| Offset within segment | Size | Type | Field |
| --- | --- | --- | --- |
| 0 | 8 | `double` | Frequency in Hz. |
| 8 | 1 | `uint8` | Modulation. |
| 9 | 1 | `uint8` | Encryption key (`0` means none). |

A segment with the modulation `DISABLED` is ignored. A datagram that has no other segments is dropped.

The number of frequency segments is `FrequencyPartLength / 10`. `FrequencyPartLength` MUST be a
multiple of 10. A voice datagram carries one or more frequency segments.

The fixed trailer is 57 bytes:

```text
4 (UnitId) + 8 (PacketNumber) + 1 (RetransmissionCount)
+ 22 (transmission GUID) + 22 (sender GUID)
```

The total size is:

```text
6 + AudioPart1Length + FrequencyPartLength + 57
```

The datagram size reported by the transport, not `PacketLength`, is authoritative (Section 5.3).

The smallest valid voice datagram has one frequency segment and no audio:

```text
6 header + 0 audio + 10 frequency + 57 trailer = 73
```

A valid voice datagram is therefore at least 73 bytes. Datagrams shorter than 22 bytes MUST be
ignored; a 22-byte datagram is a ping (Section 5.1); datagrams between 23 and 72 bytes inclusive
MUST be discarded.

### 5.3 Field Semantics

`PacketLength`
: Reserved. It occupies the first two bytes of every datagram. Senders SHOULD write the total
  datagram size there for diagnostic value, but receivers MUST NOT depend on it: the size reported
  by the transport is authoritative. A datagram whose `PacketLength` does not match its actual size
  is still valid, and receivers MUST NOT discard it on that basis alone.

`PacketNumber`
: A 64-bit sequence number. The first voice datagram of a session SHOULD use `1`, and each
  subsequent datagram SHOULD increment it by one. A relay preserves the value. Receivers use it
  for ordering and jitter handling.

`UnitId`
: The 32-bit DCS unit identifier of the transmitter. It is used for intercom matching. A relay
  replaces it with the relay's own unit identifier.

`RetransmissionCount`
: `0` for an original transmission, incremented by each relaying client. A server drops a voice
  datagram whose count exceeds `RETRANSMISSION_NODE_LIMIT` (Section 4.7).

GUIDs
: Both GUIDs are 22 characters of `A-Z a-z 0-9 - _` with no terminator, which is base64 (with `-` and `_`)
  of 16 bytes without its padding. A receiver MAY ignore voice with any other GUID, as the reference client
  does. It MUST NOT require the characters to be what it would write for those bytes itself.

  The final 22 bytes identify the sender of this datagram. The server uses this GUID to look up
  the client, and it changes when a packet is relayed.

  The transmission GUID immediately before it identifies the original transmitter and is
  preserved across relays. Receivers use it to group datagrams from the same transmission.

Frequency segment
: The frequency is a `double` in Hz. The modulation is a value from Section 4.6.1. The encryption
  key is a byte; `0` means unencrypted. A datagram MAY carry several frequency segments, one per
  radio used for a simultaneous transmission.

  A radio can receive a transmitted frequency in one of two cases:

  - **primary frequency**: `radio.freq` is within 500 Hz of the transmitted frequency, the radio
    frequency is greater than 10 kHz, and `radio.modulation` equals the transmitted modulation;
  - **guard frequency**: `radio.secFreq` is within 500 Hz of the transmitted frequency and greater
    than 10 kHz. `radio.modulation` must equal the transmitted modulation here too, except that a
    `HAVEQUICK` radio also hears `AM` on guard.
    Releases up to 2.5.0.0 do not compare it.

  "Within 500 Hz" means the absolute difference is strictly less than 500 Hz. Radios with
  modulation `DISABLED` never match. Receivers MUST treat an unknown modulation value as unusable.

Audio
: The audio payload is a raw Opus packet as defined by RFC 6716. There is no RTP header, no
  per-packet codec negotiation, and no codec identifier in the datagram. The application profile
  uses 16 kHz mono input in 40 ms frames and 48 kHz mono playback.

#### 5.3.1 Transmission Rate

Each voice datagram carries one audio frame of known duration. In the application profile a frame
is 40 ms (Section 5.3, `Audio`), so a stream produces at most 25 datagrams per second.

Senders SHOULD pace voice datagrams at the frame interval implied by their audio: a 40 ms frame is
sent once per 40 ms. A sender MUST NOT sustain a rate above real time; over any interval of at
least one second, the audio duration it sends MUST NOT exceed the elapsed time. A short burst
caused by scheduling jitter is acceptable, but frames MUST NOT be sent ahead of the wall clock that
produced them.

Real-time pacing is what keeps a receiver's jitter buffer shallow. A sender that bursts frames
forces the buffer to grow or to discard audio, and a server that forwards the burst multiplies it
across every recipient.

A datagram with an empty audio payload, such as one used to initialise a voice path, carries no
duration and does not count toward the limit. The 22-byte ping (Section 5.1) is not a voice
datagram and is likewise unconstrained.

A receiver MAY discard voice datagrams that arrive in excess of this rate. A server MAY rate-limit
a client that exceeds it.

### 5.4 Server Forwarding

For a voice datagram, the server:

1. Reads the trailing 22-byte sender GUID and looks up the client.
2. Discards the datagram if the sender is unknown, or if it comes from another IP address than the
   sender's control connection. `ALLOW_VOICE_FROM_OTHER_IPS` turns the second check off. Releases up
   to 2.5.0.0 do not have it.
   It also discards datagrams longer than 4096 bytes, and those of a client that sends far more than speech needs: over 1000
   at once or 500 a second. Releases up to 2.5.0.0 have none of the limits on this list.
3. Refreshes the sender's voice endpoint unless the sender is a gateway client.
4. Discards the datagram if the server has muted the sender, or if `SPECTATORS_AUDIO_DISABLED` is
   set and the sender's coalition is `0`.
5. Discards the datagram if it has more than 100 frequency segments.
6. Applies the relay hop limit.
7. Builds the recipient set and forwards the **original datagram bytes unchanged**.
   `PacketNumber`, GUIDs, audio, and `RetransmissionCount` are not rewritten.

Recipient selection considers every connected client other than the sender:

- Skip clients with no known voice endpoint.
- Skip gateway clients.
- If any transmitted frequency is within 500 Hz of a `GLOBAL_LOBBY_FREQUENCIES` value, send the
  datagram to the client, bypassing coalition and radio checks.
- Otherwise, if the client has `Gateway = true`, send the datagram.
- Otherwise, if `COALITION_AUDIO_SECURITY` is enabled and the coalitions differ, skip the client.
- Otherwise, send the datagram if any transmitted frequency can be heard by one of the client's
  radios (Section 5.3), whether or not it can be decrypted. The receiving client decides what to play:
  noise, unless
  - the receiving radio's effective key equals the transmitted key, where an unencrypted radio
    has effective key `0`; or
  - the datagram is unencrypted (`0`) and `STRICT_RADIO_ENCRYPTION` is disabled.
- An intercom transmission (both sides `INTERCOM`) matches only when the sender's `UnitId` equals
  the recipient's `unitId`, or equals a receiving radio's `IntercomUnitId`.

If the sender transmits on a `TEST_FREQUENCIES` value, the server echoes the datagram back to the
sender's own endpoint so that the client can hear its own transmission.

If no recipient matches, the server sends nothing.

### 5.5 Relaying

A client that receives a voice datagram on a radio with `retransmit = true` MAY relay it:

- It MUST ignore its own transmissions (`sender GUID` equals its own `ClientGuid`).
- It MUST only relay datagrams it can decrypt, and MUST NOT relay datagrams received on a guard
  frequency or on a global lobby frequency.
- It MUST NOT relay a datagram whose `RetransmissionCount` already exceeds the server's hop limit.
- It builds a new datagram with:
  - its own `ClientGuid` as the sender GUID;
  - the original transmission GUID preserved;
  - the same `PacketNumber` and audio payload;
  - the relay radio's frequency and modulation, and its key byte (`encKey` when `enc` is set,
    otherwise `0`);
  - its own `UnitId`;
  - `RetransmissionCount + 1`.
- It sends the new datagram to the server, which forwards it to any newly matching recipients. If
  the incremented count exceeds the hop limit, the server discards it.

Relaying therefore extends radio range through intermediate clients while bounding loops with the
hop count.

### 5.6 Example

The following 79-byte datagram carries one frequency, 100 Hz, with modulation `4` (HAVEQUICK), no
encryption, unit id `1`, packet number `1`, retransmission count `4`, and both GUIDs
`ufYS_WlLVkmFPjqCgxz6GA`:

```text
4F 00                         PacketLength = 79 (reserved)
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
75 66 59 53 5F 57 6C 4C ...   sender GUID = "ufYS_WlLVkmFPjqCgxz6GA"
```

Both GUIDs are 22 ASCII bytes. The text form is shown for readability; on the wire they are raw
ASCII bytes without quotes or a terminator.

## 6. Protocol Parameters

| Parameter | Value |
| --- | --- |
| Default control and voice port | `5002` |
| Minimum protocol version | `1.9.0.0` |
| Control message delimiter | LF (`0x0A`) |
| Control message encoding | UTF-8 JSON |
| Voice liveness interval | 15 s |
| Voice silence timeout | 42 s |
| Control state update interval | 180 s |
| Maximum radios per client | 11 (index 0 intercom, 1-10 radios) |
| Frequency match tolerance | strictly less than 500 Hz |
| Minimum radio frequency for matching | greater than 10 kHz |
| Default maximum relay hops | 0 (relaying disabled) |
| Voice transmission rate | At most real time; a 40 ms frame once per 40 ms |
| Voice payload | Opus; 16 kHz mono input, 40 ms frames; 48 kHz mono playback |

## 7. Security Considerations

The protocol has no transport security. Control messages and voice datagrams are sent in clear
text, so an on-path observer can read names, positions, coalitions, frequencies, and voice.

External AWACS Mode passwords are sent in clear text. They select a coalition; they do not
authenticate a client's identity, and they do not protect subsequent traffic.

A client is identified solely by the `ClientGuid` carried in control messages and in the trailing
bytes of voice datagrams. GUIDs are sent to every client, so they are no secret. The reference
server therefore only accepts control messages about the session's own client, and about gateway
clients that it created. It only accepts gateways from its own computer and from addresses its owner allows, because a gateway hears
every side. It only accepts voice from the IP address of the client's control connection.
Releases up to 2.5.0.0 check neither. An on-path attacker, or somebody behind the same IP address, can
still inject or modify traffic.

The 22-byte ping is echoed to its source and is not an amplifier: the response is the same size as
the request. Voice datagrams are forwarded only to endpoints that the server has learned from
registered clients.

Servers SHOULD be protected by network controls appropriate to a public game service, such as a
firewall and rate limiting. Deploy the protocol only on trusted networks or with an external
security layer.

## 8. References

### 8.1 Normative References

- [RFC 2119] Bradner, S., "Key words for use in RFCs to Indicate Requirement Levels", BCP 14,
  March 1997.
- [RFC 8259] Bray, T., Ed., "The JavaScript Object Notation (JSON) Data Interchange Format",
  December 2017.
- [RFC 6716] Valin, J.-M., Vos, K., and T. Terriberry, "Definition of the Opus Audio Codec",
  September 2012.

### 8.2 Informative References

- [RFC 768] Postel, J., "User Datagram Protocol", August 1980.
- [RFC 9293] Eddy, W., Ed., "Transmission Control Protocol (TCP)", August 2022.
- DCS-SimpleRadioStandalone repository:
  <https://github.com/ciribob/DCS-SimpleRadioStandalone>
- Project wiki:
  <https://github.com/ciribob/DCS-SimpleRadioStandalone/wiki>

## Appendix A. Reference Implementation

This appendix is informative. It describes the reference .NET implementation of the
DCS-SimpleRadioStandalone repository (Section 8.2) and is not part of the protocol. File paths
below are relative to that repository's root.

### A.1 Code Map

| Area | File |
| --- | --- |
| Message envelope | `src/SRS.Protocol/NetworkMessage.cs` |
| Control client | `src/SRS.Client.Net/ServerConnection.cs` |
| Control server | `src/SRS.Server.Core/ServerSync.cs` |
| Control session framing | `src/SRS.Server.Core/SRSClientSession.cs` |
| Voice packet | `src/SRS.Protocol/UDPVoicePacket.cs` |
| Voice server router | `src/SRS.Server.Core/UDPVoiceRouter.cs` |
| Voice client | `src/SRS.Client.Net/VoiceConnection.cs` |
| Client and radio models | `src/SRS.Protocol/Player/` |
| Audio and timing constants | `src/SRS.Protocol/Constants.cs` |
| Server settings and defaults | `src/SRS.Settings/` |
| Short GUID | `src/SRS.Protocol/ShortGuid.cs` |
| UDP packet tests | `tests/SRS.Protocol.Tests/UDPVoicePacketTests.cs` |

### A.2 JSON Encoding Profile

Control messages are serialized with `System.Text.Json` using:

- `IncludeFields = true`;
- `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull`;
- no naming policy: every member has its JSON name in a `[JsonPropertyName]`, so that renaming a class or property in
  the code can't change it. `WireNamesTests` compares all names with those of 2.4.1.0;
- no string-enum converter, so enums are emitted as numbers.

`NetworkMessage.Encode()` overwrites `Version` with the running four-part protocol version and appends `"\n"`.
That is why every transmitted message ends with LF.

The following is local-only and never on the wire. 2.4.1.0 leaves it out with `[JsonIgnore]`; now most of it is in classes
of its own, `ServerClient` and `RemoteClient`, which are sent as the `ClientData` they extend:

- about a client: `Muted`, `VoipPort`, `IsVisible`, `Terrain`, `TransmittingFrequency`, `LastTransmissionReceived`,
  `ClientSession`, `AllowRecordingStatus`;
- `PlayerRadioData`: `LastUpdate`;
- `Transponder`: `expansion`.

`ClientData.Name` is replaced with `"---"` when set to an empty or null string. `RadioData.Model`
and `RadioData.Name` are lower-cased, stripped of non-alphanumeric characters, and truncated to
32 characters. These are display-quality rules, not protocol requirements.

### A.3 Control Connection Behavior

- The server binds the TCP listener to `IPAddress.Any` and the port from `SERVER_PORT`
  (default `5002`).
- The server reads bytes into a buffer, extracts each `"\n"`-terminated message, trims
  it, and deserializes it. Invalid JSON is logged at trace level and dropped.
  A message of more than 64 KB closes the connection. (Up to 2.5.0.0 there is no limit.)
- TCP keepalive is enabled on both sides: after 30 quiet seconds, then every 5 seconds, and the
  connection ends after 3 probes without an answer. (Up to 2.5.0.0 both sides keep the default of the
  operating system, two hours.) The client sets a 10-second connect timeout and a 90-second send
  timeout.
- The client checks its idle timeout every 30 seconds; the default is 600 seconds, from
  `ClientSettings.IdleTimeoutSeconds`.
- The client disconnects after more than five consecutive decode failures (`MAX_DECODE_ERRORS`).
- The server considers a full radio update stale after `180 - 5 = 175` seconds and sends one even
  if the client sent only metadata.
- A client connecting from a banned address is disconnected immediately.
- A server session with more than 10 MB of pending send data is disconnected as too slow.
- The server keeps at most 11 radios and 128 characters for each name of a client. It ignores a GUID of more than 64
  characters, and more than 2000 clients from one gateway. Releases up to 2.5.0.0 limit none of these.
- All clients together can have 128 MB waiting; beyond that, those with the most are disconnected.
- An address other than the server's own can have 50 connections that haven't joined.
- A client that re-sends `SYNC` receives a fresh snapshot and its state is re-announced. The server answers up to 100 of them
  at once and 5 a second, and ignores the rest. For `SERVER_SETTINGS`, which goes to everybody, the
  same limit counts for all clients together.
- After 10 wrong External AWACS Mode passwords from an address, the server treats all from there as wrong for up to a minute.
- With `EAM_COALITION_FROM_PASSWORD_ONLY`, off by default, a client's coalition is that of its password while External AWACS Mode
  is on, and `0` without one, whatever it says itself.
- When distance and line-of-sight are both disabled, the client transmits a zeroed
  `LatLngPosition`.

### A.4 Voice Connection Behavior

- The server binds UDP to `SERVER_IP` (default `0.0.0.0`) and the same port as TCP. On Windows,
  both client and server enable NAT traversal on the socket.
- The client's voice handler sends a ping immediately, then every 15 seconds. On 42 seconds of
  silence it closes and recreates the socket, restarting the ping cycle. It sets `Ready` only
  after a 22-byte response and queues outgoing voice until then.
- The server routes datagrams by length: exactly 22 bytes is a ping; more than 22 bytes is voice.
  Datagrams shorter than 22 bytes are ignored. The router decodes voice datagrams with error
  handling and drops malformed ones.
- Both the client and the external audio client send one datagram per encoded 40 ms frame; the
  external audio client drives it from a 40 ms timer. Both therefore meet the rate requirement in
  Section 5.3.1.
- The encoder writes fields with `BitConverter`, which is little-endian on supported platforms.
  The decoder reads `PacketLength` into a property that no consumer reads and never validates it.
  The client's receive path requires at least 73 bytes before decoding.
- GUIDs are generated with `ShortGuid`: base64 of the 16 GUID bytes, `/` replaced by `_`, `+`
  replaced by `-`, truncated to 22 characters. The client keeps the 16 bytes of the ids of others, and ignores
  clients whose id doesn't stand for 16 bytes. The server treats ids as opaque text.
- A relay constructs a new datagram using the relay radio's `freq`, `modulation`, its `encKey`
  when `enc` is true (otherwise `0`), its own `UnitId`, and `RetransmissionCount + 1`.

### A.5 Constants and Defaults

| Item | Value |
| --- | --- |
| `SRSVersion.MinimumProtocol` | `"1.9.0.0"` |
| `Constants.MAX_RADIOS` | `11` |
| `Constants.CLIENT_UPDATE_INTERVAL_LIMIT` | `180` s |
| `Constants.MIC_SAMPLE_RATE` | `16000` |
| `Constants.MIC_INPUT_AUDIO_LENGTH_MS` | `40` ms |
| `Constants.OUTPUT_SAMPLE_RATE` | `48000` |
| `Constants.OUTPUT_AUDIO_LENGTH_MS` | `40` ms |
| `Constants.JITTER_BUFFER` | `50` ms |
| `RadioData.FreqCloseEnough` | absolute difference `< 500` Hz |
| Default `SERVER_PORT` | `5002` |
| Default `SERVER_IP` | `0.0.0.0` |
| Default `RETRANSMISSION_NODE_LIMIT` | `0` |
| Default `TEST_FREQUENCIES` | `"247.2,120.3"` MHz |
| Default `GLOBAL_LOBBY_FREQUENCIES` | `"248.22"` MHz |
| Default client idle timeout | `600` s |
| Opus application | `Application.Voip` |

The server's settings dictionary has the settings in `ServerRules.RulesMap`, with defaults for
what its configuration file doesn't have, plus the `SERVER_PRESETS` and `SERVER_EAM_RADIO_PRESET` JSON documents,
which are `{}` and `[]` when off. It does not include the bind address, the port, HTTP server settings, or the EAM
passwords.

### A.6 Tests

`tests/SRS.Protocol.Tests/UDPVoicePacketTests.cs` contains encode and decode tests for the
79-byte example in Section 5.6, including the exact byte sequence, GUID placement, and
retransmission count. These tests are the only code that reads `PacketLength`; production code
ignores it.
