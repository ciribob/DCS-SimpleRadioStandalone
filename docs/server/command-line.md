---
title: Command line server
parent: The server
nav_order: 2
---

# Command line server
{: .no_toc }

`SRS-Server-Commandline` has no window. It is made for rented servers and scripts.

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

It runs until **Ctrl+C** or the signal SIGTERM. It ends with code 1 if it can't start, for example because the port is in use.

{: .note }
What you give on the command line is **saved to `server.cfg`**, as if you had changed it there. The next start without options uses the same values.

`--help` lists every option.

## Options

Those that turn something on or off need a value: `--enableEAM=true`.

| Option | What it does | In `server.cfg` |
|---|---|---|
| `-c`, `--cfg` | The settings file, with its whole path. `-cfg=` works as well | |
| `-p`, `--port` | The port | `SERVER_PORT` |
| `--serverBindIP` | The address for voice | `SERVER_IP` |
| `--consoleLogs` | Shows who connects. On by default | |
| `--coalitionSecurity` | Each side only hears its own | `COALITION_AUDIO_SECURITY` |
| `--spectatorAudioDisabled` | Spectators can't talk | `SPECTATORS_AUDIO_DISABLED` |
| `--realRadioTx` | A radio that talks hears nothing | `IRL_RADIO_TX` |
| `--realRadioRx` | Two on a frequency disturb each other | `IRL_RADIO_RX_INTERFERENCE` |
| `--radioExpansion` | More radios for aircraft with few | `RADIO_EXPANSION` |
| `--allowRadioEncryption` | Players can encrypt | `ALLOW_RADIO_ENCRYPTION` |
| `--strictRadioEncryption` | Encrypted radios only hear encrypted ones | `STRICT_RADIO_ENCRYPTION` |
| `--retransmitNodeLimit` | How often a call may be passed on | `RETRANSMISSION_NODE_LIMIT` |
| `--testFrequencies` | [Test frequencies](settings.md#frequencies-with-a-special-meaning) | `TEST_FREQUENCIES` |
| `--globalLobbyFrequencies` | [Lobby frequencies](settings.md#frequencies-with-a-special-meaning) | `GLOBAL_LOBBY_FREQUENCIES` |
| `--radioEffectOverride` | No radio sound on lobby frequencies | `RADIO_EFFECT_OVERRIDE` |
| `--showTunedCount` | Players see how many are on a frequency | `SHOW_TUNED_COUNT` |
| `--showTransmitterName` | Players see who is talking | `SHOW_TRANSMITTER_NAME` |
| `--enableEAM` | [External AWACS Mode](../eam.md) | `EXTERNAL_AWACS_MODE` |
| `--eamBluePassword`, `--eamRedPassword` | Its passwords | `EXTERNAL_AWACS_MODE_BLUE_PASSWORD`, `EXTERNAL_AWACS_MODE_RED_PASSWORD` |
| `--allowInstructorMode` | [Instructor Mode](../eam.md#instructor-mode) | `ALLOW_INSTRUCTOR_MODE` |
| `--serverPresetChannelsEnabled` | [Channels for everybody](settings.md#presets-for-everybody) | `SERVER_PRESETS_ENABLED` |
| `--serverEAMRadioPresetEnabled` | [Radios for External AWACS Mode](settings.md#presets-for-everybody) | `SERVER_EAM_RADIO_PRESET_ENABLED` |
| `--clientExportEnabled` | Writes who is connected | `CLIENT_EXPORT_ENABLED` |
| `--clientExportPath` | To which file | `CLIENT_EXPORT_FILE_PATH` |
| `--lotATCExport` | Transponders for LotATC | `LOTATC_EXPORT_ENABLED` |
| `--lotATCExportIP`, `--lotATCExportPort` | Where LotATC is | `LOTATC_EXPORT_IP`, `LOTATC_EXPORT_PORT` |
| `--transmissionLogEnabled` | Writes who talked when | `TRANSMISSION_LOG_ENABLED` |
| `--httpServerEnabled` | The [web interface](http-api.md) | `HTTP_SERVER_ENABLED` |
| `--httpServerAddress`, `--httpServerPort` | Where it listens | `HTTP_SERVER_ADDRESS`, `HTTP_SERVER_PORT` |
| `--betaUpdates` | Also reports beta versions | `CHECK_FOR_BETA_UPDATES` |
| `--allowGateways` | Gateways from anywhere (new) | `ALLOW_GATEWAYS` |
| `--gatewayAllowedIPs` | Where [gateways](gateways.md) may be (new) | `GATEWAY_ALLOWED_IPS` |
| `--eamCoalitionFromPasswordOnly` | The side comes from the password only (new) | `EAM_COALITION_FROM_PASSWORD_ONLY` |

These are only in `server.cfg`: `UPNP_ENABLED`, `HTTP_SERVER_API_KEY`, `ALLOW_VOICE_FROM_OTHER_IPS` and `TRANSMISSION_LOG_RETENTION`.

## Several servers on one computer

Give each its own folder and settings file with another port, and start them from there:

```powershell
Start-Process "C:\srs\SRS-Server-Commandline.exe" -WorkingDirectory "C:\srs\one" -ArgumentList '--cfg="C:\srs\one\server.cfg"'
Start-Process "C:\srs\SRS-Server-Commandline.exe" -WorkingDirectory "C:\srs\two" -ArgumentList '--cfg="C:\srs\two\server.cfg"'
```

## As a service on Linux

`/etc/systemd/system/srs.service`:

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

Then `sudo systemctl enable --now srs`.
