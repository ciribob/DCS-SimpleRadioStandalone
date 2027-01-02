---
title: Files and start options
parent: The client
nav_order: 9
---

# Files and start options

## Files

The client keeps its files in the folder it's started from, which is normally the one that contains `SR-ClientRadio.exe`.

| File | Contents |
|---|---|
| `global.cfg` | Global settings, devices and window positions |
| `default.cfg` and others | [Profiles](profiles.md) |
| `FavouriteServers.csv` | Favourites |
| `awacs-radios.json`, `awacs-radios-custom.json` | Radios for [External AWACS Mode](../eam.md) |
| `<radio>.txt` | [Channels](presets.md) for a radio |
| `clientlog.txt` | The log. Attach it when you ask for help |
| `Recordings\` | [Recordings](recording.md) |
| `AudioEffects\` | Tones, and the cockpit sounds in `Ambient` |
| `RadioModels\` | How each type of radio sounds. Put your own in `RadioModelsCustom\`, see [How a radio sounds](../developers/index.md#how-a-radio-sounds) |
| `StationModels\` | How the microphone in each type of cockpit sounds. Put your own in `StationModelsCustom\` |

To move SRS to another PC, copy the `.cfg` and `.csv` files, your channel lists and `awacs-radios-custom.json`.

## Start options

| Option | What it does |
|---|---|
| `-cfg=C:\srs\me\` | Uses the settings and profiles in another folder. Favourites, logs, recordings and channels stay where they are |
| `-host=203.0.113.5:5002` | Connects to this server on start |
| `-allowMultiple` | Allows a second client to run |
| `-lang:zh` | Overrides the Windows language. English and Chinese are available |
