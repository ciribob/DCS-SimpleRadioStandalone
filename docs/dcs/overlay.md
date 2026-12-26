---
title: Overlay inside DCS
parent: SRS in DCS
nav_order: 2
---

# Overlay inside DCS

SRS can show your radios inside DCS, including in **full screen and VR**. This overlay is for display only, so you can't click its radios.

Press **Left Ctrl + Left Shift + Esc** to switch between its modes: full, minimum, minimum with volume, active radios only, and hidden. In full mode, you can move it by dragging its title bar. DCS remembers the mode and the position. It has room for eight lines, so an aircraft with many radios doesn't fit.

## Key bindings

![DCS-SRS under Options, Controls in DCS](../images/dcs-options-controls.png)

In DCS, go to **Options > Controls** and select **DCS-SRS** in the first list, where it's sorted among the aircraft. You can bind a key or a joystick button to each of these:

| Name | What it does |
|---|---|
| Overlay: cycle mode | Switches to the next mode |
| Overlay: show / hide | Shows or hides the overlay |
| Overlay: full | Shows all details of each radio |
| Overlay: minimum | Shows one line per radio |
| Overlay: minimum with volume | Also shows the volume |
| Overlay: transmit / receive only | Only shows radios that are transmitting or receiving |

## Options in DCS

![DCS-SRS under Options, Special in DCS](../images/dcs-options-special.png)

In DCS, go to **Options > Special** and select **DCS-SRS** at the end of the list. This is also where you turn **Auto Launch SRS** on or off:

| Option | Default | What it does |
|---|---|---|
| Show DCS SRS Overlay by Default | On | Shows the overlay when a mission starts |
| Auto Launch SRS | On | Starts the client when you join a server that [announces its SRS server](../server/auto-connect.md). If you've moved SRS or installed it by hand, press **Set SRS Path for DCS** in the [client settings](../client/settings.md#miscellaneous) once, so that DCS can find it |
| DCS SRS Overlay Compact Mode | Off | Replaces the frequency with the name of the person talking, instead of adding the name after it. The server has to show names for this |
| DCS SRS Overlay Help Text | On | Explains what to do while SRS isn't connected. When off, it only says *SRS not connected* |
