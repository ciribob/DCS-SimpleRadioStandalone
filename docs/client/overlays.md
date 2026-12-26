---
title: Overlays
parent: The client
nav_order: 5
---

# Overlays
{: .no_toc }

The overlays are windows that stay on top of DCS and show your radios. DCS has to run in a window or in borderless mode. For full screen or VR, use the [overlay inside DCS](../dcs/overlay.md).

1. TOC
{:toc}

## Radio overlay

![The radio overlay of an F-15C, titled HOTAS Controls](../images/overlay-hotas.png) ![The radio overlay of a Huey, titled Cockpit Controls](../images/overlay-cockpit.png)

*Left: an F-15C. You control its radios in SRS (**HOTAS Controls**). Right: a Huey. You control its radios in the cockpit (**Cockpit Controls**).*

It shows three radios, or up to five if your aircraft has more, plus the intercom and the transponder.

- **Move** it by dragging, and **resize** it from the corner. Everything in it scales with the window.
- The slider at the bottom changes its transparency.
- **?** opens the **Radio Capabilities** window, which shows what the cockpit controls and what you control in SRS. See [how to read it](../dcs/keys.md#look-it-up-for-your-aircraft).

### A radio

- **The light** shows the state of the radio:
  - green: selected. It brightens while you transmit
  - orange: working, but not selected
  - blue: transmits together with the selected radio
  - red: off
- **The frequency** is green when nobody is talking and white when you're receiving. It turns red if you're receiving on guard.
- **Click the light or the frequency** to select the radio.
- **Right-click the frequency** to turn guard on or off.
- **The buttons** above and below the frequency change that digit.
- **The slider** changes the volume.

You can only use the buttons and the slider if the cockpit doesn't control that function.

If the server allows it, the frequency is replaced by the name of the person who's talking. You may also see:

| Text | Meaning |
|---|---|
| AM, FM | The modulation. **HQ** stands for [HAVEQUICK](../dcs/radio-modes.md#havequick), and **SG** for SINCGARS |
| G | Guard is on |
| C5 | Channel 5 |
| E3 | Encrypted with key 3 |
| RX | This radio can only receive |
| DL | A [MIDS](../dcs/radio-modes.md#mids) channel |
| 👤3 | Three other people are on this frequency. Only if the server shows it |

### Tabs

- **The first tab** has the name of the radio and shows the view described above.
- **Ch.:** your [preset channels](presets.md). **Reload** reads the files again. **Create** makes a new one, and only appears if the radio has no channels.
- **Enc:** [encryption](../dcs/encryption.md), if the radio supports it.

### Transponder

Shows the transponder's codes, the **IDENT** button and the power light. If your aircraft has a transponder that SRS can read, use the one in the cockpit.

## AWACS overlay

![The AWACS overlay](../images/overlay-awacs.png)

This overlay has ten radios and an intercom, for controllers and [External AWACS Mode](../eam.md). It works like the radio overlay, and only one of the two can be open. To tune a radio here, you can also click the frequency, type a new one and press Enter. To select a radio, click its light.

It adds:

- **Simultaneous transmission:** turn it on at the bottom right, then press **ST** on up to three radios. Push-to-talk now transmits on all of them, as well as on the selected radio.
- **Retransmit:** press **RT** on at least two radios. What one of them receives is sent out on the others, so people on different frequencies can hear each other. The radio overlay has this button too. The server must allow it with a [node limit](../server/settings.md#who-hears-whom) above 0.
- **Intercom number:** everyone who chooses the same number, from 1 to 30, shares an intercom.
