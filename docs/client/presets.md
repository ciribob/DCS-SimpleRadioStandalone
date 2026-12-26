---
title: Presets
parent: The client
nav_order: 6
---

# Presets
{: .no_toc }

1. TOC
{:toc}

## Channels of a radio

A text file with a list of frequencies fills the **Ch.** tab of a radio in the overlay. It works for every radio you can tune in the overlay: those of Flaming Cliffs aircraft, expansion radios and External AWACS Mode.

1. Look up the name of the radio in the overlay, such as `AN/ARC-164 UHF-1`.
2. Make a text file with that name beside `SR-ClientRadio.exe`, or in your [presets folder](general.md#presets-folder). Only letters and digits count, and not whether they are capitals: `anarc164uhf1.txt` is fine.
3. Write one frequency in MHz on each line, with a point. A name in front is optional:

```
TACOM|267.75
AWACS|251.0
305.5
```

4. Press **Reload** on the **Ch.** tab.

For a **MIDS** radio, write the number of the channel, 1 to 126, instead of a frequency.

## Channels from the server

A server can send channels to everybody, see [Server presets](../server/settings.md#presets-for-everybody). **Channel Presets Configuration** in your profile decides which you see: yours, those of the server, or both.

## Radios of the AWACS overlay

`awacs-radios.json` has the radios of External AWACS Mode. Every update replaces it, so make your own:

1. Copy it to `awacs-radios-custom.json`, in the same folder or your presets folder.
2. Change the radios. There must be exactly **11**. The first is the intercom.
3. Connect External AWACS Mode again.

| Field | What it is |
|---|---|
| `name` | The name in the overlay, and of its preset file |
| `freq` | The frequency at the start, in **Hz**: 251 MHz is `251000000.0` |
| `freqMin`, `freqMax` | The range you can tune |
| `modulation` | 0 AM, 1 FM, 2 intercom, 3 off, 4 HAVEQUICK, 5 SATCOM, 6 MIDS, 7 SINCGARS |
| `secFreq` | The guard frequency in Hz, or `0.0` for none |
| `enc`, `encKey`, `encMode` | Encryption on or off, the key, and `1` so you can change it |
| `volume` | 0.0 to 1.0 |
| `freqMode`, `volMode`, `rtMode` | `1` lets you change frequency, volume and retransmit in the overlay |

A MIDS radio:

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
