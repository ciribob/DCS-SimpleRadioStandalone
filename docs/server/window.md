---
title: Server window
parent: The server
nav_order: 1
---

# Server window

![The server window](../images/server-window.png)

`SRS-Server.exe` starts the server at once. Every change is saved to [`server.cfg`](settings.md) and counts right away, also for people who are connected.

- **Stop Server / Start Server**
- **Clients:** how many are connected. **Port:** where it listens. Change it in `server.cfg`.
- **Client Admin** lists the players:
  - **Mute** stops their voice for everybody.
  - **Kick** disconnects them. They can come back.
  - **Ban** also refuses their address from now on. To undo it, remove the line from `banned.txt` and start the server again.

## The switches

| Switch | What it does | In `server.cfg` |
|---|---|---|
| Secure Coalition Radios | Each side only hears its own | `COALITION_AUDIO_SECURITY` |
| Spectator Audio | Spectators can talk | `SPECTATORS_AUDIO_DISABLED` (the other way round) |
| Auto Export List | Writes `clients-list.json` | `CLIENT_EXPORT_ENABLED` |
| Line of Sight | Terrain blocks radio | `LOS_ENABLED` |
| Distance Limit | Radio has a range | `DISTANCE_ENABLED` |
| IRL Radio Tx Behaviour | A radio that talks hears nothing | `IRL_RADIO_TX` |
| IRL Radio Rx Behaviour | Two on a frequency disturb each other | `IRL_RADIO_RX_INTERFERENCE` |
| Radio Expansion | More radios for aircraft with few | `RADIO_EXPANSION` |
| Allow Radio Encryption | Players can encrypt | `ALLOW_RADIO_ENCRYPTION` |
| Strict Radio Encryption | Encrypted radios don't hear people who don't encrypt | `STRICT_RADIO_ENCRYPTION` |
| Check for beta updates | Also offers beta versions | `CHECK_FOR_BETA_UPDATES` |
| External AWACS Mode (EAM) | [External AWACS Mode](../eam.md), with a password for each side | `EXTERNAL_AWACS_MODE` |
| Test Frequencies | [Who talks on one hears themselves](settings.md#frequencies-with-a-special-meaning) | `TEST_FREQUENCIES` |
| Show Tuned/Client Count | Players see how many are on a frequency | `SHOW_TUNED_COUNT` |
| Global Lobby Freq. | [Everybody hears it](settings.md#frequencies-with-a-special-meaning) | `GLOBAL_LOBBY_FREQUENCIES` |
| Ignore Radio Effect on Global Freq | No radio sound on those, for music | `RADIO_EFFECT_OVERRIDE` |
| LotATC Transponder Export | Sends transponders to [LotATC](../client/other-programs.md#lotatc) | `LOTATC_EXPORT_ENABLED` |
| Show Transmitter Name | Players see who is talking | `SHOW_TRANSMITTER_NAME` |
| Log Received Transmissions | Writes who talked when | `TRANSMISSION_LOG_ENABLED` |
| Transmission Archive Time | How many old logs to keep | `TRANSMISSION_LOG_RETENTION` |
| Retransmit Hop/Node Count | How often a call may be passed on. 0 turns retransmit off | `RETRANSMISSION_NODE_LIMIT` |
| Server Channel Presets | [Sends channels to everybody](settings.md#presets-for-everybody) | `SERVER_PRESETS_ENABLED` |
| Server Custom EAM Radio Preset | [Sends the radios of External AWACS Mode](settings.md#presets-for-everybody) | `SERVER_EAM_RADIO_PRESET_ENABLED` |

`SRS-Server.exe -cfg=C:\srs\second.cfg` uses another settings file, for a second server.
