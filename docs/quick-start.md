---
title: First steps
nav_order: 3
---

# First steps
{: .no_toc }

Ten minutes, once. After that SRS connects by itself.

1. TOC
{:toc}

## 1. Choose microphone and speakers

Start `SR-ClientRadio.exe` and open the **General** tab.

1. Pick your **microphone** and **speakers**.
2. Press **Audio Preview** and speak. You hear yourself as others will, with the radio effect.
3. Set the **speaker boost** until voices are easy to hear over the engine.
4. Press **Stop Preview**.

## 2. Decide how you want to talk

What you have to bind depends on your aircraft and on how you like to fly. In the UH-1H, for example, you need **no keys in SRS at all**: the radio selector and the trigger in the cockpit do it.

| | Good if | Radio | Talking |
|---|---|---|---|
| [**A. A key for each radio**](#a-a-key-for-each-radio-the-easiest) | You want it easy, and the same in every aircraft | A key in SRS | The same key |
| [**B. Only the cockpit**](#b-only-the-cockpit) | You want it as in the real aircraft, and yours can do it | Cockpit | Cockpit |
| [**C. Two keys for all radios**](#c-two-keys-for-all-radios) | You have few buttons free | A key in SRS for the next radio | One push-to-talk in SRS |
| [**D. Radio in the cockpit, key in SRS**](#d-radio-in-the-cockpit-key-in-srs) | The aircraft has a selector, but SRS can't read its push-to-talk | Cockpit | One push-to-talk in SRS |

Not sure? Take **A**. You can change it at any time.

The settings are on the **Settings** tab, under the profile settings, and the keys on the **Controls** tab: press **Set** and then the key or button.

### A. A key for each radio (the easiest)

| Setting | |
|---|---|
| ALWAYS allow SRS Hotkeys | **On** |
| Allow INCOCKPIT DCS Controlled PTT | **Off** |
| Radio Switch works as Push To Talk (PTT) | **On** |

Set keys for **Radio 1**, **Radio 2** and so on, one for each radio you use. Hold the key of a radio and speak: it chooses the radio and talks on it.

You don't need **Push To Talk - PTT**. For the intercom, set **Special Intercom Select & PTT**.

### B. Only the cockpit

| Setting | |
|---|---|
| ALWAYS allow SRS Hotkeys | Off |
| Allow INCOCKPIT DCS Controlled PTT | On |
| Radio Switch works as Push To Talk (PTT) | Off |

These are the settings SRS starts with, and you set **no keys in SRS**. In DCS, under **Options > Controls** for the aircraft, bind its push-to-talk, and its radio selector if you don't want to click it. Take the push-to-talk that is for SRS or VoIP, or that doesn't open the radio menu. In the UH-1H it is *radio trigger RADIO (VOIP)*, and [here are those of other aircraft](dcs/keys.md#which-push-to-talk-to-bind-in-dcs).

It works in the UH-1H, A-10C, F-14, AH-64D and others. To see whether it does in yours, press **?** in the [radio overlay](client/overlays.md): **DCS PTT Controls** has to say *Available in Cockpit*. [How to read it](dcs/keys.md#look-it-up-for-your-aircraft).

### C. Two keys for all radios

| Setting | |
|---|---|
| ALWAYS allow SRS Hotkeys | **On** |
| Allow INCOCKPIT DCS Controlled PTT | **Off** |
| Radio Switch works as Push To Talk (PTT) | Off |

Set **Push To Talk - PTT** and **Select Next Radio**. Look at the overlay to see which radio is chosen.

### D. Radio in the cockpit, key in SRS

Leave the settings as in **B**, and set only **Push To Talk - PTT**. The Ka-50, C-101 and SA342 work this way.

{: .warning }
Don't use this in an aircraft with a button for each radio, such as the A-10C or F-14. No radio is chosen there until you press its button, so the key in SRS alone does nothing.

### Different aircraft, different ways

If you want **B** in the Huey and **A** everywhere else, make a [profile](client/profiles.md) with the name of the aircraft and turn on **Auto Select Profile For Aircraft**. Each profile has its own keys and settings.

[SRS keys and cockpit controls](dcs/keys.md) has all the details.

### Useful with all of them

**Overlay Toggle** on the Controls tab shows the [radio overlay](client/overlays.md) over DCS.

{: .warning }
If DCS runs as administrator, SRS has to as well, or it can't see your keys while DCS is in front. Turn on **Require Admin** in the settings.

## 3. Fly

1. Join a multiplayer server that has SRS. The client connects by itself.
2. At the bottom of the **General** tab, **Server**, **VOIP** and **Game** turn green.
3. Set the frequency in your cockpit, and talk on that radio in the way you have chosen.

If your aircraft has no real radios, as in Flaming Cliffs, set the frequency in the overlay.

## 4. Try it without other players

Most servers have test frequencies, usually **247.2 AM** and **120.3 AM**. Talk on one and you hear yourself.

## If nobody hears you

Look at the overlay while you talk. The light of a radio changes when it sends. If it doesn't, the key isn't bound, no radio is chosen, or it is another one. If it does, compare frequency, **AM or FM**, and encryption with the others. More in [Troubleshooting](troubleshooting.md).
