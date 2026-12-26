---
title: Overlays
parent: The client
nav_order: 5
---

# Overlays
{: .no_toc }

Windows that stay above DCS and show your radios. DCS has to run in a window or borderless. For full screen and VR, use the [overlay inside DCS](../dcs/overlay.md).

1. TOC
{:toc}

## Radio overlay

![The radio overlay of an F-15C: HOTAS Controls](../images/overlay-hotas.png) ![The radio overlay of a Huey: Cockpit Controls](../images/overlay-cockpit.png)

Left an F-15C, whose radios you tune in SRS (*HOTAS Controls*). Right a Huey, whose radios you tune in the cockpit (*Cockpit Controls*).

Three radios, or five if the aircraft has more, with intercom and transponder.

- **Move** it by dragging. **Resize** it at the corner: everything grows with it.
- The slider at the bottom makes it transparent.
- **?** opens **Radio Capabilities**: what the cockpit of your aircraft controls, and what your keys in SRS do. [How to read it](../dcs/keys.md#look-it-up-for-your-aircraft).

### One radio

- **The light:** dark green is the selected radio, and it lights up while you talk. Orange is another radio that works, blue one that talks along with it, and red one that is off.
- **The digits:** green is quiet, white means somebody is talking, and red that you hear them on guard.
- **Click the light or the frequency** to select the radio.
- **Right click the frequency** to turn guard on or off.
- **The buttons** above and below the frequency change it by the size of that digit.
- **The slider** is the volume.

The buttons and the slider only work if the cockpit doesn't control them.

Next to the frequency:

| Text | Means |
|---|---|
| AM, FM | Modulation. **HQ** is [HAVEQUICK](../dcs/radio-modes.md#havequick), **SG** SINCGARS |
| G | Also listens on guard |
| C5 | Channel 5 |
| E3 | Encrypted with key 3 |
| A number of people | How many are tuned to it, if the server shows that |

### Tabs of a radio

- **Radio:** as above
- **Ch.:** your [presets](presets.md). **Reload** reads the files again, and **Create** makes one.
- **Enc:** [encryption](../dcs/encryption.md), for radios that have it

### Transponder

The mode codes, **IDENT** and the power switch. If the aircraft has its own transponder in DCS, use that one.

## AWACS overlay

![The AWACS overlay](../images/overlay-awacs.png)

Ten radios and an intercom, for controllers and [External AWACS Mode](../eam.md). It works as the small one, and has more:

- **ST** (simultaneous transmission): turn it on at the top, and mark the radios. Push-to-talk then talks on all of them.
- **Retransmit:** what this radio hears goes out on your other radios marked the same way, so that people on different frequencies hear each other. The server has to allow it with a [node limit](../server/settings.md) above 0.
- **Intercom number:** choose which intercom you are on. Everybody with the same number hears each other.
