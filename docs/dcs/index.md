---
title: SRS in DCS
nav_order: 5
---

# SRS in DCS
{: .no_toc }

1. TOC
{:toc}

## Who can hear you

Someone hears you if one of their radios:

1. is on the same **frequency**, to within 500 Hz
2. uses the same **modulation**. An AM radio doesn't hear FM
3. has the same **encryption key**, if you use one. With a different key, they only hear noise
4. is within reach, if the server simulates **line of sight** or **distance**
5. isn't on the opposing **side**, if the server separates the two

There are no channels or rooms to join.

## Types of aircraft

| | What controls the radios | Examples |
|---|---|---|
| **Full cockpit control** | The cockpit controls the frequency, volume, guard and encryption, and often also push-to-talk and radio selection. SRS follows it | UH-1H, F-14, A-10C |
| **Partial cockpit control** | You tune the radios in the cockpit, but use SRS keys to select a radio and talk | F/A-18C, F-16C, AV-8B |
| **SRS control** | You do everything in the SRS overlay | Flaming Cliffs aircraft, ground commanders, spectators |

To find out about your aircraft, press [**?** in the overlay](keys.md#look-it-up-for-your-aircraft) or look it up under [Aircraft](aircraft.md).

If a radio is switched off in the cockpit, it's off in SRS too.

## Push-to-talk

You can talk with either of these:

- **an SRS key**, see [Controls](../client/controls.md)
- **the push-to-talk in your cockpit**, if SRS supports it in your aircraft and **Allow INCOCKPIT DCS Controlled PTT** is on

If your cockpit has a radio selector that SRS can read, it determines which radio you talk on. Otherwise, you select a radio with your SRS keys. To always use your SRS keys, turn on **ALWAYS allow SRS Hotkeys**. [SRS keys and cockpit controls](keys.md) covers this in detail.

## Types of radio

| Type | Summary |
|---|---|
| **AM, FM** | Standard radio |
| **Guard** | A second receiver that is always listening, usually on 243.0 or 121.5 AM. To talk on guard, tune your radio to it |
| **HAVEQUICK** | Only hears HAVEQUICK on the same frequency. Used by the F-5E, A-10C II and others |
| **SINCGARS** | Frequency-hopping FM. Only hears SINCGARS. For mods and radios you create yourself |
| **SATCOM** | Satellite radio. For mods and radios you create yourself |
| **MIDS** | The voice channels of Link 16, numbered 1 to 126. Not affected by range or terrain |
| **Intercom** | Reaches people in the same aircraft |

[HAVEQUICK, MIDS and other modes](radio-modes.md) explains how to use them, along with guard and retransmit.

{: .new }
The guard receiver now only hears the modulation of its radio. On a HAVEQUICK radio, it hears AM.

## Range and terrain

A server can turn on two limits:

- **Line of sight:** hills and the horizon weaken the signal, more so the higher they are and the lower you both fly. Low frequencies get round them better than high ones, and the sea is better than land for very low ones. Behind a small ridge you may still hear somebody through the noise, but not behind a mountain. AM below 30 MHz (HF) isn't affected, because it travels beyond the horizon.
- **Distance:** lower frequencies reach further. At 251 MHz, an ARC-210 reaches about 580 km, so the horizon usually comes first. The voice doesn't get quieter with distance. Noise covers it more and more instead.

DCS looks at the ground between you and the others one after the other, which can take a few seconds if there are many.

These limits don't apply to the intercom, MIDS or the server's [lobby frequencies](../server/settings.md#test-and-lobby-frequencies). They also don't apply to people without a position, such as those in [External AWACS Mode](../eam.md) without LotATC.

## Realistic radio behaviour

A server can also turn on:

- **IRL Radio Tx Behaviour:** a radio can't receive while you transmit on it.
- **IRL Radio Rx Behaviour:** if two people transmit on the same frequency at once, they interfere with each other.

## Hot mic

In some aircraft, the intercom can stay open all the time, so your crew hears you without a key press, background noise included. You can [turn it off in the aircraft](keys.md#turn-the-hot-mic-off), or use [voice detection](../client/settings.md#intercom-hot-mic-voice-detection) to transmit only while you speak.

## Control SRS from the DCS chat

You can tune your radios and set the transponder with [chat commands](chat.md).

## Expansion radios

A server can give extra radios to aircraft that have few. You control them in the overlay. If the cockpit selects your radio, as in the L-39 and F-4E, you can only talk on them with **ALWAYS allow SRS Hotkeys** on. To hide them, turn on **Disable Expansion Radios**.
