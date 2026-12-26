---
title: SRS in DCS
nav_order: 5
---

# SRS in DCS
{: .no_toc }

1. TOC
{:toc}

## Who hears you

Somebody hears you if one of their radios

1. is on the same **frequency**, within 500 Hz
2. has the same **modulation**: AM doesn't hear FM
3. has the same **encryption key**, if you use one. With another key they hear noise
4. can be reached, if the server limits **line of sight** or **distance**
5. isn't on the other **side**, if the server separates them

There are no channels or rooms to join.

## Three kinds of aircraft

| | What controls the radios | Examples |
|---|---|---|
| **Full cockpit** | The cockpit: frequency, volume, guard, encryption, often also push-to-talk and the radio switch. SRS only follows | UH-1H, F-14, A-10C |
| **Partly** | The cockpit tunes the radios, and your keys in SRS choose the radio and talk | F/A-18C, F-16C, AV-8B |
| **No radios of their own** | The SRS overlay does everything | Flaming Cliffs, ground commanders, spectators |

Press **?** in the overlay to [see which applies to yours](keys.md#look-it-up-for-your-aircraft), or look it up under [Aircraft](aircraft.md).

If a radio is off in the cockpit, it is off in SRS too.

## Push-to-talk

There are two, and either one talks:

- **the key in SRS** ([Controls](../client/controls.md))
- **the button in the cockpit**, if the aircraft reports it and **Allow INCOCKPIT DCS Controlled PTT** is on

Which radio they talk on is the choice of the cockpit where it has a switch, and of your SRS keys otherwise. **ALWAYS allow SRS Hotkeys** makes it your keys everywhere. [SRS keys and cockpit controls](keys.md) has the details for each kind of aircraft.

## Kinds of radio

| Kind | In short |
|---|---|
| **AM, FM** | The normal ones |
| **Guard** | A second frequency that a radio listens to all the time, usually 243.0 and 121.5 AM. You talk on it by tuning to it |
| **HAVEQUICK** | Hears only HAVEQUICK on the same frequency. In the F-5E, A-10C II and others |
| **SINCGARS** | FM radio that hops. Hears only SINCGARS. Only in mods |
| **SATCOM** | By satellite. Only in mods |
| **MIDS** | The voice channels of Link 16, 1 to 126. No limit by distance or terrain |
| **Intercom** | People in the same aircraft |

[HAVEQUICK, MIDS and other modes](radio-modes.md) explains how to use them, with guard and retransmit.

{: .new }
Guard on a radio only hears its own modulation. A HAVEQUICK radio hears AM on guard.

## Range and terrain

A server can turn on two limits:

- **Line of sight:** terrain between you weakens the signal, and then blocks it. AM below 30 MHz (HF) goes over the horizon, so it isn't affected.
- **Distance:** the lower the frequency, the farther it reaches. At 251 MHz that is just under 400 km. The last quarter gets quieter.

Intercom, MIDS and the [lobby frequencies](../server/settings.md#frequencies-with-a-special-meaning) of the server have no limits. People without a position, such as in [External AWACS Mode](../eam.md) without LotATC, have none either.

## Real radio behaviour

A server can also turn on:

- **IRL Radio Tx Behaviour:** while you talk on a radio, it hears nothing.
- **IRL Radio Rx Behaviour:** if two talk at the same time on a frequency, they disturb each other.

## Hot mic

In some aircraft the intercom can be open all the time. Your crew then hears you without a key, and your cockpit. [Where to turn it off](keys.md#turn-the-hot-mic-off). Turn on [voice detection](../client/settings.md#intercom-hot-mic-voice-detection) to send only while you speak.

## Without keys

The [DCS chat](chat.md) can tune your radios and set the transponder.

## Expansion radios

A server can give aircraft with few radios some more, which you use in the overlay. **Disable Expansion Radios** turns them off for you.
