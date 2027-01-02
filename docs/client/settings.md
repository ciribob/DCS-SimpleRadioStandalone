---
title: Settings tab
parent: The client
nav_order: 3
---

# Settings tab
{: .no_toc }

**Global settings** always apply. **Profile settings** belong to the selected [profile](profiles.md), like your key bindings. Changes are saved immediately.

1. TOC
{:toc}

![The top of the Settings tab](../images/client-settings.png)

# Global settings

## Auto Connect

| Setting | Default | What it does |
|---|---|---|
| Auto Connect | On | Connects to the SRS server that your DCS server announces |
| Auto Connect Prompt | Off | Asks before connecting |
| Auto Connect Mismatch Prompt | On | Asks before switching if you're already connected to a different SRS server |

{: .new }
In 2.5.0.0 and earlier, SRS connected even if **Auto Connect** was off, and ignored **Auto Connect Prompt**.

## SRS interface

| Setting | Default | What it does |
|---|---|---|
| Reset Radio Overlay | | Returns the overlay to its original position and size |
| Hide Overlay Taskbar Item | Off | Hides the overlay's taskbar button |
| Auto Refocus DCS | Off | Returns focus to DCS about 2 seconds after you use the radio overlay |
| Minimise to tray | Off | When minimised, SRS only appears in the notification area |
| Start Minimised | Off | Starts hidden in the notification area. Double-click the icon there to open the window |
| Show Transmitter Name | On | Shows who is talking, if the server allows it |
| Dark Mode | Off | Uses dark colours |

## Microphone

| Setting | Default | What it does |
|---|---|---|
| Microphone Noise Suppression | On | Removes background noise, such as fans and keyboards, from your voice |

## Transmission output

This is the sound of the other people's radios.

| Setting | Default | What it does |
|---|---|---|
| Transmission Output Automatic Gain Control | On | Evens out the volume of quiet and loud voices |
| Max Gain (dB) | 40 | The most it can amplify a quiet voice |
| Target Level | -8 dBFS | The volume it aims for. 0 is the loudest, and -18 to -9 is recommended |
| Attack (ms) | 20 | How fast it turns down a loud voice. Lower is faster |
| Release (ms) | 80 | How fast it turns up a quiet voice. Lower is faster |

## Intercom hot mic voice detection

In some aircraft, the intercom has a hot mic that transmits all the time. With voice detection, it only transmits while you speak.

| Setting | Default | What it does |
|---|---|---|
| Use Voice Detection (VOX) on Intercom Hot Mic | Off | Turns voice detection on |
| Minimum transmission length | 300 ms | How long it keeps transmitting after you stop speaking |
| Threshold | -59 dB | Ignores sounds quieter than this |

## Recording

See [Recording](recording.md).

## Miscellaneous

| Setting | Default | What it does |
|---|---|---|
| Auto Select Profile For Aircraft | Off | Selects the [profile](profiles.md) that matches your aircraft |
| Check for beta updates | Off | Also offers beta versions |
| Set SRS Path for DCS | | Tells DCS where to find this client, so that it can start it for you |
| Require Admin | Off | Runs SRS as administrator. Needed if DCS does. Restart SRS after changing it |
| Allow VAICOM TX Inhibit | Off | [VAICOM](other-programs.md#vaicom) can mute you while you give it a command |
| Allow More Controller Input Devices | Off | See [Controls](controls.md) |
| Allow XInput Controller | Off | See [Controls](controls.md) |
| Play connection sounds | On | Plays a sound when you connect or disconnect |

# Profile settings

## Controls and cockpit

[SRS keys and cockpit controls](../dcs/keys.md) explains how these settings interact with the controls in your cockpit.

| Setting | Default | What it does |
|---|---|---|
| Radio Switch works as Push To Talk (PTT) | Off | The keys that select a radio also transmit while you hold them |
| Auto Select First Channel Preset | On | Tunes each radio to its first [preset](presets.md) when you enter an aircraft, if you select radios in SRS |
| ALWAYS allow SRS Hotkeys | Off | Your SRS keys always select the radio. If the cockpit has a radio selector, SRS ignores it |
| ALWAYS allow Transponder Overlay Controls | Off | You control the transponder in the overlay, even if SRS can read the one in the cockpit |
| Allow INCOCKPIT DCS Controlled PTT | On | The cockpit's push-to-talk transmits in SRS |
| Rotary Style Frequency Increment/Decrement | Off | Each digit turns like a real dial: raising the tenths of 123.900 gives 123.000 instead of 124.000 |
| Push To Talk Release Delay, Push To Talk Start Delay | 0 ms | Keeps transmitting for a moment after you release the key, or waits before starting. Only affects SRS keys |
| Disable Expansion Radios | Off | Hides the extra radios that a server can add to your aircraft |
| Channel Presets Configuration | Both | Which [presets](presets.md) you see: `USE_CLIENT_ONLY` your own, `USE_SERVER_ONLY_IF_SET` the server's if it has any, or `USE_CLIENT_AND_SERVER_IF_SET` both |
| Allow the Server to configure EAM radios if set | On | Uses the server's radios in [External AWACS Mode](../eam.md#your-radios), if it sends any |
| Instructor Mode | Off | Lets you join the intercom of an aircraft, see [Instructor Mode](../eam.md#instructor-mode) |

## Radio effects

| Setting | Default | What it does |
|---|---|---|
| Radio Rx Effects, Radio Tx Effects | On | Plays tones at the start and end of transmissions you receive (Rx) or send (Tx) |
| Radio and Intercom Transmit Start / End Effect | | Selects the tone. To add your own, put a WAV file in `AudioEffects` with a name that starts like the existing ones. For the intercom, there are silent ones too. For radios, turn off the Rx and Tx effects instead |
| Radio Encryption Effects | On | Plays KY-58 tones on encrypted transmissions. Requires the Rx or Tx effects |
| MIDS Tx & Rx Effect | On | Plays the MIDS tones instead of the normal ones. Requires the Rx or Tx effects |
| Dry/Wet Radio Voice Effect | 100% | How strong the radio sound is. 0% leaves voices clean, but you still hear the start and end tones and cockpit sounds |
| Enable Per Radio Model Effects | On | Gives each type of radio its own sound |
| Enable Clipping Effect | Off | Distorts loud voices |
| Enable FM Radio Tone | On | Plays a background tone on FM. Requires background effects |
| Enable HAVEQUICK Effect | On | Plays a background tone on HAVEQUICK. Requires background effects |
| Enable Background Radio Effects | On | Adds background noise. **Noise Gain** adjusts it |
| Enable Ambient Cockpit Effects | On | Plays the cockpit sound of the person who's talking |
| Enable Ambient Intercom Effects | Off | Also plays cockpit sounds on the intercom |
| Ambient Cockpit Effect Gain Offset (dB) | 0 | Makes cockpit sounds louder or quieter, from -60 to 20 dB. They are never louder than the voice |

## Audio

Sets the stereo position of each radio, from left to right. Placing radios in different positions makes it easier to follow two conversations at once.
