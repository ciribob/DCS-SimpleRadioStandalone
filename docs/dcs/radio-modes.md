---
title: HAVEQUICK, MIDS and other modes
parent: SRS in DCS
nav_order: 4
---

# HAVEQUICK, MIDS and other modes
{: .no_toc }

Most radios are plain AM or FM. Some have a mode of their own. The rule is the same for all: **both sides need the same mode and the same frequency**. A radio on HAVEQUICK doesn't hear one on AM, even on the same frequency.

1. TOC
{:toc}

## At a glance

| | In the overlay | Who hears it | Range and terrain | Sound |
|---|---|---|---|---|
| **AM**, **FM** | AM, FM | The same modulation | Count | Radio, FM with a tone |
| [**HAVEQUICK**](#havequick) | HQ | HAVEQUICK | Count | Radio with a tone of its own |
| [**SINCGARS**](#sincgars) | SG | SINCGARS | Count | Like FM |
| [**MIDS**](#mids) | The channel and DL | MIDS | Don't count | Digital, without cockpit noise |
| [**SATCOM**](#satcom) | | SATCOM | Count, but it doesn't get quieter before it ends | Clean, like the intercom |
| **Intercom** | | The same aircraft | Don't count | Clean |

Range and terrain only count if [the server turns them on](../server/settings.md).

## HAVEQUICK

The real radio jumps between frequencies many times a second, so that nobody can listen in or jam it. In SRS it is a mode of its own.

| Aircraft | How to turn it on |
|---|---|
| **A-10C**, **A-10C II** | AN/ARC-164: turn the first digit of the frequency to **A** |
| **F-5E** | AN/ARC-164: turn the first digit of the frequency to **A** |
| **JF-17** | The **TRS** mode of the radio. SRS also encrypts it, so only others in TRS with the same MAST or SLAV setting understand you |

How to use it:

1. Agree on a frequency before the flight.
2. Everybody tunes to it and turns HAVEQUICK on.
3. Look at the overlay: it has to say **HQ**, and everybody needs the **same frequency there**. Compare that one, not the digits in the cockpit.

What is simpler than in reality: SRS needs no time of day and no word of the day.

{: .note }
HAVEQUICK is **not encryption**. Anybody who turns it on and has the frequency hears you. For secrets, use [encryption](encryption.md) as well.

- **Guard:** the guard receiver stays on AM, so you still hear AM calls on 243.0. To answer, switch to AM.
- **Real radio behaviour:** if the server has **IRL Radio Tx Behaviour** on, an AM radio is deaf while you talk. A HAVEQUICK radio still hears.
- **The tone:** **Enable HAVEQUICK Effect** in the [settings](../client/settings.md#radio-effects) turns it off.

{: .new }
In 2.5.0.0, guard hears every modulation. Now it hears that of its radio, and AM on a HAVEQUICK radio.

## MIDS

The two voice channels of Link 16. You choose a **channel from 1 to 126**, not a frequency.

| Aircraft | Where |
|---|---|
| **F/A-18C, E, F** and **EA-18G** | **MIDS A** and **MIDS B**, on the up-front panel. Link 16 has to be on |
| **JF-17** | The **DATA** mode of COMM 2, once you are in a datalink group. SRS takes the channel from the datalink. On radio channel 199 it shares the channels with the Hornet, and 200 is separate |
| **External AWACS Mode** | A radio you [add yourself](../eam.md#your-radios) |

- Everybody on the same channel hears each other, **at any distance** and behind terrain.
- There is no guard and no encryption to set.
- It has no start tone, and an end tone of its own. **MIDS Tx & Rx Effect** in the settings turns that off.

## SINCGARS

FM radios that jump between frequencies, as in Army helicopters. In SRS they hear only SINCGARS on the same frequency.

None of the aircraft that come with SRS uses it: their FM radios are plain FM. It is there for mods, and for radios you make yourself in [External AWACS Mode](../eam.md#your-radios).

## SATCOM

Radio by satellite. It sounds clean and doesn't fade. As with SINCGARS, only mods and your own radios use it.

If the server limits range and terrain, they still count, and the call ends there without getting quieter first.

## Guard

Many radios have a second receiver, usually on **243.0 AM** (UHF) or **121.5 AM** (VHF). It listens all the time, whatever you are tuned to. The overlay shows a **G**, and a call on it in red.

- Turn it on in the cockpit, or in the overlay with a right click on the frequency.
- You only **listen** on it. To talk on guard, tune the radio to that frequency.
- It hears the modulation of its radio, and on a HAVEQUICK radio AM.

## Talking on several radios at once

With **simultaneous transmission**, one push-to-talk sends on all the radios you mark. In the F-14, the transmitter selector in the cockpit does it. Elsewhere, turn it on in the [overlay](../client/overlays.md) or in External AWACS Mode.

## Retransmit

Your radios pass on what one of them hears, so that people on different frequencies can talk to each other through you. For example, troops on FM and a jet on UHF.

1. The server has to allow it with a [node limit](../server/settings.md) above 0.
2. Mark **two** radios on different frequencies.

| Aircraft | Where |
|---|---|
| **F/A-18C** | **RLY** switch: *PLAIN* or *CIPHER*. COMM 1 and COMM 2 have to be at least 10 MHz apart, and you can't talk on them meanwhile |
| **OH-58D**, **OH-6A** | In the cockpit |
| **SA342**, and some radios of the **A-29B**, **SH-60B** and **UH-60L** | In the overlay |

SRS doesn't pass on what came in on guard or on a lobby frequency, or what your radio couldn't decrypt.

## You don't hear each other?

Compare all of this in the **overlay**, not in the cockpit:

1. The frequency
2. The mode: AM, FM, HQ or SG
3. The encryption: **E** and the same key, or none on both sides
