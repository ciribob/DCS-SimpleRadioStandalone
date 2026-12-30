# Microphones and masks: what we found

The background to the files in `Microphones` and to `stations.json`, as of 30 December 2026. `HOWTO.md` explains how to use
and change them. Numbers in brackets are the sources at the end.

How sure something is:

- **Measured**: from a test report.
- **Specification**: from a manual or a parts listing.
- **Estimate**: nothing was found, so it is a judgement. Please correct these first.

## The microphones

| File | Voice | Noise around it |
|---|---|---|
| `boom` | 200 to 6000 Hz (specification [1]) | +3 dB, up to 6000 Hz (estimate) |
| `mask-modern` | 200 to 6000 Hz (specification [3]), +6 dB at 3 kHz (from a measurement [2], see below) | -2 dB, up to 1000 Hz (estimate, after DCS) |
| `mask-early` | As `mask-modern` | 0 dB, up to 1500 Hz (estimate, after DCS) |
| `mask-carbon` | 300 to 3500 Hz, +6 dB at 2 kHz, light distortion (typical for carbon microphones [4]) | +2 dB, up to 3000 Hz (estimate, after DCS) |
| `mask-magnetic` | 300 to 4000 Hz, +3 dB at 2 kHz (estimate) | +2 dB, up to 3000 Hz (estimate, after DCS) |
| `throat` | 150 Hz (specification [5]) to 2500 Hz (estimate) | -7 dB, up to 800 Hz: 10 dB less than `boom` (measured [5]) |
| `handset` | 300 to 3500 Hz (specification [7]) | 0 dB, up to 3500 Hz (estimate) |

The gains for the noise are relative to the volume in the Lua scripts, and chosen so that wartime aircraft stay about as
they were.

### Boom microphones
- The M-87/AIC is a dynamic, noise cancelling microphone for 200 to 6000 Hz [1].
- NASA measured 40 of them in 1975 [2]. The average of one maker's was even from 600 to 2000 Hz, and 2 to 4 dB lower at
  300 Hz (from the tables, in microvolts).
- The US Army's HGU-56/P helicopter helmet has a boom microphone from about 200 Hz [5].

### Masks with a dynamic microphone
- The M-100/AIC, 200 to 6000 Hz, was made for the MBU-5/P mask. It is listed for the F-4, A-10, F-16 and others [3].
- NASA also measured 30 M-101/AIC mask microphones [2]. Two makers' gave four to five times as much at 3000 Hz as at
  1000 Hz, which is 12 to 14 dB. **We only saw this in a summary of a badly scanned table**, so the file uses 6 dB.
- The newer M-169A/AIC, for the MBU-12/P and MBU-20/P, rejects noise better than the M-101/AIC according to its maker [12].
  No figures were found.
- A mask also changes the voice itself: it lengthens the vocal tract, and under pressure the first two resonances of all
  vowels move towards 780 and 1450 Hz [13]. That is a simulation, and a fixed filter can't imitate it, so it is left out.

### Wartime masks
- The American ANB-M-C1 is a carbon microphone for the oxygen mask [11]. No measurement of it was found. Carbon microphones in
  general reach from 200 or 300 Hz to 3000 to 5000 Hz, peak around 2 kHz, and distort by 5 to 10% [4].
- The British Type G mask had a Type 26 magnetic microphone, and the later Type H a Type 57 [9]. No figures were found.

### Throat microphones
- They pick up the throat, before the tongue and lips form the sounds. So they are less clear, above all for consonants [5].
- In simulated Black Hawk noise of 106 dB(A), the voice stood out from the noise by about 10 dB more than with a boom
  microphone. It was still understood less well [5].
- A modern one reaches from 150 to 5000 Hz, "an improvement" over the earlier ones [5]. The vibration of the throat falls off
  quickly with frequency [6]. The limit of 2500 Hz for the old ones is an estimate from that.
- Luftwaffe, USAAF, RAF and Soviet crews all used them in the war [10].

### Handsets
- The H-189/GR is specified for 300 to 3500 Hz [7].

### Noise and DCS
Nothing usable was found on how much noise a mask keeps out at each frequency. One study says that the exhalation valve is
the main way in [14]. The limits therefore follow DCS: its `Config/sound.lua` lets outside noise into modern jets up to 800
to 1000 Hz, into the F-86F, MiG-15bis and L-39 up to 1500 Hz, and into propeller aircraft and helicopters up to 3000 Hz. That is about the
cockpit and not the mask, so it is only a guide to the period.

## Which aircraft

