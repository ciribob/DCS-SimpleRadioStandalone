---
title: Encryption
parent: SRS in DCS
nav_order: 5
---

# Encryption
{: .no_toc }

Encryption uses a **key**, a number from 1 to 252. Only people who use the same key understand you; everyone else hears noise. An encrypted radio can still hear unencrypted transmissions, unless the server has turned on **Strict Radio Encryption**. A server can also forbid encryption altogether.

When you transmit, SRS plays a tone like that of a KY-58. It doesn't delay your voice.

The overlay shows `E` and the key next to the radio, such as `E3`. **Check it there** before you rely on it. If you both see the same number, you understand each other, whatever your aircraft calls the key.

1. TOC
{:toc}

## In the overlay

Radios that you control in SRS have an **Enc** tab in the [radio overlay](../client/overlays.md). Select a key and press **Enable**. This works for:

- both UHF radios of the F-15C, and the UHF and FM radios of the A-10A
- the UHF [expansion radio](index.md#expansion-radios), in aircraft that get one
- the general UHF and FM radios you have in aircraft that SRS doesn't know, or as a commander or spectator
- most radios in [External AWACS Mode](../eam.md)
- the SAT radio of the C-130J, and one radio in some mods, such as the HF radio of the UH-60L

## In the cockpit

| Aircraft | Radios | Keys | Turn it on in | Set the key in |
|---|---|---|---|---|
| [A-10C, A-10C II](#a-10c-and-a-10c-ii) | UHF or FM, one at a time. A-10C II: AN/ARC-210 too | 1 to 6 | The cockpit | The cockpit |
| [AH-64D](#ah-64d) | UHF, FM1, FM2, HF | 1 to 6 | The cockpit | The cockpit |
| [AV-8B](#av-8b) | COMM 1, COMM 2 | 1 to 6 | The cockpit | The cockpit |
| [CH-47F](#ch-47f) | FM1, UHF, VHF. FM2 in the overlay | 1 to 252 | The cockpit | The overlay |
| [F-4E](#f-4e) | COMM, AUX | From the aircraft | The cockpit (WSO) | The cockpit |
| [F-14](#f-14) | UHF 1 or V/UHF 2, one at a time | From the aircraft | The cockpit (RIO) | The cockpit |
| [F-16C](#f-16c) | UHF or VHF, one at a time | 1 to 6 | The cockpit | The cockpit |
| [F/A-18C](#fa-18c) | COMM 1 or COMM 2, one at a time | 1 to 6 | The cockpit | The cockpit |
| [F-100D](#f-100d) | UHF | 1 to 252 | The cockpit | The overlay |
| [JF-17](#jf-17) | COMM 1, COMM 2 | 1 to 4 | The cockpit | The cockpit |
| [M-2000C](#m-2000c) | UHF (the red radio) | 1 to 252 | The cockpit | The overlay |
| [OH-58D](#oh-58d) | FM1, UHF, VHF, FM2 | The channel number | The cockpit | The channel |
| [SA342 Gazelle](#sa342-gazelle) | UHF, FM | 1 to 252 | The cockpit | The overlay |

The radios of other aircraft have no encryption. The F-5E has [HAVEQUICK](radio-modes.md#havequick), which isn't encryption.

Unless it says otherwise, these steps were tested in DCS 2.9.34.

### A-10C and A-10C II

On the **KY-58** panel:

1. Turn the **power** switch on, and set the **mode** knob to **OP**.
2. Turn the **fill** knob to the key you want, 1 to 6.
3. Set the switch to **C/RAD 1** to encrypt the UHF radio, or **C/RAD 2** for FM. **PLAIN** turns encryption off.

It also turns off if you set the UHF radio to **GRD**, or the FM radio to one of its **EMER** positions.

**AN/ARC-210 (A-10C II):** this radio has its own encryption, which has nothing to do with the KY-58 panel. SRS reads it from the radio's display: **CT** or **CT-TD** means encrypted, with the key shown next to it, and **PT** means plain. *From the script, not tested in the game.*

### AH-64D

1. Press **COM** on a display and select **UHF** (T4).
2. Press **SET** (B5).
3. Press **MODE** (R1), then **CIPHER** (R2). It starts on *PLAIN*.
4. Press **CNV** (R2) and choose a key from 1 to 6.

The EUFD now shows `C` and the key next to the radio. **SRS uses the number on the EUFD**. After you choose a key, the COM page itself shows a number that's one too high.

FM and HF have the same page (T5 and T6). SRS only treats them as encrypted once the EUFD shows a `C` for them. In our test, choosing CIPHER for FM on this page wasn't enough. VHF has no encryption.

### AV-8B

1. Press the knob of **COMM 1** or **COMM 2** on the UFC.
2. On the ODU, press option **4** to change `PLN` to cipher.
3. Press option **5** to choose a key. Until you do, the key isn't valid and SRS doesn't encrypt. Each press selects the next one, 1 to 6.

Press option **4** again to turn it off. You can encrypt both radios. SRS only notices a change while the frequency of that radio is on the UFC. If both radios are on the same frequency, the change applies to both.

### CH-47F

On your own CDU:

1. Press **CNI**.
2. Press the button to the left of **F1** (FM1), **U2** (UHF) or **V3** (VHF).
3. Press the button to the right of **COMSEC MODE** until it says **CIPHER**.

Choose the key on the **Enc** tab in the overlay. FM2 is entirely in the overlay, and HF has no encryption. SRS only notices a change while the page is open on the CDU of the pilot or copilot.

### F-4E

The **KY-28** panel is in the **WSO's** cockpit. It encrypts COMM or AUX, and SRS takes both the state and the key from the aircraft. *From the script, not tested in the game.*

### F-14

The **KY-28** panel is in the **RIO's** cockpit, on the left.

1. Turn **POWER-MODE** to **C**.
2. Set the radio selector to **RAD-1** for UHF 1 (AN/ARC-159), or **RAD-2** for V/UHF 2 (AN/ARC-182).

Change the key with the key bindings *Inc KY-28 encryption key* and *Dec KY-28 encryption key*. Players report that the ground crew menu and the kneeboard work too.

### F-16C

On the **KY-58** panel, at the back on the right:

1. Set **power** to **ON**, not TD, and the **mode** knob to **C**.
2. Turn the **fill** knob to the key you want, 1 to 6. It starts on `Z 1-5`, which isn't a key.
3. Set the **PLAIN / C/RAD** switch, further forward, to **C/RAD 1** for UHF or **C/RAD 2** for VHF. **PLAIN** turns encryption off.

If the **HOT MIC CIPHER** switch is on **CIPHER**, radios that aren't encrypted are switched off.

### F/A-18C

1. On the **KY-58** panel on the right, set **power** to **ON** and the **mode** knob to **C**.
2. Turn the **fill** knob to the key you want, 1 to 6.
3. Choose the radio with the **HUD Video Control** switch on the HUD control panel:

| HUD Video Control switch | Encrypts |
|---|---|
| **OFF** or **VID** | COMM 1 |
| **W/B** | COMM 2 |

{: .note }
This is deliberate: the HUD Video Control switch does nothing else in DCS, so SRS uses it to choose the radio.

### F-100D

On the **SEEK SILENCE** panel, turn on both **Power** and **Select**. Choose the key on the **Enc** tab in the overlay.

### JF-17

1. On the UFCP, press the button next to the channel of **COMM 1** (bottom left) or **COMM 2** (bottom right).
2. Press the **top left** button until the display shows what you want:
   - `PLN`: no encryption
   - `CMS`: encryption
   - `TRS`: encryption and [HAVEQUICK](radio-modes.md#havequick)
3. Press the button next to `SLAV` (third on the right) to switch between `SLAV` and `MAST`. This changes the key.

| | SLAV | MAST |
|---|---|---|
| **CMS** | Key 1 | Key 2 |
| **TRS** | Key 3 | Key 4 |

Everyone must use the same combination. In SRS, *master* and *slave* don't understand each other.

### M-2000C

Press the **CDE** button on the UHF panel to turn encryption on or off. Hold it for a moment, because SRS can miss a very short press. Choose the key on the **Enc** tab in the overlay.

### OH-58D

Press the left or right **cipher** button on the RFD panel to turn encryption on or off for the radio on that side of the display. The key is the number of the **channel**. For the manual channel (`M`) and `C`, it's 1.

### SA342 Gazelle

- **UHF:** turn the mode knob to the second position after off.
- **FM:** turn the mode knob to the second position after off.

Choose the key on the **Enc** tab in the overlay. The copilot can see these knobs better than the pilot. *From the script, not tested in the game.*
