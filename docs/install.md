---
title: Install and update
nav_order: 2
---

# Install and update
{: .no_toc }

1. TOC
{:toc}

## What you need

- Windows 11 for the client and the server window. The [server without a window](server/command-line.md) also runs on Linux.
- DCS closed while SRS is installed or updated.

## With the auto updater

1. Download [SRS-AutoUpdater.exe](https://github.com/ciribob/DCS-SimpleRadioStandalone/releases/latest/download/SRS-AutoUpdater.exe).
2. Run it. It downloads the newest release and starts the installer.
3. When it asks whether you want to change the settings, choose **No** for a normal update. Choose **Yes** the first time, to pick the folders, and always if you [don't have DCS](#without-dcs-or-for-a-server).

Later, run `SRS-AutoUpdater.exe` from the SRS folder, or say yes when SRS offers the new version.

## By hand

1. Download the ZIP file of the [latest release](https://github.com/ciribob/DCS-SimpleRadioStandalone/releases/latest) and **unpack all of it**.
2. Run `Installer.exe`. If Windows warns you, choose **More info** and then **Run anyway**.
3. **Install location:** where the programs go, such as `C:\Program Files\DCS-SimpleRadio-Standalone`.
4. **Saved Games folder:** the installer looks for DCS profiles in it, such as `Saved Games\DCS`, and puts the SRS scripts into each. Without DCS, or for a server, [untick the scripts](#without-dcs-or-for-a-server).
5. Press **Install / Update**.

Your settings, key bindings, favourites and presets are kept.

## Without DCS, or for a server

{: .warning }
Untick **Install DCS Client Scripts - Only required for SRS Client NOT Server Only Installs** in the installer, or it **doesn't install anything**. It stops with *Unable to find DCS Folder in Saved Games!*

This is for you if:

- DCS isn't installed on this PC, for example because you use SRS [with another game](without-dcs.md)
- this PC only runs an [SRS server](server/index.md), also next to a dedicated DCS server

If DCS is installed and you still see that message, start DCS once. The installer only finds profiles that have been used.

**Updates:** when the auto updater asks whether you want to change the settings, choose **Yes** and untick the box again. **No** ticks it, and the update stops. For a server, the [unattended update](server/updates.md) leaves the scripts out by itself.

## What it puts into DCS

The installer adds these to each DCS profile, and nothing else:

- `Mods\Services\DCS-SRS`: the scripts, one for each aircraft, and the overlay inside DCS
- `Scripts\Hooks\DCS-SRS-hook.lua`: starts them

SRS doesn't need `Export.lua`. If you come from an old version, the installer removes the line that SRS once put there, and leaves those of other mods alone.

<details markdown="block">
<summary>Copy the scripts yourself</summary>

1. Copy `Scripts\DCS-SRS` to `Saved Games\DCS\Mods\Services`.
2. Copy `Scripts\Hooks\DCS-SRS-hook.lua` to `Saved Games\DCS\Scripts\Hooks`. Make the folders if they aren't there.
3. Remove a line with `SimpleRadioStandalone.lua` from `Saved Games\DCS\Scripts\Export.lua`, if there is one.
</details>

## Beta versions

Turn on **Check for beta updates** in the [client's settings](client/settings.md#miscellaneous), or run `SRS-AutoUpdater.exe -beta`.

## Remove SRS

Run `Installer.exe` and press **Remove**. It takes the scripts out of DCS. The folder of the server stays, because its settings may be in it. Delete what is left by hand.
