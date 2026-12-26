---
title: SRS without DCS
nav_order: 7
---

# SRS without DCS
{: .no_toc }

Groups use SRS in Star Citizen, Arma and other games, or for exercises without any game. There is nothing to install in the game: everybody runs the SRS client and uses [External AWACS Mode](eam.md). SRS doesn't know where you are in such a game, so there is no range and no terrain. Everybody on a frequency hears each other.

1. TOC
{:toc}

## Set up a server

One person runs it. It can be the PC of a player.

1. Start [`SRS-Server.exe`](server/window.md) or the [command line server](server/command-line.md).
2. Turn on **External AWACS Mode (EAM)** and set a password for blue. For two teams that must not hear each other, set one for red too and turn on **Secure Coalition Radios**.
3. Let others in: open port **5002**, TCP **and** UDP. See [The server](server/index.md#let-others-in).
4. Give everybody the address and the password.

Or on the command line:

```
SRS-Server-Commandline.exe --enableEAM=true --eamBluePassword=ourpassword --coalitionSecurity=true
```

{: .new }
If nobody uses DCS, also set `EAM_COALITION_FROM_PASSWORD_ONLY=true` in `server.cfg`. Then only the password decides which side somebody is on. Don't use it on a server with DCS players: they would have no side.

## Join as a player

1. [Install SRS](install.md), with the box for the DCS scripts **unticked**, see below.
2. Choose microphone and speakers, and set your keys: [a key for each radio](quick-start.md#a-a-key-for-each-radio-the-easiest), or [two keys for all](quick-start.md#c-two-keys-for-all-radios).
3. Connect to the server, then connect External AWACS Mode with the password.
4. Open the AWACS overlay and tune your radios.

{: .warning }
If DCS isn't installed on the PC, untick **Install DCS Client Scripts - Only required for SRS Client NOT Server Only Installs** in the installer. Otherwise it stops with *Unable to find DCS Folder in Saved Games!* and installs nothing. Do the same for each update: choose **Yes** when the auto updater asks whether you want to change the settings.

{: .warning }
Many games see a key as well as SRS does. Choose keys the game doesn't use, or a button on a joystick. Some games run as administrator; then SRS needs **Require Admin**.

The overlays stay above games that run in a window or borderless. SRS only shows windows of its own and doesn't touch the game.

## Give everybody the same radios

So that people don't have to tune, the server can send the radios.

1. Copy `awacs-radios.json` from the client, and change names and frequencies to what your group uses. [Presets](client/presets.md#radios-of-the-awacs-overlay) explains each field. Turn radios you don't need off with `"modulation": 3`.
2. Save it as `awacs-radios-custom.json` in a folder `Presets` beside `server.cfg`.
3. Turn on **Server Custom EAM Radio Preset** in the server.

An example for a ship and its landing party:

| Radio | Name | Frequency |
|---|---|---|
| 1 | Command | 251.0 AM |
| 2 | Pilots | 252.0 AM |
| 3 | Ground | 40.0 FM |
| 4 | Medical | 41.0 FM |

You can also send lists of channels with names, see [Presets for everybody](server/settings.md#presets-for-everybody).

## Make it sound right

- **Radio effects:** turn **Dry/Wet Radio Voice Effect** down in your [profile](client/settings.md#radio-effects) for clearer voices. At 0% they are clean.
- **A channel without effects,** for briefings or music: a [lobby frequency](server/settings.md#frequencies-with-a-special-meaning) with **Ignore Radio Effect on Global Freq** on.
- **Announcements and music:** [External Audio](external-audio.md) plays files and speech on any frequency.
- **A crew intercom:** in the AWACS overlay, everybody with the same intercom number hears each other. Use one number for each vehicle.

## Connect your own game

A program or mod can send SRS a position and radios, as DCS does, or be an SRS client of its own. See [For developers](developers/index.md).
