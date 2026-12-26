---
title: First steps
nav_order: 3
---

# First steps
{: .no_toc }

Setting up takes about ten minutes, and you only do it once. After that, SRS connects by itself.

1. TOC
{:toc}

## 1. Choose your microphone and speakers

Start `SR-ClientRadio.exe` and open the **General** tab.

1. Select your **microphone** and **speakers**.
2. Press **Audio Preview** and speak. You hear yourself with a typical radio effect.
3. Adjust the **Speaker Boost** until voices are easy to hear over your engine.
4. Press **Stop Preview**.

## 2. Choose a control scheme

What you need to bind depends on your aircraft and on how you like to fly. For the pilot of a UH-1H, for example, SRS needs **no key bindings at all**: it follows the radio selector and the trigger in the cockpit.

| Scheme | Best if you | Select a radio with | Talk with |
|---|---|---|---|
| [**A. A key for each radio**](#a-a-key-for-each-radio-easiest) | want something simple that works in every aircraft | An SRS key | The same key |
| [**B. Cockpit controls only**](#b-cockpit-controls-only) | want realism, and your aircraft supports it | The cockpit | The cockpit |
| [**C. Two keys for all radios**](#c-two-keys-for-all-radios) | are short of buttons | An SRS key that steps to the next radio | An SRS push-to-talk key |
| [**D. Cockpit selector, SRS push-to-talk**](#d-cockpit-selector-srs-push-to-talk) | fly an aircraft whose radio selector SRS can read, but not its push-to-talk | The cockpit | An SRS push-to-talk key |

If you aren't sure, start with **A**. You can switch at any time.

You'll find the settings below on the **Settings** tab, under the profile settings. Key bindings are on the **Controls** tab: press **Set**, then press the key or button.

### A. A key for each radio (easiest)

| Setting | Value |
|---|---|
| ALWAYS allow SRS Hotkeys | **On** |
| Allow INCOCKPIT DCS Controlled PTT | **Off** |
| Radio Switch works as Push To Talk (PTT) | **On** |

Bind **Radio 1**, **Radio 2** and so on, one for each radio you use. Hold a key and speak: SRS selects that radio and transmits on it.

You don't need to bind **Push To Talk - PTT**. To use the intercom, bind **Special Intercom Select & PTT**.

### B. Cockpit controls only

| Setting | Value |
|---|---|
| ALWAYS allow SRS Hotkeys | Off |
| Allow INCOCKPIT DCS Controlled PTT | On |
| Radio Switch works as Push To Talk (PTT) | Off |

These are the default settings, and you bind **nothing in SRS**. In DCS, go to **Options > Controls** and bind your aircraft's push-to-talk, plus its radio selector if you don't want to click it.

Many aircraft have two push-to-talk bindings, and SRS may only respond to one of them. [This table](dcs/keys.md#which-push-to-talk-to-bind-in-dcs) shows which one to use.

This works in the UH-1H, A-10C, F-14, AH-64D and others. To check your aircraft, press **?** in the [radio overlay](client/overlays.md): **DCS PTT Controls** should say *Available in Cockpit*. See [how to read that window](dcs/keys.md#look-it-up-for-your-aircraft).

### C. Two keys for all radios

| Setting | Value |
|---|---|
| ALWAYS allow SRS Hotkeys | **On** |
| Allow INCOCKPIT DCS Controlled PTT | **Off** |
| Radio Switch works as Push To Talk (PTT) | Off |

Bind **Push To Talk - PTT** and **Select Next Radio**. The overlay shows which radio is selected.

### D. Cockpit selector, SRS push-to-talk

Use the same settings as **B**, and bind only **Push To Talk - PTT** in SRS. This suits the Ka-50, C-101 and SA342 Gazelle.

{: .warning }
This doesn't work in aircraft with a separate transmit button for each radio, such as the A-10C and F-14. No radio is selected until you press one of those buttons, so the SRS key does nothing on its own.

### Different schemes for different aircraft

You might want **B** in the Huey and **A** everywhere else. Create a [profile](client/profiles.md) named after the aircraft and turn on **Auto Select Profile For Aircraft**. Each profile has its own key bindings and settings.

For all the details, see [SRS keys and cockpit controls](dcs/keys.md).

### Useful in every scheme

Bind **Overlay Toggle** on the Controls tab to show and hide the [radio overlay](client/overlays.md) over DCS. SRS keys only work while SRS is connected to a server.

{: .warning }
If DCS runs as administrator, SRS must too. Otherwise it can't detect your keys while DCS is in focus. Turn on **Require Admin** in the settings and restart SRS.

## 3. Fly

1. Join a multiplayer server that uses SRS. The client connects by itself.
2. Check that **Server**, **VOIP** and **Game** at the bottom of the **General** tab are green.
3. Tune a radio in your cockpit and talk, using the scheme you chose.

In Flaming Cliffs aircraft, tune the radios in the overlay instead.

## 4. Test it on your own

Most servers have test frequencies, usually **247.2 AM** and **120.3 AM**. Transmit on one and you'll hear yourself.

## If nobody hears you

Watch the overlay while you talk. The light next to a radio brightens when it transmits.

- **It doesn't brighten:** your key isn't bound, no radio is selected, **VOIP** isn't green, or your microphone doesn't work.
- **It does:** compare the frequency, the modulation (**AM or FM**) and the encryption with the other person.

There's more under [Troubleshooting](troubleshooting.md).
