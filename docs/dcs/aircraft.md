---
title: Aircraft
parent: SRS in DCS
nav_order: 3
---

# Aircraft

What SRS knows about each aircraft. In the overlay, press **?** to see the same for the one you are in: [SRS keys and cockpit controls](keys.md) explains it.

- **Aircraft:** the name DCS uses. Use it for [profiles](../client/profiles.md).
- **Intercom:** crew members in the same aircraft can talk on it.
- **Cockpit PTT:** the push-to-talk in the cockpit works in SRS, if **Allow INCOCKPIT DCS Controlled PTT** is on.
- **Cockpit switch:** the radio you select in the cockpit is the one SRS talks on.
- **Hot mic:** the intercom can be open without a key.
- **IFF:** SRS reads the transponder of the cockpit.

An aircraft that isn't in this list works like those of Flaming Cliffs: you set everything in the overlay. Mods can bring a script of their own, see [For developers](../developers/index.md).

| Aircraft | Radios | Intercom | Cockpit PTT | Cockpit switch | Hot mic | IFF | Notes |
|---|---|---|---|---|---|---|---|
| A-10A | AN/ARC-186(V)<br>AN/ARC-164 UHF<br>AN/ARC-186(V) FM |  |  |  |  |  |  |
| A-10C | AN/ARC-186(V) AM<br>AN/ARC-164 UHF<br>AN/ARC-186(V)FM |  | Yes | Yes |  | Yes | Using cockpit PTT (HOTAS Mic Switch) requires use of VoIP bindings. |
| A-10C_2 | AN/ARC-210 VHF/UHF<br>AN/ARC-164 UHF<br>AN/ARC-186(V)FM |  | Yes | Yes |  | Yes | Using cockpit PTT (HOTAS Mic Switch) requires use of VoIP bindings. |
| A-29B | XT-6013 COM1<br>XT-6313D COM2<br>KTR-953 HF |  |  |  |  |  |  |
| A-4E-C | AN/ARC-51BX |  |  |  |  |  |  |
| AH-64D_BLK_II | AN/ARC-186 VHF<br>AN/ARC-164 UHF<br>AN/ARC201D FM1<br>AN/ARC-201D FM2<br>AN/ARC-220 HF | Yes | Yes | Yes | Yes | Yes | Recommended: Always Allow SRS Hotkeys - OFF. Bind Intercom Select & PTT, Radio PTT and DCS RTS up down |
| AH-6J | AN/ARC-186<br>AN/ARC-182<br>AN/ARC-210 | Yes |  | Yes | Yes |  |  |
| AJS37 | FR 22<br>FR 24 |  |  |  |  | Yes |  |
| AV8BNA | ARC-210 - COMM1<br>ARC-210 - COMM2 |  |  |  |  |  |  |
| Bf-109K-4 | FuG 16ZY |  | Yes |  |  |  |  |
| C-101CC | V/TVU-740<br>20B VHF | Yes |  | Yes | Yes | Yes | The hot mic talk button (labeled TALK in cockpit) must be pulled out |
| C-101EB | AN/ARC-164 UHF<br>AN/ARC-134 | Yes |  | Yes | Yes | Yes | Pull the HOT MIC breaker up to enable HOT MIC |
| C-130J-30 | UHF1<br>UHF2<br>VHF1<br>VHF2<br>HF1<br>HF2<br>SAT<br>PVT | Yes | Yes | Yes | Yes | Yes | Use COMMON PTT and SPECIAL INTERCOM for HOTAS controls |
| CH-47Fbl1 | AN/ARC-201 FM1<br>AN/ARC-164 UHF<br>AN/ARC-186 VHF<br>AN/ARC-220 HF<br>AN/ARC-201 FM2 | Yes | Yes | Yes |  |  |  |
| Christen Eagle II | KY-197A | Yes |  |  |  |  |  |
| EA-18G | AN/ARC-210 - COMM1<br>AN/ARC-210 - COMM2<br>MIDS A<br>MIDS B |  |  |  |  | Yes |  |
| F-100D | AN/ARC-34 |  | Yes |  |  | Yes |  |
| F-104G | AN/ARC-552<br>TR-3 |  |  |  |  |  |  |
| F-14A-135-GR | AN/ARC-159(V)<br>AN/ARC-182(V) | Yes | Yes | Yes | Yes | Yes |  |
| F-14A-135-GR-Early | AN/ARC-159(V)<br>AN/ARC-182(V) | Yes | Yes | Yes | Yes | Yes |  |
| F-14A-95-GR | AN/ARC-159(V)<br>AN/ARC-182(V) | Yes | Yes | Yes | Yes | Yes |  |
| F-14B | AN/ARC-159(V)<br>AN/ARC-182(V) | Yes | Yes | Yes | Yes | Yes |  |
| F-14BU | AN/ARC-159(V)<br>AN/ARC-182(V) | Yes | Yes | Yes | Yes | Yes |  |
| F-15C | AN/ARC-164 UHF-1<br>AN/ARC-164 UHF-2 |  |  |  |  |  |  |
| F-15ESE | AN/ARC-164 UHF-1<br>AN/ARC-164 UHF-2 | Yes |  |  | Yes | Yes |  |
| F-16C_50 | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-16D_50 | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-16D_50_NS | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-16D_52 | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-16D_52_NS | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-16D_Barak_30 | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-16D_Barak_40 | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-16I | AN/ARC-164<br>AN/ARC-222 |  |  |  |  | Yes |  |
| F-4E-45MC | AN/ARC-164 COMM<br>AN/ARC-164 AUX | Yes | Yes | Yes | Yes | Yes | Expansion Radio requires Always allow SRS Hotkeys on. 2nd radio is receive only |
| F-5E-3 | AN/ARC-164 |  | Yes |  |  | Yes | Only one radio by default |
| F-86F Sabre | AN/ARC-27 |  | Yes |  |  |  | Only one radio by default |
| F-99 unknown | FC3 VHF<br>FC3 UHF<br>FC3 FM<br>FC3 HF |  |  |  |  |  |  |
| F4U-1D | AN/ARC-5 |  |  | Yes |  |  |  |
| F4U-1D_CW | AN/ARC-5 |  |  | Yes |  |  |  |
| FA-18C_hornet | AN/ARC-210 - COMM1<br>AN/ARC-210 - COMM2<br>MIDS A<br>MIDS B |  |  |  |  | Yes |  |
| FA-18E | AN/ARC-210 - COMM1<br>AN/ARC-210 - COMM2<br>MIDS A<br>MIDS B |  |  |  |  | Yes |  |
| FA-18F | AN/ARC-210 - COMM1<br>AN/ARC-210 - COMM2<br>MIDS A<br>MIDS B |  |  |  |  | Yes |  |
| FW-190A8 | FuG 16ZY |  |  |  |  |  |  |
| FW-190D9 | FuG 16ZY |  |  |  |  |  |  |
| Hawk | AN/ARC-164 UHF<br>ARI 23259/1 |  |  |  |  |  |  |
| Hercules | AN/ARC-164 UHF<br>AN/ARC-186(V) AM<br>AN/ARC-186(V) FM | Yes |  |  | Yes |  |  |
| J-11A | R-800<br>R-864 |  |  |  |  |  |  |
| JF-17 | R&S M3AR COMM1<br>R&S M3AR COMM2 |  |  |  |  | Yes |  |
| Ka-50 | R-800L14 V/UHF<br>R-828 |  |  | Yes |  |  |  |
| Ka-50_3 | R-800L14 V/UHF<br>R-828 |  |  | Yes |  |  |  |
| L-39C | R-832M | Yes | Yes | Yes |  |  |  |
| L-39ZA | R-832M | Yes | Yes | Yes |  |  |  |
| La-7 | RSI-4 |  |  |  |  |  |  |
| M-2000C | TRT ERA 7000 V/UHF<br>TRT ERA 7200 UHF |  | Yes | Yes |  | Yes |  |
| M-2000D | TRT ERA 7000 V/UHF<br>TRT ERA 7200 UHF |  | Yes | Yes |  | Yes |  |
| MB-339A | AN/ARC-150(V)2 - UHF COMM1<br>SRT-651/N - V/UHF COMM2 | Yes | Yes | Yes |  | Yes | To enable the Intercom HotMic pull the INT knob located on ICS |
| MB-339APAN | AN/ARC-150(V)2 - UHF COMM1<br>SRT-651/N - V/UHF COMM2 | Yes | Yes | Yes |  | Yes | To enable the Intercom HotMic pull the INT knob located on ICS |
| MH-60R | AN/ARC-201 (1)<br>AN/ARC-164(V)<br>AN/ARC-186(V)<br>AN/ARC-201 (2)<br>AN/ARC-220 | Yes | Yes | Yes | Yes |  |  |
| MH-6J | AN/ARC-186<br>AN/ARC-182<br>AN/ARC-210 | Yes |  | Yes | Yes |  |  |
| Mi-24P | R-863<br>R-828<br>JADRO-1I | Yes | Yes | Yes | Yes |  | Use Radio/ICS Switch to control Intercom Hot Mic |
| Mi-8MT | R-863<br>JADRO-1A<br>R-828 | Yes | Yes | Yes |  |  |  |
| MiG-15bis | RSI-6K |  | Yes |  |  |  | Only one radio by default |
| MiG-19P | RSIU-4V |  | Yes |  |  |  | Only one radio by default |
| MiG-21Bis | R-832 |  | Yes |  |  |  | Only one radio by default |
| MiG-29 Fulcrum | R-862 |  |  |  |  |  |  |
| MiG-29A | R-862 |  |  |  |  |  |  |
| MiG-29G | R-862 |  |  |  |  |  |  |
| MiG-29S | R-862 |  |  |  |  |  |  |
| Mirage-F1BE | TRAP-136 V/UHF<br>TRAP-137B UHF | Yes |  |  |  | Yes |  |
| Mirage-F1CE | TRAP-136 V/UHF<br>TRAP-137B UHF |  |  |  |  | Yes |  |
| Mirage-F1EE | TRAP-136 V/UHF<br>TRAP-137B UHF |  |  |  |  | Yes |  |
| MosquitoFBMkVI | SCR522A<br>R1155<br>T1154 | Yes | Yes |  |  |  |  |
| OH-6A | AN/ARC-54 VHF FM<br>AN/ARC-51 UHF | Yes |  | Yes | Yes |  |  |
| OH58D | AN/ARC-201D FM1<br>AN/ARC-164 UHF<br>AN/ARC-186 VHF<br>AN/ARC-201D FM2 | Yes | Yes | Yes | Yes |  | VOX control for intercom volume |
| P-47D-30 | SCR522 |  | Yes |  |  |  | Only one radio by default |
| P-47D-30bl1 | SCR522 |  | Yes |  |  |  | Only one radio by default |
| P-47D-40 | SCR522 |  | Yes |  |  |  | Only one radio by default |
| P-51D | SCR522A |  | Yes |  |  |  | Only one radio by default |
| P-51D-30-NA | SCR522A |  | Yes |  |  |  | Only one radio by default |
| PUCARA | SUNAIR ASB-850 COM1<br>RTA-42A BENDIX COM2 | Yes |  |  |  |  |  |
| SA342L | TRAP 138A<br>TRA 6031 UHF<br>TRC 9600 PR4G | Yes |  | Yes | Yes | Yes |  |
| SA342M | TRAP 138A<br>TRA 6031 UHF<br>TRC 9600 PR4G | Yes |  | Yes | Yes | Yes |  |
| SA342Minigun | TRAP 138A<br>TRA 6031 UHF<br>TRC 9600 PR4G | Yes |  | Yes | Yes | Yes |  |
| SA342Mistral | TRAP 138A<br>TRA 6031 UHF<br>TRC 9600 PR4G | Yes |  | Yes | Yes | Yes |  |
| SH60B | AN/ARC-182 (1)<br>AN/ARC-182 (2)<br>DATA LINK (D/L)<br>AN/ARC-174(A)<br>UHF/VHF BACKUP | Yes | Yes | Yes | Yes |  |  |
| SK-60 | AN/ARC-164 UHF | Yes |  |  |  |  |  |
| SpitfireLFMkIX | A.R.I. 1063 |  |  |  |  |  |  |
| SpitfireLFMkIXCW | A.R.I. 1063 |  |  |  |  |  |  |
| Su-25 | R-862<br>R-828 |  |  |  |  |  |  |
| Su-25T | R-862<br>R-828 |  |  |  |  |  |  |
| Su-27 | R-800<br>R-864 |  |  |  |  |  |  |
| Su-33 | R-800<br>R-864 |  |  |  |  |  |  |
| T-45 | AN/ARC-182(V) - 1<br>AN/ARC-182(V) - 2 | Yes | Yes | Yes | Yes |  |  |
| TF-51D | SCR522A |  | Yes |  |  |  | Only one radio by default |
| UH-1H | AN/ARC-131<br>AN/ARC-51BX - UHF<br>AN/ARC-134 | Yes | Yes | Yes | Yes | Yes | Hot mic on INT switch |
| UH-60L | AN/ARC-201 (1)<br>AN/ARC-164(V)<br>AN/ARC-186(V)<br>AN/ARC-201 (2)<br>AN/ARC-220 | Yes | Yes | Yes | Yes |  |  |
| UH-60L_DAP | AN/ARC-201 (1)<br>AN/ARC-164(V)<br>AN/ARC-186(V)<br>AN/ARC-201 (2)<br>AN/ARC-220 | Yes | Yes | Yes | Yes |  |  |
| VSN_F104C | AN/ARC-66 | Yes | Yes |  |  | Yes |  |
| VSN_F4B | AN/ARC-164 UHF |  |  |  |  |  |  |
| VSN_F4C | AN/ARC-164 UHF |  |  |  |  |  |  |
| Yak-52 | Baklan 5 | Yes |  |  |  |  |  |
