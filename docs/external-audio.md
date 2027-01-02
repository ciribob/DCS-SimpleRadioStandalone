---
title: External Audio
nav_order: 9
---

# External Audio
{: .no_toc }

`DCS-SR-ExternalAudio.exe` plays a sound file, or reads a text aloud, on one or more frequencies. Scripts use it for ATIS, music and mission messages. It connects to the server like a client, plays the audio and exits.

1. TOC
{:toc}

## Examples

Play a file:

```
DCS-SR-ExternalAudio.exe --file="C:\sounds\music.mp3" --freqs=251.0 --modulations=AM --coalition=2 --name="Radio"
```

Read a text aloud on two frequencies:

```
DCS-SR-ExternalAudio.exe --text="Batumi information alpha" --freqs=251.0,121.5 --modulations=AM,AM --coalition=2 --name="ATIS"
```

Transmit from a position, so that range and terrain apply:

```
DCS-SR-ExternalAudio.exe --file="C:\sounds\atis.ogg" --freqs=251.0 --modulations=AM --coalition=2 --latitude=41.6 --longitude=41.6 --altitude=20
```

## Options

`--freqs`, `--modulations`, `--coalition` and one of `--file`, `--text` or `--textFile` are required.

| Option | What it does | Default |
|---|---|---|
| `-i`, `--file` | Full path of a sound file, such as MP3, Ogg, WAV, FLAC or Opus, with at least 16 kHz | |
| `-t`, `--text` | Text to read aloud | |
| `-I`, `--textFile` | Full path of a text file to read aloud | |
| `-f`, `--freqs` | Frequencies in MHz, separated by commas | |
| `-m`, `--modulations` | `AM` or `FM` for each frequency. Others, such as `HAVEQUICK`, also work | |
| `-c`, `--coalition` | 0 for spectators, 1 for red, 2 for blue | |
| `-p`, `--port` | Port of the SRS server, which must be **on the same computer** | 5002 |
| `-n`, `--name` | The name that players see | `DCS-STTS` |
| `-v`, `--volume` | 0.0 to 1.0 | 1.0 |
| `-L`, `--latitude`, `-O`, `--longitude` | Position of the transmitter, in degrees. It only matters if the server limits range or terrain | none |
| `-A`, `--altitude` | Altitude in metres above sea level | 0 |
| `--ambient` | Cockpit sound in the background, such as `uh1`. You only hear it with one of the next two options | none |
| `--ambientGainOffsetdB` | How much louder or quieter than usual it is, in dB. 0 is the usual volume of a cockpit | |
| `--ambientVolume` | The same as a factor, for older scripts: 0.15 is the usual volume | 0 |
| `--unitId` | ID of the unit that transmits. If it's an aircraft's, the crew hears intercom transmissions from it | 1000 |
| `-R`, `--Record` | Whether players may record it | true |
| `--model` | The radio it sounds like. SRS comes with `arc210`, and you can add [your own models](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/modernisation/phase1-tests/src/SRS.Audio/Files/RadioModels/HOWTO.md) | |
| `--caching` | How many seconds are prepared ahead. Increase it if the sound stutters | 1 |
| `-h`, `--minimise` | Minimises its window | false |

If you give fewer modulations than frequencies, the remaining ones are AM.

For speech:

| Option | What it does | Default |
|---|---|---|
| `-s`, `--speed` | -10 to 10 | 1 |
| `-l`, `--culture` | Language, such as `en-GB` | `en-GB` |
| `-g`, `--gender` | `male`, `female` or `neutral` | `female` |
| `-V`, `--voice` | Name of a specific voice | |
| `-z`, `--ssml` | Treats the text as SSML. Google only | false |
| `-G`, `--googleCredentials` | Full path of your Google Cloud credentials file, to use Google's voices | |
| `-a`, `--azureCredentials` | Your Azure key and region, such as `key;westeurope`, to use Azure's voices | |

Without Google or Azure, it uses the voices installed in Windows. `--help` lists them.

## From a mission

[DCS-SimpleTextToSpeech](https://github.com/ciribob/DCS-SimpleTextToSpeech) and frameworks such as [MOOSE](https://flightcontrol-master.github.io/MOOSE/) can start it for you:

```lua
STTS.TextToSpeech("Contact, two bandits", "251", "AM", "1.0", "AWACS", 2)
STTS.PlayMP3("C:\\sounds\\music.mp3", "255,31", "AM,FM", "0.5", "Radio", 2)
```

These scripts need the `os` and `lfs` libraries, which DCS blocks for missions unless you edit `MissionScripting.lua`. Only do this if you trust the missions you run.

## In your own scripts

{: .new }
The exit code is **1** if the server couldn't be reached or a file couldn't be read, and otherwise **0**. It's also 0 if an option is missing or misspelt, so check the output while you write a script.
