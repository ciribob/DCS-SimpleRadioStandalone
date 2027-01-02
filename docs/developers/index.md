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
| Add SRS support to an aircraft or a mod | [Aircraft integration](aircraft-integration.md) |
| Write a client, a bot or an ATC tool | [Build your own SRS client](../build-your-own-client.md) |
| Build a different user interface for SRS | [Build your own SRS windows](../build-your-own-window.md) |
| Connect another voice system | [Gateways](../server/gateways.md), and [Speak for others](../build-your-own-client.md#speak-for-others) |
| Control the radios from a panel or script | [Stream Deck, button boxes and scripts](../client/other-programs.md#stream-deck-button-boxes-and-scripts) |
| Play sound from a mission | [External Audio](../external-audio.md) |
| List, kick and ban players from a script | [Web interface for scripts](../server/http-api.md) |
| Implement the protocol in another language | [PROTOCOL.md](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/master/PROTOCOL.md) |
| Change these pages | [This documentation](documentation.md) |

## Build SRS

You need Windows 11 and the .NET SDK that `global.json` names.

```powershell
dotnet restore --locked-mode
dotnet build DCS-SimpleRadioStandalone.sln -c Debug -p:Platform=x64
dotnet test -c Release --runtime win-x64 --no-restore
```

The command line server and the libraries also build on Linux. `AGENTS.md` in the repository describes the code layout and the conventions.

## How a radio sounds

Each type of radio has a JSON file that defines its filters and noise. The `model` field in the [aircraft's script](aircraft-integration.md#the-fields-of-a-radio) selects it. To change how a radio sounds for you, put a file with the same name in a `RadioModelsCustom` folder next to the client. [HOWTO.md](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/modernisation/phase1-tests/src/SRS.Audio/Files/RadioModels/HOWTO.md) describes the format.

What is around the microphone, the cockpit and the mask, is in a second kind of file, named after the cockpit sound of the aircraft. Put your own in `StationModelsCustom`. They have their own [HOWTO.md](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/modernisation/phase1-tests/src/SRS.Audio/Files/StationModels/HOWTO.md).

Radio models for SRS 2.5 and older included the microphone. SRS leaves that part out when it loads them, and the file stays as it is.

## Branches

- Development happens on **master**.
- **beta** and **release** receive fixes for published versions. Releases are tagged there.
