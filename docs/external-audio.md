---
title: External Audio
nav_order: 9
---

# External Audio
{: .no_toc }

`DCS-SR-ExternalAudio.exe` plays a sound file or speaks a text on one or more frequencies. Scripts use it for ATIS, music and messages in missions. It connects to the server like a client, plays, and ends.

1. TOC
{:toc}

## Examples

A file:

```
DCS-SR-ExternalAudio.exe --file="C:\sounds\music.mp3" --freqs=251.0 --modulations=AM --coalition=2 --name="Radio"
```

A text, on two frequencies:

```
DCS-SR-ExternalAudio.exe --text="Batumi information alpha" --freqs=251.0,121.5 --modulations=AM,AM --coalition=2 --name="ATIS"
```

With a place, so that range and terrain count:

```
DCS-SR-ExternalAudio.exe --file="C:\sounds\atis.ogg" --freqs=251.0 --modulations=AM --coalition=2 --latitude=41.6 --longitude=41.6 --altitude=20
```

## Options

You need one of `--file`, `--text` or `--textFile`, and always `--freqs`, `--modulations` and `--coalition`.

| Option | What it does | Default |
|---|---|---|
| `-i`, `--file` | A file, with its whole path. MP3 or Ogg | |
| `-t`, `--text` | A text to speak | |
| `-I`, `--textFile` | A text file to speak | |
| `-f`, `--freqs` | Frequencies in MHz, separated by commas | |
| `-m`, `--modulations` | `AM` or `FM` for each frequency. Others such as `HAVEQUICK` work too | |
| `-c`, `--coalition` | 0 spectators, 1 red, 2 blue | |
| `-p`, `--port` | The port of the SRS server **on this computer** | 5002 |
| `-n`, `--name` | What players see | `DCS-STTS` |
| `-v`, `--volume` | 0.0 to 1.0 | 1.0 |
| `-L`, `--latitude`, `-O`, `--longitude` | Where it is, in degrees | none |
| `-A`, `--altitude` | Meters above the sea | 0 |
| `--ambient`, `--ambientVolume` | A cockpit in the background, such as `uh1` | none |
| `--unitId` | The unit it speaks from. With that of an aircraft, its crew hears it on the intercom | 1000 |
| `-R`, `--Record` | Whether players may record it | true |
| `-h`, `--minimise` | Makes its window small | false |

For speech:

| Option | What it does | Default |
|---|---|---|
| `-s`, `--speed` | -10 to 10 | 1 |
| `-l`, `--culture` | Language, such as `en-GB` | `en-GB` |
| `-g`, `--gender` | `male` or `female` | `female` |
| `-V`, `--voice` | A voice by its name | |
| `-z`, `--ssml` | The text is SSML. Only with Google | false |
| `-G`, `--googleCredentials` | The file with your Google Cloud key, to use its voices | |
| `-a`, `--azureCredentials` | Your Azure key and region, such as `key;westeurope` | |

Without Google or Azure, it uses the voices of Windows. `--help` lists those on your PC.

If there are fewer modulations than frequencies, the rest are AM.

## From a mission

[DCS-SimpleTextToSpeech](https://github.com/ciribob/DCS-SimpleTextToSpeech) and frameworks such as [MOOSE](https://flightcontrol-master.github.io/MOOSE/) start it for you:

```lua
STTS.TextToSpeech("Contact, two bandits", "251", "AM", "1.0", "AWACS", 2)
STTS.PlayMP3("C:\\sounds\\music.mp3", "255,31", "AM,FM", "0.5", "Radio", 2)
```

They need `os` and `lfs` in the scripts of the mission, which DCS blocks unless you change `MissionScripting.lua`. Only do that for missions you trust.

## In scripts of your own

{: .new }
It ends with code **0** if everything was played, and **1** if not, for example without a server or with a file it can't read.
