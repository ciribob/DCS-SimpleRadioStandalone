---
title: Command line server
parent: The server
nav_order: 2
---

# Command line server
{: .no_toc }

`SRS-Server-Commandline` runs in a terminal or as a service. It suits rented servers and scripts, and is available for Windows and Linux.

1. TOC
{:toc}

## Start it

**Windows**

```
SRS-Server-Commandline.exe --port=5002 --coalitionSecurity=true --cfg="C:\srs\server.cfg"
```

**Linux (x64)**

```
chmod +x SRS-Server-Commandline
./SRS-Server-Commandline --port=5002 --cfg=/home/srs/server.cfg
```

To stop it, press **Ctrl+C** or send SIGTERM. If it can't start, for example because the port is in use, it exits with code 1.

{: .note }
Options from the command line are **saved to `server.cfg`**. If you later start the server without them, it uses the same values.

`--help` lists all options.

## Options

Options that turn something on or off need a value, such as `--enableEAM=true`.

| Option | What it does | In `server.cfg` |
|---|---|---|
| `-c`, `--cfg` | Full path of the settings file. You can also write `-cfg=` | |
| `-p`, `--port` | The port for TCP and UDP | `SERVER_PORT` |
| `--serverBindIP` | The local address used for voice | `SERVER_IP` |
| `--consoleLogs` | Shows connections in the terminal. Always on: `false` has no effect at the moment | |
| `--coalitionSecurity` | Players only hear their own side | `COALITION_AUDIO_SECURITY` |
| `--spectatorAudioDisabled` | Spectators can't talk | `SPECTATORS_AUDIO_DISABLED` |
| `--lineOfSight` | Terrain blocks radio (new) | `LOS_ENABLED` |
| `--distanceLimit` | Radios have a limited range (new) | `DISTANCE_ENABLED` |
| `--realRadioTx` | A radio can't receive while it transmits | `IRL_RADIO_TX` |
| `--realRadioRx` | Simultaneous transmissions interfere with each other | `IRL_RADIO_RX_INTERFERENCE` |
| `--radioExpansion` | Gives extra radios to aircraft that have few | `RADIO_EXPANSION` |
| `--allowRadioEncryption` | Players can use encryption | `ALLOW_RADIO_ENCRYPTION` |
| `--strictRadioEncryption` | Encrypted radios can't hear unencrypted transmissions | `STRICT_RADIO_ENCRYPTION` |
| `--retransmitNodeLimit` | How many times a transmission can be relayed. 0 turns retransmit off | `RETRANSMISSION_NODE_LIMIT` |
| `--testFrequencies` | [Test frequencies](settings.md#test-and-lobby-frequencies) | `TEST_FREQUENCIES` |
| `--globalLobbyFrequencies` | [Lobby frequencies](settings.md#test-and-lobby-frequencies) | `GLOBAL_LOBBY_FREQUENCIES` |
| `--radioEffectOverride` | Turns off the radio effects on lobby frequencies | `RADIO_EFFECT_OVERRIDE` |
| `--showTunedCount` | Shows players how many people are on a frequency | `SHOW_TUNED_COUNT` |
| `--showTransmitterName` | Shows players who is talking | `SHOW_TRANSMITTER_NAME` |
| `--enableEAM` | Allows [External AWACS Mode](../eam.md) | `EXTERNAL_AWACS_MODE` |
| `--eamBluePassword`, `--eamRedPassword` | The passwords for blue and red | `EXTERNAL_AWACS_MODE_BLUE_PASSWORD`, `EXTERNAL_AWACS_MODE_RED_PASSWORD` |
| `--allowInstructorMode` | Allows [Instructor Mode](../eam.md#instructor-mode) | `ALLOW_INSTRUCTOR_MODE` |
| `--serverPresetChannelsEnabled` | [Sends channels to everyone](settings.md#presets-for-everyone) | `SERVER_PRESETS_ENABLED` |
| `--serverEAMRadioPresetEnabled` | [Sends radios for External AWACS Mode](settings.md#presets-for-everyone) | `SERVER_EAM_RADIO_PRESET_ENABLED` |
| `--clientExportEnabled` | Writes the list of connected players to a file | `CLIENT_EXPORT_ENABLED` |
| `--clientExportPath` | The file to write to | `CLIENT_EXPORT_FILE_PATH` |
| `--lotATCExport` | Sends transponder data to LotATC | `LOTATC_EXPORT_ENABLED` |
| `--lotATCExportIP`, `--lotATCExportPort` | Address and port of LotATC | `LOTATC_EXPORT_IP`, `LOTATC_EXPORT_PORT` |
| `--transmissionLogEnabled` | Logs who talked and when | `TRANSMISSION_LOG_ENABLED` |
| `--httpServerEnabled` | Turns on the [web interface](http-api.md) | `HTTP_SERVER_ENABLED` |
| `--httpServerAddress`, `--httpServerPort` | Address and port of the web interface | `HTTP_SERVER_ADDRESS`, `HTTP_SERVER_PORT` |
| `--betaUpdates` | Also reports beta versions | `CHECK_FOR_BETA_UPDATES` |
| `--allowGateways` | Allows gateways from any address (new) | `ALLOW_GATEWAYS` |
| `--gatewayAllowedIPs` | IP addresses that [gateways](gateways.md) can connect from (new) | `GATEWAY_ALLOWED_IPS` |
| `--eamCoalitionFromPasswordOnly` | Only the password determines a player's side (new) | `EAM_COALITION_FROM_PASSWORD_ONLY` |

You can only change these in `server.cfg`: `UPNP_ENABLED`, `HTTP_SERVER_API_KEY`, `ALLOW_VOICE_FROM_OTHER_IPS` and `TRANSMISSION_LOG_RETENTION`.

## Several servers on one computer

Copy the server to a folder of its own for each one, with its own settings file and a different port. The ban list, the logs and `clients-list.json` are next to the program, so servers that share a program also share those.

```powershell
Start-Process "C:\srs\one\SRS-Server-Commandline.exe" -WorkingDirectory "C:\srs\one" -ArgumentList '--cfg="C:\srs\one\server.cfg"'
Start-Process "C:\srs\two\SRS-Server-Commandline.exe" -WorkingDirectory "C:\srs\two" -ArgumentList '--cfg="C:\srs\two\server.cfg"'
```

## Run it as a service on Linux

Create `/etc/systemd/system/srs.service`:

```ini
[Unit]
Description=SRS server
After=network-online.target

[Service]
WorkingDirectory=/home/srs
ExecStart=/home/srs/SRS-Server-Commandline --cfg=/home/srs/server.cfg
Restart=on-failure
User=srs

[Install]
WantedBy=multi-user.target
```

Then run `sudo systemctl enable --now srs`.
