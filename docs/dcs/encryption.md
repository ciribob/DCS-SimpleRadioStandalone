---
title: Encryption
parent: SRS in DCS
nav_order: 5
---

# Encryption
{: .no_toc }

An encrypted radio has a **key**, a number from 1 to 252. Those with the same key understand you, and others hear noise. An encrypted radio still understands people who don't encrypt, unless the server has **Strict Radio Encryption** on.

There is a tone before you can speak, as with a real KY-58. Wait for it.

1. TOC
{:toc}

## In the overlay

Radios of Flaming Cliffs aircraft, expansion radios and External AWACS Mode have an **Enc** tab in the [radio overlay](../client/overlays.md). Choose the key and press **Enable**. The radio then shows `E` and the key, such as `E3`.

In some aircraft a switch in the cockpit turns encryption on, and you set the key in the overlay.

## In the cockpit

Collected by players. *excl* means one radio at a time, *simul* several at once. If a step has changed in DCS, please correct it with **Improve this page** below.

### A-10C II

Sourced from: [https://forums.eagle.ru/topic/142491-dcs-simpleradio-standalone/](https://forums.eagle.ru/topic/142491-dcs-simpleradio-standalone/)

Supported radios (all excl): UHF, VHF (FM)   
Supported keys (changeable mid-flight): 1-6

1. Power on KY-58 and set mode to OP.
2. Use knob to select desired key.
3. Turn to C/RAD 1 or C/RAD 2, to encrypt desired radio.

Use key knob to change key.

For HAVE QUICK (HQ), turn UHF 100MHz selector to A.

### AH-64D

* Open the COM page.
* At the top, select `UHF`, `FM`, or `HF`. (PB T4, T5, or T6)
* At the bottom, select `SET` (PB B5)
* On the right, R1 to change the `CIPHER`/`PLAIN`, R2 to change the key.

Alternatively you can edit the preset:
* COM page.
* Left column select the preset, then `PRESET EDIT` (B6).
* Then select the radio (UHF, FM, HF) to change, and edit the CIPHER/PLAIN and key to your heart's desires.

### AJS-37

No encryption equipment. Can use SRS overlay (may need expanded radios set on
 SRS server).

### AV-8B

Supported radios (all simul): UHF, VHF/UHF   
Supported keys (changeable mid-flight): 1-6

1. Select COMM1 or COMM2 using UFC dials.
2. Press ODU button 4 "PLN" to change to "CIPH".
3. Press ODU button 5 at least once to change the key to a valid one (1-6).

Use ODU button 5 "CD *" (* is key value) to cycle available keys.

### Black Shark (2 or 3)

No encryption.

### C-101

No encryption.

### CH-47F

* Bring up the `CNI` page.
* Select the radio you want to encrypt using the arrow on the left side.
* Change the COMSEC MODE to `CIPHER`

Currently (2.2.0.4) you have to use the overlay to change the key.

### F-5E

Only supports HAVE QUICK (HQ) mode. HQ requires another HQ-enabled aircraft
 to receive communications (EAM cannot use HQ mode). Currently, the F-5E
 and A-10C II are the only HQ-enabled aircraft (that I am aware of).

1. Turn left-most UHF knob to A.
2. Set mode knob to P (preset), to set full frequency.

SRS overlay will show HQ, instead of AM or FM.

### F-14 A/B

**CAUTION:** Requires human in RIO seat, as encryption controls are there.

Supported radios (all excl): UHF, VHF/UHF   
Supported keys (changeable mid-flight): 1-8

1. Turn KY-28 knob to C, and select which radio to encrypt (left-side console).
2. Wait for steady tone in selected radio, followed by two-tone beep.

Use ground crew menu (somehow works mid-flight), or kneeboard, to change key.

**NOTICE:** There will now be a 1-2s delay between keying and the beginning of
 transmission (for encrypted radio), so you must hold the PTT button longer
 than w/o encryption.

(F-14 documentation includes steps to enable)

### F-16C

Supported radios (all excl): UHF, VHF/UHF   
Supported keys (changeable mid-flight): 1-6

1. Turn on KY-58 power, then switch mode knob to C (back right side panel).
2. Turn key knob clockwise at least once (doesn't start on key 1), to desired key.
3. Move cipher/plain switch to either CRAD1 or CRAD2 (slightly forward of KY-58 panel, right of stick).

Use key knob on KY-58 panel to change key.

### F/A-18C

Supported radios (limited excl): UHF   
Supported keys (changeable mid-flight): 1-6

1. Same KY-58 as F-16. See F-16 steps (ignore CRAD1/2 selection).

Use fill/key knob to change keys.

### JF-17

(As of 2.2.0.4):

Using the arrow next to COMM1/2 for the radio you want to change.
Top-left arrow to cycle encryption:
* CMS is encryption only,
* TRS is treated as HQ + encryption.
* PLN is no encryption

Encryption key can be changed by toggling between MAST/SLAV.

### L-39

No encryption equipment. Can use SRS overlay (if expanded radios).

### M-2000C

Supported radios (limited simul): UHF   
Supported keys (changeable mid-flight): 1-252

1. Push green UHF CDE switch on UHF panel (toggles encryption on/off).

Use SRS overlay to change key.

### Mi-8MTV2

No encryption.

### Mi-24P

No encryption.

### SA342 Gazelle

**CAUTION:** Easiest with co-pilot, as mode dials are partially obscured
 from pilot view.

Supported radios (all simul): UHF, VHF (FM)   
Supported keys (changeable mid-flight): 1-252

For UHF, turn mode selector to "NA" (second mode after 0/off).   
For VHF, turn mode selector to "CH.OTAN" (second mode after off)

 Use SRS overlay to change keys.

### UH-1H

No encryption.

