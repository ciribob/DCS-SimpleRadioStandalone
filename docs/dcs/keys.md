---
title: SRS keys and cockpit controls
parent: SRS in DCS
nav_order: 1
---

# SRS keys and cockpit controls
{: .no_toc }

You can choose a radio and talk with **keys you set in SRS**, or with **buttons and switches of the cockpit** that you bind in DCS. Which of them count depends on the aircraft and on your settings.

1. TOC
{:toc}

## Three ways to set it up

Pick the column that sounds like you, set the three settings, and bind only what says **Yes**.

| | "I want to use in-game controls only" ¹ | "I want a key for each radio" | "I want two buttons for any number of radios" |
|---|---|---|---|
| **Settings** | | | |
| Radio Switch works as Push To Talk (PTT) | Off | **On** | Off |
| ALWAYS allow SRS Hotkeys | Off | **On** | **On** |
| Allow INCOCKPIT DCS Controlled PTT | **On** | Off | Off |
| **Keys in SRS** | | | |
| Radio 1, Radio 2 and so on | No | **Yes** | No |
| Push To Talk - PTT | No | No | **Yes** |
| Select Next Radio | No | No | **Yes** |
| **Keys in DCS** | | | |
| The radio controls of the aircraft ² | **Yes** | No | No |

¹ Only in some aircraft. [**?** in the overlay](#look-it-up-for-your-aircraft) tells you whether yours can.<br>
² Those that move the button in the cockpit. [Which one that is](#which-push-to-talk-to-bind-in-dcs) differs. If there is one for SRS, or that doesn't open the radio menu, try it first.

- **A key for each radio** is the easiest, and works the same in **every** aircraft, as do the two buttons.
- **In-game controls only** is the most realistic. These are the settings SRS starts with, and a UH-1H needs nothing else.
- [First steps](../quick-start.md#2-decide-how-you-want-to-talk) goes through each of them.
- You can mix them: make a [profile](../client/profiles.md) for the aircraft that differ, and turn on **Auto Select Profile For Aircraft**.
- For the intercom, **Special Intercom Select & PTT** works with all three.

## Look it up for your aircraft

1. Start SRS and sit in the aircraft.
2. On the **General** tab, press **Toggle Radio Overlay**, or your key for **Overlay Toggle**.
3. Press **?** at the top right of the overlay. The **Radio Capabilities** window opens.

![Radio Capabilities of a Huey: all in the cockpit](../images/capabilities-huey.png) ![Radio Capabilities of an F-15C: nothing in the cockpit](../images/capabilities-f15c.png)

On the left a Huey, where the cockpit does everything. On the right an F-15C, where SRS does.

| Line | What it is about |
|---|---|
| **Intercom Hot Mic** | The cockpit can keep the intercom open |
| **DCS IFF** | SRS reads the transponder of the cockpit |
| **DCS Radio Switch Controls** | The cockpit chooses the radio you talk on |
| **DCS PTT Controls** | The push-to-talk in the cockpit talks in SRS |
| The text below | A hint for this aircraft, such as a switch it needs |

| It says | Means |
|---|---|
| **Available in Cockpit** | The cockpit does it |
| **Available in Cockpit - Disabled in SRS** | It could, but one of [your settings](#three-settings-change-the-rules) turns it off |
| **Not Available - SRS Overlay Controls Only** | Use your SRS keys or the overlay |
| **Not Available** | This aircraft has no hot mic |
| **Unknown** | SRS gets nothing from DCS. Sit in an aircraft first, or see [Troubleshooting](../troubleshooting.md) |

The window follows you when you change the aircraft or seat. Other seats can have other controls: the pilot of a Huey has the switch and push-to-talk of the cockpit, the other seats use SRS keys. Close it before you go on clicking in SRS; your keys work meanwhile.

What the window says comes from the **Lua script of the aircraft**, which SRS runs in DCS. SRS only adds *Disabled in SRS* from your settings. If it is wrong for an aircraft, its script needs a correction: [Aircraft integration](../developers/aircraft-integration.md#what--shows).

The title of the overlay tells you the most important part at a glance: **Cockpit Controls** means the cockpit chooses the radio, and **HOTAS Controls** that you do in SRS. [Aircraft](aircraft.md) has the list of all.

## Two places for keys

| | SRS | DCS |
|---|---|---|
| Where | **Controls** tab of SRS | **Options > Controls**, for the aircraft |
| What it does | Tells SRS directly | Moves a button or switch in the cockpit. SRS reads its position |
| Works in | Every aircraft, and without DCS | Aircraft whose script reads that button |

SRS doesn't know which key you bound in DCS. If the button in the cockpit doesn't move, SRS doesn't notice anything.

The keys under **Options > Controls > DCS-SRS** are something else: they only change the [overlay inside DCS](overlay.md).

### Which push-to-talk to bind in DCS

SRS watches the **button in the cockpit**, or asks the radio of the aircraft. A key in DCS works for SRS if SRS notices it there, and not otherwise. Many aircraft have two keys for the same button: *(call radio menu)* opens the DCS radio menu, and *(VOIP)* is for voice. Which of them SRS notices is **different for each aircraft**.

Measured in DCS 2.9.34, in the pilot's seat:

| Aircraft | Bind this in DCS | This doesn't work with SRS |
|---|---|---|
| **UH-1H** | *Pilot's radio trigger RADIO (call radio menu)* and *ICS (call radio menu)* | *(VOIP)* |
| **AH-64D** | *PTT/RTS Switch - RADIO/Left (call radio menu)* and *ICS/Right (call radio menu)* | *(VOIP)* |
| **F-5E** | *UHF Radio Microphone Button (call radio menu)* | *(VOIP)* |
| **MiG-21bis** | *Intercomm menu* | *VOIP Talk* |
| **A-10C**, **A-10C II** | *HOTAS MIC Switch Forward*, *Down* and *Aft*, each with *(VOIP)* | *(call radio menu)* |
| **Mi-8** | *Radio trigger - RADIO (VOIP)* and *ICS (VOIP)* | *(call radio menu)* wasn't measured |
| **M-2000C** | *V/UHF GREEN Radio PTT* and *UHF RED Radio PTT* | *VOIP PTT* |
| **F-14** | *Mic Button UHF1 (ARC-159)*, *UHF2 (ARC-182)* and *ICS*. Those with *SRS or VoIP Only / No Menu* don't open the menu | |
| **F-4E** | *Microphone Switch - SRS/VOIP only* | |
| **MB-339** | *SRS PTT - COMM1*, *COMM2* and *Intercom (No Menu)* | |
| **Mi-24P** | *Radio trigger - RADIO* and *ICS*. Both kinds work, *(VOIP)* doesn't open the menu | |
| **P-51D** | *COMM Push to talk*. Both kinds work | |
| **MiG-15bis**, **F-86F** | *Microphone Button*. Both kinds work | |
| **L-39** | *Radio Button* and *INT Button*. Both kinds work | |
| **CH-47F** | The *XMIT* and *ICS* trigger of the cyclic | *Radio Button (VOIP)*, *INT Button (VOIP)* |
| **OH-58D** | Nothing found. Use a push-to-talk in SRS | *PTT (VOIP Radio)*, *PTT (VOIP Intercom)* |

In the UH-1H, AH-64D, F-5E and MiG-21, the key that works also opens the DCS radio menu. If that bothers you, use [keys in SRS](#three-ways-to-set-it-up) instead.

For an aircraft that isn't here, or after an update of DCS:

1. Bind one of the keys, sit in the cockpit and press it.
2. Watch the light of the radio in the overlay. If it changes, SRS hears you.
3. If it doesn't, try the other key.

## Who chooses the radio

**Only one of the two does, never both.** If the aircraft has a radio switch that SRS reads, the cockpit chooses. SRS then ignores its own radio keys, clicks on the overlay, and other programs that select a radio.

**Push-to-talk is different: either one is enough.** The key in SRS and the button in the cockpit both talk on the chosen radio.

| Kind of aircraft | Examples | Choose the radio with | Talk with |
|---|---|---|---|
| **A button for each radio** | A-10C, A-10C II, F-14, F-4E, M-2000C, T-45 | The button in the cockpit, while you hold it | The same button |
| **Selector and push-to-talk** | UH-1H, Mi-8, Mi-24P, AH-64D, CH-47F, OH-58D, UH-60L | The selector in the cockpit | The cockpit's push-to-talk, or your SRS key |
| **Selector only** | Ka-50, C-101, SA342, OH-6A | The selector in the cockpit | Your SRS key |
| **Push-to-talk only** | F-5E, F-86F, MiG-15, MiG-21, P-51D | Your SRS keys. Most have one radio | The cockpit's push-to-talk, or your SRS key |
| **Neither** | F/A-18C, F-16C, F-15E, AV-8B, JF-17 | Your SRS keys | Your SRS key |
| **Flaming Cliffs** | F-15C, Su-27, A-10A | Your SRS keys | Your SRS key |

{: .warning }
In aircraft with **a button for each radio**, no radio is chosen while none of these buttons is held. Your SRS push-to-talk alone then does nothing. Bind the buttons in DCS, or turn on **ALWAYS allow SRS Hotkeys**.

Some buttons in the cockpit do two things. In the Huey, pressing the trigger halfway talks on the intercom and fully on the chosen radio. In the AH-64D, one direction of the switch is the intercom and the other the radio.

## Three settings change the rules

They are on the **Settings** tab under the profile settings, so each [profile](../client/profiles.md) can have its own.

| Setting | Default | What changes |
|---|---|---|
| **ALWAYS allow SRS Hotkeys** | Off | On: you choose the radio in SRS in every aircraft, and the switch in the cockpit no longer counts. The push-to-talk in the cockpit still talks, but on the radio **you chose in SRS** |
| **Allow INCOCKPIT DCS Controlled PTT** | On | Off: the button in the cockpit no longer talks, only your SRS key does. The radio is still chosen in the cockpit |
| **Radio Switch works as Push To Talk (PTT)** | Off | On: your keys for **Radio 1** to **Radio 10** choose and talk while you hold them |

Together they give you:

| ALWAYS allow SRS Hotkeys | Allow INCOCKPIT PTT | Radio chosen in | Talk with |
|---|---|---|---|
| Off | On | The cockpit, if it can | Both |
| Off | Off | The cockpit, if it can | SRS key |
| On | On | SRS | Both, on the radio chosen in SRS |
| On | Off | SRS | SRS key |

Watch out for two combinations:

- **ALWAYS allow SRS Hotkeys with a button for each radio:** the F-14's button for the second radio then talks on whatever you chose in SRS, and so does its intercom button. If you use the buttons in the cockpit, leave it off.
- **Radio Switch works as Push To Talk where the cockpit chooses:** your key for radio 2 talks, but on the radio the cockpit has chosen.

What these settings **don't** change is who tunes the radio. Frequency, volume, guard and encryption belong to the cockpit or to the overlay for each radio, as the aircraft decides. [Presets](../client/presets.md) up and down need both: a radio that is tuned in the overlay, and the choice of radio in SRS.

## Intercom

| What | How |
|---|---|
| **Special Intercom Select & PTT** (SRS key) | Always talks on the intercom, if the aircraft has one. It doesn't matter who chooses the radio, and the choice stays as it is |
| **Intercom Select** (SRS key) | Chooses the intercom, like a radio. Ignored where the cockpit chooses |
| **Intercom button in the cockpit** | Talks on the intercom, if the aircraft has one that SRS reads |
| **Hot mic** | Open while the switch in the cockpit says so. It pauses while you talk on a radio |

The settings above don't close a hot mic, so you keep it even if you use the same SRS keys everywhere. [Turn it off in the aircraft](#turn-the-hot-mic-off). To send only while you speak, use [voice detection](../client/settings.md#intercom-hot-mic-voice-detection).

{: .new }
**?** always says so. In 2.5.0.0 it shows *Disabled in SRS* for the hot mic with some settings, although it stays open. It is also wrong there for the AH-6J, F4U, Hawk, Hercules, MB-339, MiG-19, OH-6A and Yak-52.

### Turn the hot mic off

| Aircraft | Where | Set it to |
|---|---|---|
| **UH-1H** | **INT** switch on the signal panel | Off |
| **AH-64D** | **ICS** mode switch on the COMM panel | **PTT**. *VOX* and *HOT MIC* both open it |
| **F-14** | **ICS function selector** | **COLD MIC**. *HOT MIC* and *RADIO OVERRIDE* both open it |
| **F-15E** | **MIC** switch | Off |
| **Mi-24P** | **ICS / RADIO** switch on the radio panel | **RADIO** |
| **C-101** | **HOT MIC TALK** breaker on the audio panel | Pushed in |
| **SA342 Gazelle** | In DCS: **Options > Special > SA342** | Tick **Disable Intercom hot mic** |
| **MB-339** | **INT** knob on the ICS panel | Pushed in |

In the AH-64D, F-14, F-15E and Mi-24P each seat has its own switch. In the C-101, one breaker that is pulled in either seat is enough to open it.

| UH-1H | AH-64D | F-14 |
|---|---|---|
| ![INT receiver switch of the UH-1H](../images/hotmic-uh1h.jpg) | ![ICS mode switch of the AH-64D](../images/hotmic-ah64d.jpg) | ![ICS function selector of the F-14](../images/hotmic-f14.jpg) |

| F-15E | Mi-24P | C-101 |
|---|---|---|
| ![MIC switch of the F-15E](../images/hotmic-f15e.jpg) | ![ICS and RADIO switch of the Mi-24P](../images/hotmic-mi24p.jpg) | ![HOT MIC TALK breaker of the C-101](../images/hotmic-c101.jpg) |

![The option of the Gazelle in DCS](../images/hotmic-sa342.jpg)

## Transponder

If **DCS IFF** is available in the cockpit, set it there. **ALWAYS allow Transponder Overlay Controls** gives it to the overlay and your SRS keys instead.

## It doesn't talk

| What you see | Why, and what helps |
|---|---|
| The SRS push-to-talk does nothing in an A-10C, F-14 or F-4E | No radio is chosen. See [who chooses the radio](#who-chooses-the-radio) |
| Your keys for the radios do nothing | The cockpit chooses. The overlay says **Cockpit Controls** |
| The button in the cockpit does nothing | Press **?**. *Not Available*: this aircraft doesn't have it. *Disabled in SRS*: turn on **Allow INCOCKPIT DCS Controlled PTT**. *Available*: check that the button in the cockpit really moves |
| A key in DCS does nothing | It doesn't move the button in the cockpit. [Try the other one](#which-push-to-talk-to-bind-in-dcs) |
| The DCS radio menu opens when you talk | You bound the control that opens the menu. If the aircraft has another one that moves the same button, use that |
| It talks on the wrong radio | **ALWAYS allow SRS Hotkeys** is on, and you use the buttons in the cockpit |
| Your voice is cut off at the end | **PTT Release Delay**. It only works for keys in SRS |
