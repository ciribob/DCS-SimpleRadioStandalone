# Installer test plan

**Part 1 was done on 25 December 2026** with the build of `f193df7a` and the released 2.5.0.0, see the results below. Part 2 is still to do.

The installer's code is that of 2.5.0.0 apart from the order of two `using` lines; what it installs is new.
This tests the update from 2.5.0.0, and the way back. Read on 25 December 2026 in `tools/Installer/MainWindow.xaml.cs`.

## What the installer changes

| What | How |
|---|---|
| Running programs | Ends every `SR-Client*`. Also a server and External Audio that run from the folder it updates, since #215. Stops if DCS runs |
| DCS profiles | **Every** folder under the scripts path whose path has `DCS.` or ends in `DCS` (or `MCS`), with `Config\options.lua` or `network.vault`, except those with "server" or "dedicated" in the name. There is no choice between them |
| In each profile | Deletes `Mods\Services\DCS-SRS` with all that is in it, and copies its own. Replaces `Scripts\Hooks\DCS-SRS-hook.lua`. Takes SRS lines and, if there are any, empty lines out of `Scripts\Export.lua` |
| Program folder | Deletes and copies the programs, `awacs-radios.json`, radio models, ambient sounds, scripts and logs. **Keeps** `*.cfg`, `*.csv`, presets (`*.txt`), recordings, `server.cfg` and the ban list |
| Registry | `SRPathStandalone` and `ScriptsPath` in `HKCU\SOFTWARE\DCS-SR-Standalone` |
| Start menu | `DCS-SRS Client.lnk` for all users, if ticked |
| Visual C++ | Runs `VC_redist.x64.exe` from its own folder, last. **If the file is missing it says the installation failed and opens Discord, although everything was installed** (#221). A build made with `-NoRedist` doesn't have it |

Changes of your own to `awacs-radios.json` are lost, as in 2.5.0.0. The DCS voice gateway is not installed.

## Part 1. Rehearsal on copies

Nothing installed is touched: the installer lets you type both paths.

1. Make a new folder outside the repository with a copy of the installed 2.5.0.0 and a made-up `Saved Games` with four small profiles: one normal, one
   with other mods' lines in `Export.lua`, one with an old SRS line in it, and one with "server" in its name. Only the SRS mod, `Scripts` and an empty `options.lua` are needed.
2. Copy the new build beside it, with a harmless program in place of `VC_redist.x64.exe`.
3. Note the checksum of every file.
4. Run the installer with both paths set to the copies and the Start menu box **unticked**. It can run without administrator rights here (`__COMPAT_LAYER=RunAsInvoker`),
   because the folders belong to the user.
5. Compare all files, then start the client and the server from the copy.
6. Run the 2.5.0.0 installer over it and compare again.
7. Put the two registry values back.

| | Check | Expect |
|---|---|---|
| I1 | Program files | Equal to the build, nothing left over that breaks it |
| I2 | `global.cfg`, profiles, favourites, presets, `server.cfg`, ban list | Not changed by the installer |
| I3 | The three normal profiles | The new mod and hook. Only the SRS line is gone from `Export.lua` |
| I4 | The server profile | Not touched |
| I5 | Client and server from the copy | Start with the old settings: server address, devices, keys, window positions |
| I6 | Back to 2.5.0.0 | Installs, starts, and has the settings, also those changed in the new version |
| I7 | A server running during the update | It is closed, and the update succeeds |
| I8 | Run it twice | The second time gives the same result |

### Results of 25 December 2026

| | Result |
|---|---|
| I1 | **Passed.** All 193 files are those of the package. `sni.dll` goes, which nothing uses. One sound file keeps the capitals of its old name, which Windows ignores |
| I2 | **Passed.** Nothing changed |
| I3 | **Passed.** Scripts of another version were in one profile, and nothing of them is left. Lines of other mods stay |
| I4 | **Passed** |
| I5 | **Passed.** The first start adds the new settings and keeps an `.old-format.bak` of each file. The client connected with the old window position, sound devices and address. With "Require admin" on it restarts itself with the same settings (#207) |
| I6 | **Passed.** All files are those of 2.5.0.0, and its client reads the settings of the new one, also the changed address. The 2.5.0.0 server wasn't started. `SR-ClientRadio-Avalonia.exe` and its three libraries stay behind, if a package has them |
| I7 | **Failed**, as in 2.5.0.0 (#215): "Error with installation", after the client and other programs were deleted. Tried with a lock on `SRS-Server.exe` instead of a running server. Installing again repairs it. **Fixed since,** and tried with three running servers: the two in the folder were closed, the one elsewhere kept running |
| I8 | **Passed** |

The client and server were started from an identical copy elsewhere, with the settings of the test folder.

## Part 2. The real update

Only after part 1 passes. It needs an administrator prompt, so a person has to press the buttons.

**Before:** the released `DCS-SimpleRadioStandalone-2.5.0.0.zip` (298 MB) for the way back; it also has the real `VC_redist.x64.exe`. Then a backup of the program folder, and of
`Mods\Services\DCS-SRS`, `Scripts\Hooks` and `Scripts\Export.lua` of every profile, and the registry key:

```powershell
reg export HKCU\SOFTWARE\DCS-SR-Standalone "$HOME\srs-registry-backup.reg"
```

1. Close DCS and every SRS client and server.
2. Copy `VC_redist.x64.exe` into the folder of the build. Run its `Installer.exe`, leave the paths as they are, and press Install.
3. Start the client from the Start menu. Check the settings, connect, and hear a call.
4. Start DCS. The mod is listed, auto connect works, the radios follow the cockpit. This is also the test for #185 and #186: turn on "Auto Launch SRS".
5. Back: run the `Installer.exe` of 2.5.0.0, and check the same.

**If something goes wrong:** copy the backup over the program folder and the profiles, and double-click the `.reg` file.

## Not covered

- The auto updater. It downloads from GitHub, so it can only be tried once there is a release or beta.
- A PC that never had SRS, or lacks the Visual C++ files.
- The signed installer: a test build isn't signed, so Windows shows an unknown publisher.