| Side | What the sources say |
|---|---|
| Soviet, to the MiG-21 | Throat microphones LA-3 and LA-5. MiG-15 pilots wore the LA-3. The KM-30 mask had no microphone. The KM-32 had room for one, but pilots preferred the throat microphone [8] |
| Soviet, from the MiG-29 and Su-27 | Microphone in the mask: KM-34D series 2 and KM-35 [8] |
| Soviet helicopters | The Mi-8 and Mi-24P have a laryngophone switch in DCS |
| Luftwaffe | Throat microphones Mi 4 in the LKp 101 helmets [10][15] |
| RAF | Type G mask with a magnetic microphone, from 1942 or 1943 [9] |
| USAAF | ANB-M-C1 in the mask. Throat microphones T-20 and T-30 were used too [10][11] |
| US jets | MBU-5/P with M-100/AIC: F-4. MBU-20/P with M-169A/AIC: F-16 [3][12] |
| US Army helicopters | HGU-56/P with a boom microphone: UH-60 [5] |

Most of these describe an air force, not one type of aircraft. `stations.json` marks the aircraft without any source as a
guess, 32 of 53. These are the ones where a correction helps most:

- **F-86F:** the A-13A mask of its time used the ANB-M-C1, but dynamic microphones were coming in.
- **French, Swedish, Spanish and Italian aircraft:** Mirage F1, Mirage 2000, Viggen, C-101 and MB-339.
- **MiG-21 and Su-25:** both masks and throat microphones were in use, depending on the year.
- **Helicopters:** Gazelle and Ka-50.

## Not done
- **Breathing.** Breathing noise in a mask is broadband and about as loud as speech, but only while breathing in, according to a patent
  on breathing masks [16]. DCS's A-10C assumes 12 breaths a minute.
- **Mask off.** The F-14 in DCS has a position for each mask (arguments 2020 and 2021), which a script should be able to read.

## Sources

Read:

1. [M-87/AIC, Communications Innovations](https://comm-innovations.com/m-87-aic)
2. [NASA CR-147471, Dynamic microphones M-87/AIC and M-101/AIC, 1975](https://ntrs.nasa.gov/citations/19760011210), as scanned text. The curves are only in the PDF and weren't seen
3. [M-100/AIC, SkyGeek](https://skygeek.com/military-specification-m-100aic-dynamic-microphone.html)
5. [Speech Intelligibility with Acoustic and Contact Microphones, RTO-MP-HFM-123, paper 7, 2005](https://publications.sto.nato.int/publications/STO%20Meeting%20Proceedings/RTO-MP-HFM-123/MP-HFM-123-07.pdf)
6. [US patent 2121778, Sound translating apparatus, 1938](https://patents.google.com/patent/US2121778A)
8. C. T. Carey, [A Brief History of Russian Flying Helmets and Aviator Oxygen Masks, 2010](https://s450829254f6327ac.jimcontent.com/download/version/1424601566/module/8595039697/name/A_Brief_History_of_Russia_Flight_Helmets_and_Oxygen_Masks_NOV2010.pdf)
10. [Throat microphone, Wikipedia](https://en.wikipedia.org/wiki/Throat_microphone)
11. [When Shure joined the Allied Forces, Shure](https://www.shure.com/en-US/performance-production/louder/audio-artifacts-when-shure-joined-the-allied-forces)
13. M. Vojnović et al., [Influence of Overpressure Breathing on Vowel Formant Frequencies, 2021](https://bibliotekanauki.pl/articles/1953505.pdf)

Only seen as a search result, so check them before relying on them:

4. [Carbon Mic Tip, AMfone forum](http://amfone.net/Amforum/index.php?topic=48169.10%3Bwap2), and course material on carbon microphones
7. [TM 11-5965-280-15, Handset H-189/GR](https://audiomanuals.tpub.com/TM-11-5965-280-15/TM-11-5965-280-150006.htm)
9. [Type G mask with Type 26 microphone](https://www.awm.gov.au/collection/C234714) and [Type H with Type 57](https://awm.gov.au/collection/C1002661), Australian War Memorial
12. [M-169A](https://shop.gentexcorp.com/gentex-mask-microphone-m169a-mod/) and [MBU-20/P](https://shop.gentexcorp.com/gentex-mbu-20-p-oxygen-mask/), Gentex
14. [Static and dynamic noise transmission over an oxygen mask, IEEE](https://ieeexplore.ieee.org/document/197180/)
15. [Listing of an LKpN 101 helmet with throat microphone](https://www.ima-usa.com/products/original-german-wwii-luftwaffe-lkpn101-netzkopfhaube-summer-flying-helmet-with-earphones-throat-mic)
16. [US patent 7139701, inhalation noise](https://image-ppubs.uspto.gov/dirsearch-public/print/downloadPdf/7139701)

Could not be opened, and likely the best next step:

- [ADA141303](https://apps.dtic.mil/sti/pdfs/ADA141303.pdf): the M-101 microphone in the MBU-5/P mask
- [AD0748202](https://apps.dtic.mil/sti/tr/pdf/AD0748202.pdf): Speech Intelligibility in Naval Aircraft Radios
- [ADA103395](https://apps.dtic.mil/sti/tr/pdf/ADA103395.pdf): Aural Communication in Aviation, 1981
- [A-13, MS22001 and MBU-3/P masks](http://www.best-of-flightgear.dk/22001oxy.htm)
- MIL-PRF-26542, the specification of these microphones
