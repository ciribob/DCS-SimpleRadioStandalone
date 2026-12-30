# Stations

A station is where somebody talks from: a cockpit, a vehicle or a control room. It decides which microphone the voice goes
through, and how much of the noise around it gets in. Listeners can switch this off with "Enable Microphone and Mask Effects".

## `stations.json`

```json
{
  "fa18": { "microphone": "mask-modern" },
  "JTAC-Operator": { "microphone": "handset", "sound": "control-room", "volume": 0.05 }
}
```

The name is the unit (`UH-1H`) or slot (`JTAC-Operator`, `Tactical-Commander`, `Game-Master`, `Observer`, `EAM`), or else
the `abType` of the cockpit sound. The unit comes first. Without a station, the voice stays as it is.

| Field | Meaning |
|---|---|
| `microphone` | The name of a file in `Microphones` |
| `sound` | Optional: a sound from `AudioEffects/Ambient`, instead of the one the sender names |
| `volume` | The loudness of that sound compared with the voice |

## `Microphones/*.json`

Several stations can share one. It has two parts, with the same effects as the radio models (see `RadioModels/HOWTO.md`):

- **`voice`**: what the microphone does to the voice.
- **`background`**: how much of the noise around the person gets in, and which part of it.

## Where the numbers come from

| Microphone | Voice | Background |
|---|---|---|
| `boom` | 200 to 6000 Hz: M-87/AIC specification [1]. Flat from 600 to 2000 Hz in NASA's test [2] | Estimate |
| `mask-modern`, `mask-early` | 200 to 6000 Hz: M-100/AIC specification [3]. Stronger around 3 kHz: M-101/AIC in NASA's test [2], where the table is hard to read, so only half of it is used | Estimate |
| `mask-carbon` | 300 to 3500 Hz with a peak at 2 kHz, and some distortion: typical for carbon microphones [4], not measured for the ANB-M-C1 | Estimate |
| `mask-magnetic` | Estimate | Estimate |
| `throat` | From 150 Hz [5]. The upper limit is an estimate: throat microphones lose the high sounds [5][6] | 10 dB less than `boom`: measured in helicopter noise [5] |
| `handset` | 300 to 3500 Hz: H-189/GR manual [7] | Estimate |

The upper limits of the background follow DCS: its `Config/sound.lua` lets outside noise into modern jets up to 800 to
1000 Hz, into early jets up to 1500 Hz, and into propeller aircraft up to 3000 Hz.

Which aircraft had which microphone is noted in `stations.json`. The Soviet ones are from [8], the British from [9], the German
and American wartime ones from [10] and [11]. Most of them describe
what an air force used at the time, not one type of aircraft. **"Guess" means that no source was found.** Corrections are
welcome.

1. [M-87/AIC, Communications Innovations](https://comm-innovations.com/m-87-aic)
2. [NASA CR-147471, Dynamic microphones M-87/AIC and M-101/AIC, 1975](https://ntrs.nasa.gov/citations/19760011210)
3. [M-100/AIC, SkyGeek](https://skygeek.com/military-specification-m-100aic-dynamic-microphone.html)
4. [Carbon Mic Tip, AMfone forum](http://amfone.net/Amforum/index.php?topic=48169.10%3Bwap2), and course material on carbon microphones
5. [Speech Intelligibility with Acoustic and Contact Microphones, RTO-MP-HFM-123, paper 7, 2005](https://publications.sto.nato.int/publications/STO%20Meeting%20Proceedings/RTO-MP-HFM-123/MP-HFM-123-07.pdf)
6. [US patent 2121778, Sound translating apparatus, 1938](https://patents.google.com/patent/US2121778A)
7. [TM 11-5965-280-15, Handset H-189/GR](https://audiomanuals.tpub.com/TM-11-5965-280-15/TM-11-5965-280-150006.htm)
8. C. T. Carey, [A Brief History of Russian Flying Helmets and Aviator Oxygen Masks, 2010](https://s450829254f6327ac.jimcontent.com/download/version/1424601566/module/8595039697/name/A_Brief_History_of_Russia_Flight_Helmets_and_Oxygen_Masks_NOV2010.pdf)
9. [Type G oxygen mask with Type 26 microphone, Australian War Memorial](https://www.awm.gov.au/collection/C234714)
10. [Throat microphone, Wikipedia](https://en.wikipedia.org/wiki/Throat_microphone)
11. [When Shure joined the Allied Forces, Shure](https://www.shure.com/en-US/performance-production/louder/audio-artifacts-when-shure-joined-the-allied-forces)
