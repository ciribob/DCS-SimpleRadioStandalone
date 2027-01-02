---
title: Settings (server.cfg)
parent: The server
nav_order: 3
---

# Server settings
{: .no_toc }

`server.cfg` is a text file that lists every setting. The server creates it the first time it starts. Stop the server before you edit the file, because a running server overwrites your changes. You can also change most settings in the [server window](window.md) or on the [command line](command-line.md).

Settings that turn something on or off are `true` or `false`.

1. TOC
{:toc}

## Who hears whom

`[General Settings]`

| Setting | Default | What it does |
|---|---|---|
| `COALITION_AUDIO_SECURITY` | false | Players only hear their own side |
| `SPECTATORS_AUDIO_DISABLED` | false | Spectators can't talk |
| `LOS_ENABLED` | false | Terrain blocks radio |
| `DISTANCE_ENABLED` | false | Radios have a limited range |
| `IRL_RADIO_TX` | false | A radio can't receive while it transmits |
| `IRL_RADIO_RX_INTERFERENCE` | false | Simultaneous transmissions interfere with each other |
| `ALLOW_RADIO_ENCRYPTION` | true | Players can use encryption |
| `STRICT_RADIO_ENCRYPTION` | false | Encrypted radios can't hear unencrypted transmissions |
| `RETRANSMISSION_NODE_LIMIT` | 0 | How many times a transmission can be relayed from radio to radio. 0 turns retransmit off |

[SRS in DCS](../dcs/index.md#who-can-hear-you) explains what these mean for players.

## Test and lobby frequencies

Both settings are lists of frequencies in MHz, separated by commas, such as `247.2,120.313`.

| Setting | Default | What it does |
|---|---|---|
| `TEST_FREQUENCIES` | `247.2,120.3` | **Test:** players who transmit on one hear themselves, which is useful for checking a microphone. Others on the frequency hear them as usual |
| `GLOBAL_LOBBY_FREQUENCIES` | `248.22` | **Lobby:** everyone tuned to one can hear it. Side, range, terrain and encryption don't matter. Useful for questions and announcements |
| `RADIO_EFFECT_OVERRIDE` | false | Turns off the radio effects on lobby frequencies, for example for music |

A list can be empty. Mention the frequencies in your mission briefing so that players know about them. To play something on one, use [External Audio](../external-audio.md).

## Player features

| Setting | Default | What it does |
|---|---|---|
| `RADIO_EXPANSION` | false | Gives extra radios to aircraft that have few |
| `SHOW_TUNED_COUNT` | true | Shows players how many people are on a frequency |
| `SHOW_TRANSMITTER_NAME` | false | Shows players who is talking |
| `EXTERNAL_AWACS_MODE` | false | Allows [External AWACS Mode](../eam.md) |
| `ALLOW_INSTRUCTOR_MODE` | false | Lets instructors join the [intercom of an aircraft](../eam.md#instructor-mode) |

`[External AWACS Mode Settings]`

| Setting | Default | What it does |
|---|---|---|
| `EXTERNAL_AWACS_MODE_BLUE_PASSWORD` | | Password for blue |
| `EXTERNAL_AWACS_MODE_RED_PASSWORD` | | Password for red |
| `EAM_COALITION_FROM_PASSWORD_ONLY` | false | While External AWACS Mode is on, only the password determines a player's side. Players without one have no side. Only for servers [without DCS](../without-dcs.md) |

{: .new }
`EAM_COALITION_FROM_PASSWORD_ONLY` is new. Also, after 10 wrong passwords, an IP address has to wait for up to a minute.

## Presets for everyone

A server can send two kinds of presets to its players. It reads them when the program starts, from a `Presets` folder next to `server.cfg`. After a change, close the program and start it again; **Stop Server** and **Start Server** aren't enough.

**Named channels** (`SERVER_PRESETS_ENABLED=true`): one text file per radio, in the [same format as a player's own](../client/presets.md#channels-for-a-radio). For example, `Presets\anarc164uhf1.txt`:

```
Tower|250.0
AWACS|251.0
Tanker|252.5
```

The file name is the name of the radio in the overlay, reduced to letters and digits. `AN/ARC-164 UHF-1`, for example, becomes `anarc164uhf1.txt`. It only works for radios that players tune in the overlay. You can find every name in the aircraft scripts, in `Scripts\DCS-SRS\Scripts\DCS-SRS-Modules`. Players see the channels on the **Ch.** tab, unless they've chosen to see only their own.

**Radios for External AWACS Mode** (`SERVER_EAM_RADIO_PRESET_ENABLED=true`): `Presets\awacs-radios-custom.json`, with exactly 11 radios. See [the format](../client/presets.md#radios-of-the-awacs-overlay).

## Export and logs

| Setting | Default | What it does |
|---|---|---|
| `CLIENT_EXPORT_ENABLED` | false | Writes the list of connected players to a file every 5 seconds, for a website or a script |
| `CLIENT_EXPORT_FILE_PATH` | `clients-list.json` | The file to write to |
| `LOTATC_EXPORT_ENABLED` | false | Sends transponder data to LotATC every 2 seconds |
| `LOTATC_EXPORT_IP`, `LOTATC_EXPORT_PORT` | `127.0.0.1`, 10712 | Address and port of LotATC |
| `TRANSMISSION_LOG_ENABLED` | false | Logs who talked, when and on which frequency. Older files are moved to `TransmissionLogArchive` every day and each time the server starts |
| `TRANSMISSION_LOG_RETENTION` | 2 | How many old logs to keep |

The server never records voices.

## Network and updates

`[Server Settings]`

| Setting | Default | What it does |
|---|---|---|
| `SERVER_PORT` | 5002 | The port for both TCP and UDP |
| `SERVER_IP` | `0.0.0.0` | The local address used for voice. Only change this if you know you need to |
| `UPNP_ENABLED` | true | Asks your router to open the port |
| `CHECK_FOR_BETA_UPDATES` | false | Also reports beta versions |
| `HTTP_SERVER_ENABLED` | false | Turns on the [web interface for scripts](http-api.md) |
| `HTTP_SERVER_ADDRESS`, `HTTP_SERVER_PORT` | `localhost`, 8080 | Address and port of the web interface. `0.0.0.0` listens on every address |
| `HTTP_SERVER_API_KEY` | random | The key that scripts must send |

{: .new }
The following three settings are new. They matter if you run a gateway, or if some of your players use a VPN.

| Setting | Default | What it does |
|---|---|---|
| `GATEWAY_ALLOWED_IPS` | | IP addresses that [gateways](gateways.md) can connect from |
| `ALLOW_GATEWAYS` | false | Allows gateways from any address |
| `ALLOW_VOICE_FROM_OTHER_IPS` | false | Accepts a player's voice from a different IP address than their connection. Turn this on if players behind a VPN or on a mobile network can't be heard |
