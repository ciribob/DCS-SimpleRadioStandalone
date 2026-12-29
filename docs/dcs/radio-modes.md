---
title: HAVEQUICK, MIDS and other modes
parent: SRS in DCS
nav_order: 4
---

# HAVEQUICK, MIDS and other modes
{: .no_toc }

Most radios use plain AM or FM, but some have special modes. The same rule applies to all of them: **both radios must use the same mode and the same frequency**. A radio in HAVEQUICK mode doesn't hear AM, even on the same frequency.

1. TOC
{:toc}

## Overview

| Mode | Shown in the overlay | Heard by | Range and terrain | Sound |
|---|---|---|---|---|
| **AM**, **FM** | AM, FM | The same modulation | Apply | Radio. FM has a background tone |
| [**HAVEQUICK**](#havequick) | HQ | HAVEQUICK | Apply | Radio with its own background tone |
| [**SINCGARS**](#sincgars) | SG | SINCGARS | Apply | Same as FM |
| [**MIDS**](#mids) | Channel number and DL | MIDS | Don't apply | Digital, without cockpit sounds |
| [**SATCOM**](#satcom) | | SATCOM | Apply, but the signal doesn't fade | Clean, like the intercom |
| **Intercom** | | The same aircraft | Don't apply | Clean |

Range and terrain only matter if [the server turns them on](../server/settings.md#who-hears-whom).

## HAVEQUICK

A real HAVEQUICK radio changes frequency many times a second, which makes it hard to intercept or jam. SRS treats it as a separate mode.

| Aircraft | How to turn it on |
|---|---|
| **A-10C**, **A-10C II**, **F-5E** | On the AN/ARC-164, turn the leftmost frequency knob to **A** |
| **JF-17** | Select **TRS** on the radio. SRS also encrypts it, so you only understand others who use TRS with the same MAST or SLAV setting |

To use it:

1. Agree on a frequency before the flight.
2. Everyone tunes to it and turns on HAVEQUICK.
3. Check the overlay. It should say **HQ**, and everyone should see the **same frequency** there. Compare the frequency in the overlay, not the one in the cockpit.

Unlike the real system, SRS doesn't need a time of day (TOD) or word of the day (WOD).

{: .note }
HAVEQUICK is **not encryption**. Anyone who turns it on and tunes to your frequency can hear you. If you need secrecy, use [encryption](encryption.md) as well.

- **Guard:** the guard receiver still listens on AM, so you hear AM calls on 243.0. To reply, switch back to AM.
- **Realistic radio behaviour:** if the server has turned on **IRL Radio Tx Behaviour**, an AM radio can't receive while you transmit. A HAVEQUICK radio can, because real ones have a conference mode for two people who talk at the same time.
- **More than two at once:** if the server has turned on **IRL Radio Rx Behaviour**, a third voice garbles the call. Your own counts as one of them.
- **Background tone:** you can turn it off with **Enable HAVEQUICK Effect** in the [settings](../client/settings.md#radio-effects).

{: .new }
In 2.5.0.0, the guard receiver hears every modulation. It now hears only that of its radio, or AM on a HAVEQUICK radio.

## MIDS

MIDS provides the two voice channels of Link 16. You select a **channel from 1 to 126** instead of a frequency.

| Aircraft | Where to find it |
|---|---|
| **F/A-18C, E, F** and **EA-18G** | **MIDS A** and **MIDS B** on the up-front controller. Link 16 must be on |
| **JF-17** | **DATA** on COMM 2, once you've joined a datalink group. SRS takes the channel from the datalink. Channel 199 shares its voice channels with the Hornet, while 200 is separate. On 200, the overlay always shows channel 127, whatever the real one is |
| **External AWACS Mode** | A radio that you [add yourself](../eam.md#your-radios) |

- Everyone on the same channel hears each other, **at any distance** and behind terrain.
- MIDS has no guard and no encryption settings.
- It has its own tones. With **MIDS Tx & Rx Effect** off, you hear the normal radio tones instead.

## SINCGARS

SINCGARS is a family of frequency-hopping FM radios used by army helicopters. In SRS, a SINCGARS radio only hears SINCGARS on the same frequency.

None of the aircraft supported by SRS use this mode; their FM radios work as plain FM. It's available to mods, and for radios you create yourself in [External AWACS Mode](../eam.md#your-radios).

## SATCOM

SATCOM is satellite radio. It sounds clean and doesn't fade with distance. Like SINCGARS, it's only used by mods and by radios you create yourself.

If the server limits range or terrain, those limits still apply. The signal then cuts out without fading first.

## Guard

Many radios have a second receiver, usually on **243.0 AM** (UHF) or **121.5 AM** (VHF). It's always listening, whatever frequency you've tuned. The overlay shows **G** when it's on, and turns red when you receive a call on it.

- Turn it on in the cockpit, or right-click the frequency in the overlay.
- It only **receives**. To talk on guard, tune the radio to that frequency.
- It hears the modulation of its radio, or AM on a HAVEQUICK radio.

## Simultaneous transmission

This lets you talk on several radios with a single push-to-talk. In the F-14, the RIO sets the **XMTR SEL** switch to **BOTH**. Without an aircraft, for example as a commander, a spectator or in External AWACS Mode, turn it on in the [AWACS overlay](../client/overlays.md#awacs-overlay). Other aircraft can't do it.

## Retransmit

Your aircraft can relay transmissions between two of its radios, so that people on different frequencies can talk to each other through you. For example, you could link troops on FM with a jet on UHF.

1. The server must allow it, with a [node limit](../server/settings.md#who-hears-whom) above 0.
2. Turn on retransmit for **two** radios that are on different frequencies.

| Aircraft | How to turn it on |
|---|---|
| **F/A-18C** | Set the **RLY** switch to *PLAIN* or *CIPHER*. COMM 1 and COMM 2 must be at least 10 MHz apart, and you can't talk on them while it's on. *CIPHER* also needs the [KY-58](encryption.md#fa-18c) to be on |
| **OH-58D** | In the cockpit. It relays between FM1 and FM2, and you can't talk on them while it's on |
| **OH-6A** | In the cockpit. It relays between FM and UHF |
| **SA342**, aircraft that SRS doesn't know, commanders and spectators | In the overlay |

SRS doesn't relay calls received on guard or on a lobby frequency, or calls that your radio couldn't decrypt.

## If you can't hear each other

Compare these in the **overlay**, not in the cockpit:

1. The frequency
2. The mode: AM, FM, HQ or SG
3. The encryption: **E** with the same key on both sides, or no encryption on either
