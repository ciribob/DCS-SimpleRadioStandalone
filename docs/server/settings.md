---
title: Settings (server.cfg)
parent: The server
nav_order: 3
---

# Settings of the server
{: .no_toc }

`server.cfg` is a text file. The server makes it at its first start and lists every setting. Stop the server before you edit it by hand, or it writes its own values over yours. The [server window](window.md) changes most of them, and the [command line](command-line.md) nearly all.

`true` and `false` turn things on and off.

1. TOC
{:toc}

## Who hears whom

`[General Settings]`

| Setting | Default | What it does |
|---|---|---|
| `COALITION_AUDIO_SECURITY` | false | Each side only hears its own |
| `SPECTATORS_AUDIO_DISABLED` | false | Spectators can't talk |
| `LOS_ENABLED` | false | Terrain blocks radio |
| `DISTANCE_ENABLED` | false | Radio has a range |
| `IRL_RADIO_TX` | false | A radio that talks hears nothing |
| `IRL_RADIO_RX_INTERFERENCE` | false | Two on a frequency disturb each other |
| `ALLOW_RADIO_ENCRYPTION` | true | Players can encrypt |
| `STRICT_RADIO_ENCRYPTION` | false | Encrypted radios don't hear people who don't encrypt |
| `RETRANSMISSION_NODE_LIMIT` | 0 | How often a call may be passed on from radio to radio. 0 turns retransmit off |

What they mean for a player is under [SRS in DCS](../dcs/index.md#who-hears-you).

## Frequencies with a special meaning

Both are lists in MHz, with a point and separated by commas, such as `247.2,120.3`.

| Setting | Default | What it does |
|---|---|---|
| `TEST_FREQUENCIES` | `247.2,120.3` | **Test:** who talks on one hears themselves. Good for checking a microphone. Others on the frequency hear them as usual |
| `GLOBAL_LOBBY_FREQUENCIES` | `248.22` | **Lobby:** everybody tuned to it hears it, on both sides, at any distance, behind terrain and without encryption. Good for questions and announcements |
| `RADIO_EFFECT_OVERRIDE` | false | No radio sound on lobby frequencies, for example for music |

A list can be empty. Put the frequencies into your briefing, so that players know them. To play something on one, use [External Audio](../external-audio.md).

## What players can do and see

| Setting | Default | What it does |
|---|---|---|
| `RADIO_EXPANSION` | false | More radios for aircraft with few |
| `SHOW_TUNED_COUNT` | true | Players see how many are on a frequency |
| `SHOW_TRANSMITTER_NAME` | false | Players see who is talking |
| `EXTERNAL_AWACS_MODE` | false | [External AWACS Mode](../eam.md) |
| `ALLOW_INSTRUCTOR_MODE` | false | Instructors may listen to the [intercom of an aircraft](../eam.md#instructor-mode) |

`[External AWACS Mode Settings]`

| Setting | Default | What it does |
|---|---|---|
| `EXTERNAL_AWACS_MODE_BLUE_PASSWORD` | | The password of blue |
| `EXTERNAL_AWACS_MODE_RED_PASSWORD` | | The password of red |
| `EAM_COALITION_FROM_PASSWORD_ONLY` | false | While External AWACS Mode is on, everybody is on the side of their password, and on none without. Only for servers [without DCS](../without-dcs.md) |

{: .new }
`EAM_COALITION_FROM_PASSWORD_ONLY`. After 10 wrong passwords, an address has to wait up to a minute.

## Presets for everybody

A server can send its players two things. Both are read when the server starts, from the folder `Presets` beside `server.cfg`.

**Channels with names** (`SERVER_PRESETS_ENABLED=true`): one text file for each radio, named after it. They are written [like those of a player](../client/presets.md#channels-of-a-radio):

```
Presets\anarc164uhf1.txt

Tower|250.0
AWACS|251.0
Tanker|252.5
```

The name is that of the radio in the overlay, only letters and digits: `AN/ARC-210 COMM2` is `anarc210comm2.txt`. All the names are in the scripts of each aircraft, in `Scripts\DCS-SRS\Scripts\DCS-SRS-Modules`. Players see them on the **Ch.** tab, unless they only want their own.

**The radios of External AWACS Mode** (`SERVER_EAM_RADIO_PRESET_ENABLED=true`): `Presets\awacs-radios-custom.json`, with exactly 11 radios. The format is under [Presets](../client/presets.md#radios-of-the-awacs-overlay).

## Export and logs

| Setting | Default | What it does |
|---|---|---|
| `CLIENT_EXPORT_ENABLED` | false | Writes who is connected to a file every 5 seconds, for a website or a script |
| `CLIENT_EXPORT_FILE_PATH` | `clients-list.json` | Which file |
| `LOTATC_EXPORT_ENABLED` | false | Sends the transponders to LotATC every 2 seconds |
| `LOTATC_EXPORT_IP`, `LOTATC_EXPORT_PORT` | `127.0.0.1`, 10712 | Where LotATC is |
| `TRANSMISSION_LOG_ENABLED` | false | Writes who talked when on which frequency. One file a day, older ones go to `TransmissionLogArchive` |
| `TRANSMISSION_LOG_RETENTION` | 2 | How many old ones to keep |

The voice itself is never recorded by the server.

## The server itself

`[Server Settings]`

| Setting | Default | What it does |
|---|---|---|
| `SERVER_PORT` | 5002 | For TCP and UDP |
| `SERVER_IP` | `0.0.0.0` | The address for voice. Leave it unless you know that you need it |
| `UPNP_ENABLED` | true | Asks the router to open the port |
| `CHECK_FOR_BETA_UPDATES` | false | Also reports beta versions |
| `HTTP_SERVER_ENABLED` | false | The [web interface for scripts](http-api.md) |
| `HTTP_SERVER_ADDRESS`, `HTTP_SERVER_PORT` | `localhost`, 8080 | Where it listens |
| `HTTP_SERVER_API_KEY` | a random one | The key it asks for |

{: .new }
These three are new, and the first two matter if you run a gateway or have players behind a VPN.

| Setting | Default | What it does |
|---|---|---|
| `GATEWAY_ALLOWED_IPS` | | Addresses that [gateways](gateways.md) may connect from |
| `ALLOW_GATEWAYS` | false | Lets gateways connect from anywhere |
| `ALLOW_VOICE_FROM_OTHER_IPS` | false | Accepts voice from another address than that of the player's connection. Turn it on if players behind a VPN or a mobile network aren't heard |
