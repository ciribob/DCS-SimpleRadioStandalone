---
title: DCS voice gateway
parent: For developers
nav_order: 4
---

# DCS voice gateway (experimental)

> **An example of a gateway, not part of this release.** The code is on the branch
> [`modernisation/dcs-gateway`](https://github.com/ciribob/DCS-SimpleRadioStandalone/tree/modernisation/dcs-gateway/src/SRS.DCS.Gateway).
> To write a gateway of your own, start with "Speak for others" in [Build your own SRS client](build-your-own-client.md).

Relays DCS World's built-in voice chat into SRS, on the **dedicated server**: players who use only
DCS voice chat are heard by SRS users on the same frequencies, with no SRS client on their side.
Only the server operator installs anything.

**It is one-way: DCS → SRS.** SRS users are not heard in DCS voice chat yet.

## What is relayed

Only in-cockpit **radio** transmissions: each one goes to SRS on the frequency, modulation and
encryption key of the radio the player keyed. Intercom, and voice chat's COMMON, coalition and
briefing rooms, are never relayed.

Each DCS player in an aircraft appears in SRS as `[DCS] <their name>`, with their aircraft type,
coalition and radios. If a player also runs a real SRS client in the same aircraft and seat, their
`[DCS]` entry is withdrawn so they are not heard twice.

## Install

Requirements: a DCS **dedicated server** with voice chat enabled (`voice_chat_server = true` in
`serverSettings.lua`), and an SRS server it can reach.

With the DCS server stopped:

1. In the server's install folder, open `bin-mt` and rename `webrtc_plugin.dll` to
   `webrtc_plugin_orig.dll`. Keep it: the gateway loads it.
2. Copy this package's `bin-mt\webrtc_plugin.dll` and `bin-mt\srs-gateway\` folder into `bin-mt`.
3. Copy `Saved Games\Scripts\Hooks\DCS-SRS-VoiceGateway-hook.lua` into the server's Saved Games
   profile (for example `Saved Games\DCS.server\Scripts\Hooks\`).
4. In `bin-mt\srs-gateway\srs-gateway.json`, set `SRSHost` and `SRSPort` to your SRS server.
   If that runs on another computer, its owner has to allow the address of this one: `GATEWAY_ALLOWED_IPS` in `server.cfg`.

Start the server. The gateway connects to SRS as "DCS Voice Gateway", and keeps retrying if the
SRS server is down or restarts.

## Settings (`srs-gateway.json`)

| Setting | Default | |
|---|---|---|
| `SRSHost`, `SRSPort` | `127.0.0.1`, `5002` | The SRS server |
| `GatewayName` | `DCS Voice Gateway` | Name of the gateway's own SRS connection |
| `DummyNamePrefix` | `[DCS] ` | Put before each DCS player's name in SRS |
| `FrequencyRoundingHz` | `5000` | DCS reports frequencies slightly off (116.0019 MHz for 116.000); they are rounded to this step. 5 kHz also maps 8.33 kHz channels to their channel names |
| `WithdrawForRealSRSClients` | `true` | Withdraw a player's `[DCS]` entry while they also run SRS in the same seat. `false` is for testing only |

## Logs

- `bin-mt\srs-gateway\srs-gateway.log` (or `%TEMP%\srs-gateway.log` if that folder isn't
  writable): connection, players, each relayed transmission.
- `%TEMP%\webrtc_shim.log`: the native part's start-up (whether its DCS hooks applied).
- `dcs.log`: lines tagged `SRS-VoiceGateway` from the server hook.

## Uninstall

Delete `bin-mt\webrtc_plugin.dll`, `bin-mt\srs-gateway\` and the hook script, then rename
`webrtc_plugin_orig.dll` back to `webrtc_plugin.dll`.

## Known limits

- **Positions aren't sent yet**, so SRS applies no line-of-sight or range to DCS players.
- The gateway hooks DCS internals. Each hook checks the code it patches first, and after a DCS
  update that changes it, logs that and leaves DCS alone: voice chat keeps working, but nothing is
  relayed until the gateway is updated.
- A modified `bin-mt` may affect DCS's file integrity check for connecting clients; check against
  your own client before relying on it.

## Inside

- `Shim\`: `webrtc_plugin.dll`, the native part (C), with a README of its own.
- `*.cs`: `srs-gateway.dll`, the SRS part (.NET, NativeAOT), built on `SRS.Client.Net`.
- `Scripts\Hooks\`: the server hook (Lua).
