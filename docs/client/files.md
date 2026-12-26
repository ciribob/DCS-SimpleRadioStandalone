---
title: Files and start options
parent: The client
nav_order: 9
---

# Files and start options

## Files

They are in the folder the client is started in, normally beside `SR-ClientRadio.exe`.

| File | What it is |
|---|---|
| `global.cfg` | Global settings, devices, window positions |
| `default.cfg` and others | [Profiles](profiles.md) |
| `FavouriteServers.csv` | Favourites |
| `awacs-radios.json`, `awacs-radios-custom.json` | Radios of [External AWACS Mode](../eam.md) |
| `<radio>.txt` | [Channels](presets.md) of a radio |
| `clientlog.txt` | What happened. Attach it when you ask for help |
| `Recordings\` | [Recordings](recording.md) |
| `AudioEffects\` | Tones. In `Ambient`, the cockpit sounds |
| `RadioModels\` | How each type of radio sounds. Yours go into `RadioModelsCustom\`, see [For developers](../developers/index.md#how-a-radio-sounds) |

To move to another PC, copy the `.cfg`, `.csv`, `.txt` and `-custom.json` files.

## Start options

| Option | What it does |
|---|---|
| `-cfg=C:\srs\me` | Uses the settings in another folder |
| `-host=203.0.113.5:5002` | Connects to this server at once |
| `-allowMultiple` | Lets a second client start |
| `-lang:zh` | Uses this language instead of that of Windows. There is English and Chinese |
