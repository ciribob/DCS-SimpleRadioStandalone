---
title: Server window
parent: The server
nav_order: 1
---

# Server window

![The server window](../images/server-window.png)

`SRS-Server.exe` starts the server as soon as you open it. Changes are saved to [`server.cfg`](settings.md) and take effect immediately, including for players who are already connected. Only presets are different: the server reads them when the program starts, so close and reopen it after changing them.

- **Stop Server / Start Server** stops and restarts it.
- **Clients** shows how many players are connected, and **Port** the port the server uses. To change the port, edit `server.cfg`.
- **Client Admin** lists the players:
  - **Mute** silences a player for everyone.
  - **Kick** disconnects a player, who can come back.
  - **Ban** also blocks the player's IP address. To lift a ban, remove the address from `banned.txt` and restart the server.

## Options

| Option | What it does | In `server.cfg` |
|---|---|---|
| Secure Coalition Radios | Players only hear their own side | `COALITION_AUDIO_SECURITY` |
| Spectator Audio | Lets spectators talk | `SPECTATORS_AUDIO_DISABLED` (reversed) |
| Auto Export List | Writes the list of players to `clients-list.json` | `CLIENT_EXPORT_ENABLED` |
| Line of Sight | Terrain blocks radio | `LOS_ENABLED` |
| Distance Limit | Radios have a limited range | `DISTANCE_ENABLED` |
| IRL Radio Tx Behaviour | A radio can't receive while it transmits | `IRL_RADIO_TX` |
| IRL Radio Rx Behaviour | Simultaneous transmissions interfere with each other | `IRL_RADIO_RX_INTERFERENCE` |
| Radio Expansion | Gives extra radios to aircraft that have few | `RADIO_EXPANSION` |
| Allow Radio Encryption | Lets players use encryption | `ALLOW_RADIO_ENCRYPTION` |
| Strict Radio Encryption | Encrypted radios can't hear unencrypted transmissions | `STRICT_RADIO_ENCRYPTION` |
| Check for beta updates | Also offers beta versions | `CHECK_FOR_BETA_UPDATES` |
| External AWACS Mode (EAM) | Allows [External AWACS Mode](../eam.md), with a password for each side | `EXTERNAL_AWACS_MODE` |
| Allow Instructor Mode | Lets instructors join the [intercom of an aircraft](../eam.md#instructor-mode) | `ALLOW_INSTRUCTOR_MODE` |
| Test Frequencies | [Players hear themselves on these](settings.md#test-and-lobby-frequencies) | `TEST_FREQUENCIES` |
| Show Tuned/Client Count | Shows players how many people are on a frequency | `SHOW_TUNED_COUNT` |
| Global Lobby Freq. | [Everyone can hear these](settings.md#test-and-lobby-frequencies) | `GLOBAL_LOBBY_FREQUENCIES` |
| Ignore Radio Effect on Global Freq | Turns off the radio effects on lobby frequencies, for example for music | `RADIO_EFFECT_OVERRIDE` |
| LotATC Transponder Export | Sends transponder data to [LotATC](../client/other-programs.md#lotatc) | `LOTATC_EXPORT_ENABLED` |
| Show Transmitter Name | Shows players who is talking | `SHOW_TRANSMITTER_NAME` |
| Log Received Transmissions | Logs who talked and when | `TRANSMISSION_LOG_ENABLED` |
| Transmission Archive Time | How many old logs to keep | `TRANSMISSION_LOG_RETENTION` |
| Retransmit Hop/Node Count | How many times a transmission can be relayed. 0 turns retransmit off | `RETRANSMISSION_NODE_LIMIT` |
| Server Channel Presets | [Sends channels to everyone](settings.md#presets-for-everyone) | `SERVER_PRESETS_ENABLED` |
| Server Custom EAM Radio Preset | [Sends radios for External AWACS Mode](settings.md#presets-for-everyone) | `SERVER_EAM_RADIO_PRESET_ENABLED` |

To run a second server, start it with its own settings file: `SRS-Server.exe -cfg=C:\srs\second.cfg`. Give it a different port. Both servers share the ban list and the logs, which are in the program's folder. To keep them apart, copy the whole `Server` folder.
