---
title: Presets
parent: The client
nav_order: 6
---

# Presets
{: .no_toc }

1. TOC
{:toc}

## Channels for a radio

You can give a radio a list of named channels, which appears on its **Ch.** tab in the overlay. This works for every radio that you tune in the overlay: those of Flaming Cliffs aircraft, expansion radios and the radios in External AWACS Mode.

1. Find the name of the radio in the overlay, such as `AN/ARC-164 UHF-1`.
2. Create a text file with that name next to `SR-ClientRadio.exe`, or in your [presets folder](general.md#presets-folder). Only letters and digits matter, and upper or lower case makes no difference, so `anarc164uhf1.txt` works.
3. Write one frequency per line, in MHz, with a decimal point. You can put a name in front of it:

   ```
   TACOM|267.75
   AWACS|251.0
   305.5
   ```

4. Press **Reload** on the **Ch.** tab.

For a **MIDS** radio, write channel numbers from 1 to 126 instead of frequencies.

## Channels from the server

A server can send channels to everyone, see [Presets for everyone](../server/settings.md#presets-for-everyone). **Channel Presets Configuration** in your profile determines whether you see your own channels, the server's, or both.

## Radios of the AWACS overlay

`awacs-radios.json` contains the radios for External AWACS Mode. Every update replaces this file, so make your own copy:

1. Copy it to `awacs-radios-custom.json`, either in the same folder or in your presets folder.
2. Edit the radios. The file must contain exactly **11**. The first one is the intercom.
3. Reconnect External AWACS Mode.

| Field | Meaning |
|---|---|
| `name` | The name in the overlay, which is also the name of its channel file |
| `freq` | The initial frequency in **Hz**. 251 MHz is `251000000.0` |
| `freqMin`, `freqMax` | The range you can tune |
| `modulation` | 0 AM, 1 FM, 2 intercom, 3 off, 4 HAVEQUICK, 5 SATCOM, 6 MIDS, 7 SINCGARS |
| `secFreq` | The guard frequency in Hz, or `0.0` for none |
| `enc`, `encKey` | Whether encryption is on, and the key |
| `encMode` | `1` lets you control encryption in the overlay |
| `volume` | 0.0 to 1.0 |
| `freqMode`, `volMode`, `rtMode` | `1` lets you change the frequency, the volume and retransmit in the overlay |

For example, a MIDS radio:

```json
{
  "name": "MIDS",
  "modulation": 6,
  "freq": 1030100000.0,
  "freqMin": 1030000000.0,
  "freqMax": 1060000000.0,
  "secFreq": 0.0,
  "volume": 1.0,
  "enc": false,
  "encKey": 1,
  "encMode": 1,
  "freqMode": 1,
  "volMode": 1,
  "rtMode": 1
}
```
