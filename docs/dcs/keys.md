---
title: SRS keys and cockpit controls
parent: SRS in DCS
nav_order: 1
---

# SRS keys and cockpit controls
{: .no_toc }

There are two ways to select a radio and talk: with **keys that you bind in SRS**, or with **buttons and switches in the cockpit** that you bind in DCS. Which of them work depends on your aircraft and your settings.

1. TOC
{:toc}

## Three ways to set it up

Pick the column that describes what you want. Use the three settings, and bind only the controls marked **Yes**.

| | "I want to use in-game controls only" ¹ | "I want a key for each radio" | "I want two buttons for any number of radios" |
|---|---|---|---|
| **Settings** | | | |
| Radio Switch works as Push To Talk (PTT) | Off | **On** | Off |
| ALWAYS allow SRS Hotkeys | Off | **On** | **On** |
| Allow INCOCKPIT DCS Controlled PTT | **On** | Off | Off |
| **Bind in SRS** | | | |
| Radio 1, Radio 2 and so on | No | **Yes** | No |
| Push To Talk - PTT | No | No | **Yes** |
| Select Next Radio | No | No | **Yes** |
| **Bind in DCS** | | | |
| Your aircraft's radio controls ² | **Yes** | No | No |

¹ Only available in some aircraft. Press [**?** in the overlay](#look-it-up-for-your-aircraft) to check yours.<br>
² Some aircraft have several bindings for the same button. See [which one to use](#which-push-to-talk-to-bind-in-dcs).

- **A key for each radio** is the easiest option. It works the same way in **every** aircraft, and so do the two buttons.
- **In-game controls only** is the most realistic. It uses the default settings, and a UH-1H needs nothing else.
- [First steps](../quick-start.md#2-choose-a-control-scheme) takes you through each option.
- To use different setups in different aircraft, create a [profile](../client/profiles.md) for each and turn on **Auto Select Profile For Aircraft**.
- For the intercom, **Special Intercom Select & PTT** works with all three.

## Look it up for your aircraft

1. Start SRS and get into the aircraft.
2. Press **Toggle Radio Overlay** on the **General** tab, or your key for **Overlay Toggle**.
3. Press **?** at the top right of the overlay to open the **Radio Capabilities** window.

![Radio Capabilities of a Huey](../images/capabilities-huey.png) ![Radio Capabilities of an F-15C](../images/capabilities-f15c.png)

*Left: a Huey, where the cockpit controls everything. Right: an F-15C, where SRS does.*

| Line | Meaning |
|---|---|
| **Intercom Hot Mic** | The cockpit can keep the intercom open |
| **DCS IFF** | SRS reads the transponder in the cockpit |
| **DCS Radio Switch Controls** | The cockpit determines which radio you talk on |
| **DCS PTT Controls** | The cockpit's push-to-talk transmits in SRS |
| The text at the bottom | A hint for this aircraft, such as which switch to use |

| Status | Meaning |
|---|---|
| **Available in Cockpit** | The cockpit controls this |
| **Available in Cockpit - Disabled in SRS** | The cockpit could control this, but [your settings](#settings-that-change-the-rules) prevent it |
| **Not Available - SRS Overlay Controls Only** | Use your SRS keys or the overlay |
| **Not Available** | This aircraft has no hot mic |
| **Unknown** | SRS isn't receiving anything from DCS. Get into an aircraft, or see [Troubleshooting](../troubleshooting.md) |

The window updates when you change aircraft or seat, and seats can differ. In a Huey, for example, only the pilot can use the cockpit's radio selector and push-to-talk; everyone else uses SRS keys. Your keys work while the window is open, but you need to close it before you can click anything else in SRS.

This information comes from the aircraft's **Lua script**, which SRS runs in DCS. SRS only adds *Disabled in SRS*, based on your settings. If something is wrong for an aircraft, its script needs correcting, see [Aircraft integration](../developers/aircraft-integration.md#what--shows).

The title of the overlay shows the most important part at a glance: **Cockpit Controls** means that the cockpit selects the radio, and **HOTAS Controls** that you do so in SRS. For a complete list, see [Aircraft](aircraft.md).

## Key bindings in SRS and in DCS

| | SRS | DCS |
|---|---|---|
| Where to bind | The **Controls** tab in SRS | **Options > Controls**, for your aircraft |
| What a key does | Controls SRS directly | Moves a button or switch in the cockpit. SRS reads its position |
| Where it works | In every aircraft, and without DCS | In aircraft whose script reads that button |

SRS doesn't know which keys you've bound in DCS. If a key doesn't move the button in the cockpit, SRS doesn't notice it.

The key bindings under **Options > Controls > DCS-SRS** are separate, and only control the [overlay inside DCS](overlay.md).

### Which push-to-talk to bind in DCS

SRS watches the **button in the cockpit**, or asks the aircraft's radio whether it's transmitting. A key binding only works with SRS if it triggers one of these. Many aircraft have two bindings for the same button: one marked *(call radio menu)*, which opens the DCS radio menu, and one marked *(VOIP)*, for voice chat. Which one works with SRS **varies from aircraft to aircraft**.

These results were measured in DCS 2.9.34, in the pilot's seat:

| Aircraft | Works with SRS | Doesn't work with SRS |
|---|---|---|
| **UH-1H** | *Pilot's radio trigger RADIO (call radio menu)* and *ICS (call radio menu)* | *(VOIP)* |
| **AH-64D** | *PTT/RTS Switch - RADIO/Left (call radio menu)* and *ICS/Right (call radio menu)* | *(VOIP)* |
| **F-5E** | *UHF Radio Microphone Button (call radio menu)* | *(VOIP)* |
| **MiG-21bis** | *Intercomm menu* | *VOIP Talk* |
| **A-10C**, **A-10C II** | *HOTAS MIC Switch Forward*, *Down* and *Aft*, each with *(VOIP)*. *Forward* only transmits while the dial on the intercom panel is on **VHF** | *(call radio menu)* |
| **Mi-8** | *Radio trigger - RADIO (VOIP)* and *ICS (VOIP)* | *(call radio menu)* wasn't tested |
| **M-2000C** | *V/UHF GREEN Radio PTT* and *UHF RED Radio PTT* | *VOIP PTT* |
| **F-14** | *Mic Button UHF1 (ARC-159)*, *UHF2 (ARC-182)* and *ICS*. The ones marked *SRS or VoIP Only / No Menu* don't open the menu | |
| **F-4E** | *Microphone Switch - SRS/VOIP only* | |
| **MB-339** | *SRS PTT - COMM1*, *COMM2* and *Intercom (No Menu)* | |
| **Mi-24P** | *Radio trigger - RADIO* and *ICS*. Both bindings work. *(VOIP)* doesn't open the menu | |
| **P-51D** | *COMM Push to talk*. Both bindings work | |
| **MiG-15bis**, **F-86F** | *Microphone Button*. Both bindings work | |
| **L-39** | *Radio Button* and *INT Button*. Both bindings work | |
| **CH-47F** | The *XMIT* and *ICS* positions of the cyclic trigger | *Radio Button (VOIP)*, *INT Button (VOIP)* |
| **OH-58D** | No working binding found. Use an SRS key | *PTT (VOIP Radio)*, *PTT (VOIP Intercom)* |

In the UH-1H, AH-64D, F-5E and MiG-21, the binding that works also opens the DCS radio menu. If you don't want that, use [SRS keys](#three-ways-to-set-it-up) instead.

If your aircraft isn't listed, or DCS has been updated:

1. Bind one of the options, get into the aircraft and press it.
2. Watch the light next to the radio in the overlay. If it brightens, the binding works.
3. If it doesn't, try the other one.

## How a radio is selected

**Either the cockpit or SRS selects the radio, never both.** If your aircraft has a radio selector that SRS can read, the cockpit selects the radio. SRS then ignores its own radio keys, clicks on the overlay and other programs that try to select a radio.

**Push-to-talk is different: you can use either.** The SRS key and the cockpit's button both transmit on the selected radio.

| Type of aircraft | Examples | Select a radio with | Talk with |
|---|---|---|---|
| **One button per radio** | A-10C, A-10C II, F-14, F-4E, M-2000C, T-45 | The button in the cockpit, while you hold it | The same button |
| **Selector and push-to-talk** | UH-1H, Mi-8, Mi-24P, AH-64D, CH-47F, OH-58D, UH-60L | The selector in the cockpit | The cockpit's push-to-talk or an SRS key |
| **Selector only** | Ka-50, C-101, SA342, OH-6A | The selector in the cockpit | An SRS key |
| **Push-to-talk only** | F-5E, F-86F, MiG-15, MiG-21, P-51D | SRS keys. Most of these have a single radio | The cockpit's push-to-talk or an SRS key |
| **Neither** | F/A-18C, F-16C, F-15E, AV-8B, JF-17 | SRS keys | An SRS key |
| **Flaming Cliffs** | F-15C, Su-27, A-10A | SRS keys | An SRS key |

{: .warning }
In aircraft with **one button per radio**, no radio is selected until you press one of the buttons. The SRS push-to-talk key does nothing on its own. Either bind the buttons in DCS, or turn on **ALWAYS allow SRS Hotkeys**. With that on, still press one of your radio keys or **Select Next Radio** once after you get in, because no radio is selected at first.

Some buttons have two functions. In the Huey, pressing the trigger halfway talks on the intercom, and pressing it fully talks on the selected radio. In the AH-64D, one direction of the switch is for the intercom and the other for the radio.

## Settings that change the rules

You'll find these under the profile settings on the **Settings** tab, so each [profile](../client/profiles.md) can have its own values.

| Setting | Default | Effect |
|---|---|---|
| **ALWAYS allow SRS Hotkeys** | Off | When on, you always select the radio in SRS, and the cockpit's selector is ignored. The cockpit's push-to-talk still works, but transmits on the radio **you selected in SRS** |
| **Allow INCOCKPIT DCS Controlled PTT** | On | When off, the cockpit's push-to-talk no longer transmits, so you need an SRS key. The cockpit can still select the radio |
| **Radio Switch works as Push To Talk (PTT)** | Off | When on, your keys for **Radio 1** to **Radio 10** select the radio and transmit while you hold them |

The first two combine like this:

| ALWAYS allow SRS Hotkeys | Allow INCOCKPIT PTT | Radio selected in | Talk with |
|---|---|---|---|
| Off | On | The cockpit, if supported | The cockpit or an SRS key |
| Off | Off | The cockpit, if supported | An SRS key |
| On | On | SRS | The cockpit or an SRS key, on the radio selected in SRS |
| On | Off | SRS | An SRS key |

Be careful with two combinations:

- **ALWAYS allow SRS Hotkeys in an aircraft with one button per radio:** every button now transmits on the radio you selected in SRS. In the F-14, that includes the button for the second radio and even the intercom button. Leave the setting off if you use the cockpit's buttons.
- **Radio Switch works as Push To Talk when the cockpit selects the radio:** your key for radio 2 transmits, but on whichever radio is selected in the cockpit.

These settings **don't** affect tuning. For each radio, the aircraft determines whether you set the frequency, volume, guard and encryption in the cockpit or in the overlay. The keys for [preset channels](../client/presets.md) only work if you tune the radio in the overlay and select radios in SRS.

## Intercom

| Control | What it does |
|---|---|
| **Special Intercom Select & PTT** (SRS key) | Always talks on the intercom, if the aircraft has one. The selected radio doesn't change |
| **Intercom Select** (SRS key) | Selects the intercom like a radio. Ignored if the cockpit selects the radio |
| **The intercom button in the cockpit** | Talks on the intercom, if SRS can read it |
| **Hot mic** | Keeps the intercom open while the cockpit switch is on. It pauses while you talk on a radio. It's also closed while the intercom is your **selected** radio, for example with the Huey's selector on INT. Then you need push-to-talk |

The settings above don't affect a hot mic, so you can use the same SRS keys everywhere without losing it. To make it transmit only while you speak, use [voice detection](../client/settings.md#intercom-hot-mic-voice-detection).

{: .new }
The **?** window now shows this correctly. In 2.5.0.0, it can say *Disabled in SRS* for a hot mic that's still open. It's also wrong for the AH-6J, CH-47F, F4U, Hawk, Hercules, MB-339, MH-6J, MiG-19, OH-6A and Yak-52.

### Turn the hot mic off

| Aircraft | Switch | Position |
|---|---|---|
| **UH-1H** | **INT** switch on the signal panel | Off |
| **AH-64D** | **ICS** mode switch on the COMM panel | **PTT**. *VOX* and *HOT MIC* both keep it open |
| **F-14** | **ICS function selector** | **COLD MIC**. *HOT MIC* and *RADIO OVERRIDE* both keep it open |
| **F-15E** | **MIC** switch | Off |
| **Mi-24P** | **ICS / RADIO** switch on the radio panel | **RADIO** |
| **C-101** | **HOT MIC TALK** breaker on the audio panel | Pushed in |
| **SA342 Gazelle** | In DCS: **Options > Special > SA342** | Tick **Disable Intercom hot mic** |
| **MB-339** | **INT** knob on the ICS panel | Pushed in |

The F-4E, OH-58D and C-130J also have a hot mic, which you turn off on their intercom panels.

In the AH-64D, F-14, F-15E and Mi-24P, each seat has its own switch. In the C-101, the hot mic is on if the breaker is pulled in either seat.

| UH-1H | AH-64D | F-14 |
|---|---|---|
| ![INT receiver switch of the UH-1H](../images/hotmic-uh1h.jpg) | ![ICS mode switch of the AH-64D](../images/hotmic-ah64d.jpg) | ![ICS function selector of the F-14](../images/hotmic-f14.jpg) |

| F-15E | Mi-24P | C-101 |
|---|---|---|
| ![MIC switch of the F-15E](../images/hotmic-f15e.jpg) | ![ICS and RADIO switch of the Mi-24P](../images/hotmic-mi24p.jpg) | ![HOT MIC TALK breaker of the C-101](../images/hotmic-c101.jpg) |

![The option of the Gazelle in DCS](../images/hotmic-sa342.jpg)

## Transponder

If the window shows that **DCS IFF** is available in the cockpit, use the transponder there. To control it with the overlay and your SRS keys instead, turn on **ALWAYS allow Transponder Overlay Controls**.

## It doesn't transmit

| Problem | Cause and solution |
|---|---|
| The SRS push-to-talk key does nothing in an A-10C, F-14, F-4E, M-2000C or T-45 | No radio is selected. See [How a radio is selected](#how-a-radio-is-selected) |
| Your SRS keys for selecting a radio do nothing | The cockpit selects the radio. The overlay's title says **Cockpit Controls** |
| The push-to-talk in the cockpit does nothing | Press **?** in the overlay. *Not Available* means that SRS can't read it in this aircraft. For *Disabled in SRS*, turn on **Allow INCOCKPIT DCS Controlled PTT**. For *Available*, check that the button in the cockpit really moves |
| A key you bound in DCS does nothing | It doesn't move the button in the cockpit. [Try the other binding](#which-push-to-talk-to-bind-in-dcs) |
| The DCS radio menu opens when you talk | You've bound the control that opens the menu. If your aircraft has another binding that works with SRS, use that one |
| You transmit on the wrong radio | **ALWAYS allow SRS Hotkeys** is on, and you're using the buttons in the cockpit |
| The end of your transmission is cut off | Increase **Push To Talk Release Delay**. This only affects SRS keys |
