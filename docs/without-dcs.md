---
title: SRS without DCS
nav_order: 7
---

# SRS without DCS
{: .no_toc }

Groups use SRS with Star Citizen, Arma and other games, or for exercises without any game at all. The game itself needs no mod: everyone runs the SRS client and uses [External AWACS Mode](eam.md). SRS doesn't know where you are in such a game, so there's no range or terrain. Everyone on a frequency hears everyone else on it.

1. TOC
{:toc}

## Set up a server

One person runs the server, which can be on a player's PC.

1. Start [`SRS-Server.exe`](server/window.md) or the [command line server](server/command-line.md).
2. Turn on **External AWACS Mode (EAM)** and set a password for blue. If you have two teams that mustn't hear each other, also set a password for red and turn on **Secure Coalition Radios**.
3. Open port **5002** for both TCP **and** UDP, see [Let others connect](server/index.md#let-others-connect).
4. Give everyone the address and the password.

On the command line, for one team:

```
SRS-Server-Commandline.exe --enableEAM=true --eamBluePassword=ourpassword
```

{: .new }
If nobody on your server uses DCS, also set `EAM_COALITION_FROM_PASSWORD_ONLY=true` in `server.cfg`, so that only the password determines a player's side. Don't use this on a server with DCS players, because they'd have no side.

## Join as a player

1. [Install SRS](install.md#without-dcs-or-for-a-server) with the box for the DCS scripts **unticked**.
2. Choose your microphone and speakers, and bind your keys: either [a key for each radio](quick-start.md#a-a-key-for-each-radio-easiest) or [two keys for all of them](quick-start.md#c-two-keys-for-all-radios).
3. Connect to the server, and then to External AWACS Mode with the password.
4. Open the AWACS overlay and tune your radios.

{: .warning }
If DCS isn't installed on your PC, untick **Install DCS Client Scripts - Only required for SRS Client NOT Server Only Installs** in the installer. Otherwise it stops with *Unable to find DCS Folder in Saved Games!* and installs nothing. This applies to every update too: choose **Yes** when the installer asks whether you want to make changes.

{: .warning }
Your game receives the same key presses as SRS. Use keys that the game doesn't, or a joystick button. If the game runs as administrator, turn on **Require Admin** in SRS.

The overlays stay on top of games that run in a window or in borderless mode. They're ordinary windows, and SRS doesn't modify the game.

## Give everyone the same radios

The server can send everyone a ready-made set of radios, so that nobody has to tune them.

1. Copy `awacs-radios.json` from the client and change the names and frequencies to suit your group. [Presets](client/presets.md#radios-of-the-awacs-overlay) explains each field. To turn off a radio you don't need, set `"modulation": 3`.
2. Save it as `awacs-radios-custom.json` in a folder called `Presets` next to `server.cfg`.
3. Turn on **Server Custom EAM Radio Preset** in the server, and restart it.

An example for a ship and its landing party:

| Radio | Name | Frequency |
|---|---|---|
| 1 | Command | 251.0 AM |
| 2 | Pilots | 252.0 AM |
| 3 | Ground | 40.0 FM |
| 4 | Medical | 41.0 FM |

The server can also send lists of named channels, see [Presets for everyone](server/settings.md#presets-for-everyone).

## Adjust the sound

- **Radio effects:** for clearer voices, turn down **Dry/Wet Radio Voice Effect** in your [profile](client/settings.md#radio-effects). At 0%, voices sound clean. You still hear the start and end tones, which you can turn off with the Rx and Tx effects.
- **A channel without effects,** for briefings or music: use a [lobby frequency](server/settings.md#test-and-lobby-frequencies) and turn on **Ignore Radio Effect on Global Freq**.
- **Announcements and music:** [External Audio](external-audio.md) plays files and speech on any frequency.
- **A crew intercom:** everyone who sets the same intercom number in the AWACS overlay can talk to each other. Use one number per vehicle.

## Integrate your own game

A program or mod can send positions and radios to SRS, as DCS does, or act as an SRS client itself. See [For developers](developers/index.md).
