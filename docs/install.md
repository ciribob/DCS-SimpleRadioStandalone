---
title: Install and update
nav_order: 2
---

# Install and update
{: .no_toc }

1. TOC
{:toc}

## Requirements

- Windows 11 for the client and for the server with a window. The [command line server](server/command-line.md) runs on Windows and Linux.
- The [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64). Windows offers to download it if it's missing. The command line server doesn't need it.
- Close DCS before you install or update SRS.

## Install with the auto updater

1. Download [SRS-AutoUpdater.exe](https://github.com/ciribob/DCS-SimpleRadioStandalone/releases/latest/download/SRS-AutoUpdater.exe) and run it. It closes SRS if it's running, downloads the latest release and starts the installer.
2. The installer asks whether you want to make changes. Choose **Yes** the first time, so that you can pick the folders. For later updates, **No** installs straight away with the same folders.

If you [don't have DCS on this PC](#without-dcs-or-for-a-server), always choose **Yes**.

To update later, accept the update when SRS offers it, or run `SRS-AutoUpdater.exe` from the SRS folder.

## Install by hand

1. Download the ZIP file of the [latest release](https://github.com/ciribob/DCS-SimpleRadioStandalone/releases/latest) and **extract all of it** to a folder.
2. Run `Installer.exe`. If Windows warns you, choose **More info** and then **Run anyway**.
3. **Step 1:** pick the install location, such as `C:\Program Files\DCS-SimpleRadio-Standalone`.
4. **Step 2:** locate your **Saved Games** folder, not the DCS folder inside it. The installer adds the SRS scripts to every DCS profile it finds there. Without DCS, or for a server, [untick the scripts](#without-dcs-or-for-a-server) instead.
5. **Step 3:** press **Install / Update DCS-SRS**.

An update keeps your settings, key bindings, favourites and presets.

## Without DCS, or for a server

{: .warning }
Untick **Install DCS Client Scripts - Only required for SRS Client NOT Server Only Installs** in the installer. Otherwise it stops with *Unable to find DCS Folder in Saved Games!* and **installs nothing**.

Do this if:

- DCS isn't installed on this PC, for example because you use SRS [with another game](without-dcs.md)
- this PC only runs an [SRS server](server/index.md), even if a dedicated DCS server runs on it too

**When you update,** choose **Yes** when the installer asks whether you want to make changes, and untick the box again. If you choose **No**, the installer ticks it for you and the update fails. An [unattended server update](server/updates.md) skips the scripts automatically.

If DCS is installed and you still see that message, start DCS once and try again. The installer only recognises profiles that DCS has already used, and it skips those with `SERVER` or `DEDICATED` in their name.

## What it adds to DCS

The installer adds two things to each DCS profile:

- `Mods\Services\DCS-SRS`: the aircraft scripts, and the overlay inside DCS
- `Scripts\Hooks\DCS-SRS-hook.lua`: loads them

SRS no longer uses `Export.lua`. If an old version of SRS added a line to yours, the installer removes it and leaves the lines of other mods alone.

<details markdown="block">
<summary>Copy the scripts by hand</summary>

1. Copy `Scripts\DCS-SRS` to `Saved Games\DCS\Mods\Services`.
2. Copy `Scripts\Hooks\DCS-SRS-hook.lua` to `Saved Games\DCS\Scripts\Hooks`. Create the folders if they don't exist.
3. If `Saved Games\DCS\Scripts\Export.lua` has a line that mentions `SimpleRadioStandalone.lua`, remove it.
</details>

## Beta versions

Turn on **Check for beta updates** in the [client settings](client/settings.md#miscellaneous), or run `SRS-AutoUpdater.exe -beta`. Their version has something after a hyphen, such as `2.6.0-rc.1`.

## Uninstall

Run `Installer.exe` and press **Remove DCS-SRS**. This removes the scripts from DCS and SRS from the Start menu. The programs and your settings stay in the SRS folder. Delete it yourself if you don't need them.
