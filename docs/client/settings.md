---
title: Settings tab
parent: The client
nav_order: 3
---

# Settings tab
{: .no_toc }

**Global settings** count always. **Profile settings** belong to the selected [profile](profiles.md), as the keys do. Every change is saved at once.

1. TOC
{:toc}

![The top of the Settings tab](../images/client-settings.png)

# Global settings

## Auto Connect

| Setting | Default | What it does |
|---|---|---|
| Auto Connect | On | Connects to the SRS server that your DCS server names |
| Auto Connect Prompt | Off | Asks before it does |
| Auto Connect Mismatch Prompt | On | Asks if you are already on another SRS server |

{: .new }
Up to 2.5.0.0, SRS connected even with **Auto Connect** off, and never asked.

## SRS interface

| Setting | Default | What it does |
|---|---|---|
| Reset Radio Overlay | | Puts the overlay back to its first place and size |
| Hide Overlay Taskbar Item | Off | The overlay has no button in the taskbar |
| Auto Refocus DCS | Off | Gives the keyboard back to DCS about 2 seconds after you used the overlay |
| Minimise to tray | Off | Minimised, SRS is only in the notification area |
| Start Minimised | Off | |
| Show Transmitter Name | On | Shows who is talking, if the server allows it |
| Dark Mode | Off | |

## Microphone

| Setting | Default | What it does |
|---|---|---|
| Microphone Noise Suppression | On | Takes engine, fan and keyboard noise out of your voice |

## Incoming audio

| Setting | Default | What it does |
|---|---|---|
| Incoming Audio Automatic Gain Control | On | Makes quiet and loud voices about equally loud |
| Max Gain (dB) | 40 | How much it may boost |
| Target Level | 14000 | How loud voices should become |
| Noise Suppression | On | Takes noise out of the voices of others |

## Intercom hot mic voice detection

Some aircraft have an open intercom. With voice detection it only sends while you speak.

| Setting | Default | What it does |
|---|---|---|
| Use Voice Detection (VOX) on Intercom Hot Mic | Off | |
| Minimum transmission length | 300 ms | How long it stays open after you spoke |
| Sensitivity | 3 | Higher misses less, but lets more noise through |
| Threshold | -59 dB | Quieter sound doesn't count |

## Recording

See [Recording](recording.md).

## Miscellaneous

| Setting | Default | What it does |
|---|---|---|
| Auto Select Profile For Aircraft | Off | Changes the [profile](profiles.md) with the aircraft |
| Check for beta updates | Off | Also offers beta versions |
| Set SRS Path for DCS | | Tells DCS where this client is, so that it can start it |
| Require Admin | Off | Starts SRS as administrator. Needed if DCS runs as administrator |
| Allow VAICOM TX Inhibit | Off | [VAICOM](other-programs.md#vaicom) may hold back your voice while you talk to it |
| Allow More Controller Input Devices | Off | See [Controls](controls.md) |
| Allow XInput Controller | Off | See [Controls](controls.md) |
| Play connection sounds | On | A tone when you connect or lose the connection |

# Profile settings

## Controls and cockpit

How these work together with the buttons in the cockpit: [SRS keys and cockpit controls](../dcs/keys.md).

| Setting | Default | What it does |
|---|---|---|
| Radio Switch works as Push To Talk (PTT) | Off | The keys of the radios select and talk |
| Auto Select First Channel Preset | On | Tunes to the first [preset](presets.md) when a radio appears |
| ALWAYS allow SRS Hotkeys | Off | Your keys select a radio even if the cockpit has a switch for it. Then the switch in the cockpit has no effect |
| ALWAYS allow Transponder Overlay Controls | Off | You can use the transponder in the overlay even if the cockpit has one |
| Allow INCOCKPIT DCS Controlled PTT | On | The push-to-talk in the cockpit works in SRS |
| Rotary Style Frequency Increment/Decrement | Off | 123.900 goes to 123.000, not 124.000, as on a real dial |
| PTT Release Delay, PTT Start Delay | 0 ms | Talks a little longer, or starts later. Only for keys in SRS |
| Disable Expansion Radios | Off | You don't get the extra radios that a server can add |
| Channel Presets Configuration | Both | Uses your [presets](presets.md), those of the server, or both |
| Allow the Server to configure EAM radios if set | On | See [External AWACS Mode](../eam.md) |
| Instructor Mode | Off | See [External AWACS Mode](../eam.md#instructor-mode) |

## Radio effects

| Setting | Default | What it does |
|---|---|---|
| Radio Rx Effects, Radio Tx Effects | On | Tones at the start and end when others talk (Rx) and when you do (Tx) |
| Radio and Intercom Transmit Start / End Effect | | Which tone. Each WAV file in `AudioEffects` whose name starts like the ones there can be chosen, also silent ones |
| Radio Encryption Effects | On | The tones of the KY-58. Needs Rx or Tx effects |
| MIDS Tx & Rx Effect | On | The tones of MIDS. Needs Rx or Tx effects |
| Dry/Wet Radio Voice Effect | 100% | How much voices sound like a radio. 0% is clean |
| Enable Per Radio Model Effects | On | Each type of radio has its own sound |
| Enable Clipping Effect | Off | Loud voices distort |
| Enable FM Radio Tone | On | The tone under FM radio |
| Enable HAVEQUICK Effect | On | The tone of HAVEQUICK |
| Enable Background Radio Effects | On | Radio noise under voices. **Noise Gain** and **HF Noise Gain** change its level |
| Enable Ambient Cockpit Effects | On | You hear the cockpit of whoever is talking |
| Enable Ambient Intercom Effects | Off | The same on the intercom |
| Ambient Cockpit Effect Volume | 100% | |

## Audio

Where you hear each radio, from left to right. Different places make it much easier to follow two radios at once.
