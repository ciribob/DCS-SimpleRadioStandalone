---
title: For developers
nav_order: 11
---

# For developers
{: .no_toc }

SRS is open source ([GitHub](https://github.com/ciribob/DCS-SimpleRadioStandalone)), under the GPL 3.0.

1. TOC
{:toc}

## What do you want to do?

| I want to | Go to |
|---|---|
| Make the radios of an aircraft or a mod work | [Aircraft integration](aircraft-integration.md) |
| Write a client, a bot or an ATC tool | [Build your own SRS client](../build-your-own-client.md) |
| Make other windows for SRS | [Build your own SRS windows](../build-your-own-window.md) |
| Connect another voice system | [Gateways](../server/gateways.md), and [Speak for others](../build-your-own-client.md#speak-for-others) |
| Work the radios from a panel or script | [Stream Deck, button boxes and scripts](../client/other-programs.md#stream-deck-button-boxes-and-scripts) |
| Play sound from a mission | [External Audio](../external-audio.md) |
| List, kick and ban from a script | [Web interface for scripts](../server/http-api.md) |
| Speak the protocol in another language | [PROTOCOL.md](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/master/PROTOCOL.md) |
| Change these pages | [This documentation](documentation.md) |

## Build SRS

You need Windows 11 and the .NET SDK that `global.json` names.

```powershell
dotnet restore --locked-mode
dotnet build DCS-SimpleRadioStandalone.sln -c Debug -p:Platform=x64
dotnet test -c Release --runtime win-x64 --no-restore
```

The server without a window and the libraries also build on Linux. `AGENTS.md` in the repository has the layout of the code and its conventions.

## How a radio sounds

Each type of radio has a JSON file with its filters and noise, chosen by the field `model` of the [integration](aircraft-integration.md#the-fields-of-a-radio). To change one for yourself, put a file with the same name into a folder `RadioModelsCustom` beside the client. The format is in [HOWTO.md](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/master/src/SRS.Audio/Files/RadioModels/HOWTO.md).

## Branches

- **master** is where development happens.
- **beta** and **release** get fixes for the versions that are out, and tags for releases are made there.
