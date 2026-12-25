# Both clients side by side

25 December 2026. The released client of 2.5.0.0 (`SR-ClientRadio.exe` from the release) and the rebuilt one ran at the same time, each on ports of its own.
A test program played everything around them, with the same input for both: DCS, the server, other programs and other players.

## What went in

- **Aircraft.** 306 messages from SRS's own export script, run outside DCS with a made-up cockpit: every one of the 100 aircraft types it knows, an unknown one and a
  spectator, each with three different sets of knobs.
- **The cockpit changing its mind:** push-to-talk, radio switch, who has the switch, hot mic, simultaneous transmission and transponder, at random.
- **Commands** of button boxes, all 21 kinds, with sensible and senseless values.
- **Settings:** the defaults, "always allow SRS hotkeys", in-game push-to-talk off, "always allow the transponder overlay", radio switches that also talk, expansion radios off,
  automatic presets off.

## What was compared after each step

What went to the server, to DCS and to flight panels; which radios the voice went out on, with encryption and unit; and all that the radio overlay shows.

| Settings | Comparisons | With voice | Differences |
|---|---|---|---|
| Default | 386 | 94 | M2 light (#114) |
| SRS hotkeys always | 386 | 111 | None |
| No in-game push-to-talk, transponder overlay always | 309 | 33 | M2 light (#114) |
| SRS hotkeys and transponder overlay always, no expansion radios, no automatic presets | 301 | 120 | M2 light (#114) |
| SRS hotkeys always, no in-game push-to-talk, switches talk | 361 | 16 | M2 light (#114) |

- **M2 light:** 2.5.0.0 leaves it on after changing to an aircraft without a transponder. Fixed in the rebuild, and in the list of changes.
- **Found and fixed:** the transponder in the messages to DCS and panels (#222).
- **Before that:** 2.5.0.0 takes radios from DCS even when the server's first answer can't be read. The rebuild waits for a readable one. No real server sends such an answer.

## Sound

External Audio of 2.5.0.0 spoke, and each client was given exactly the same packets, one client after the other. What came out of the speakers was recorded and lined up.
"The same" means within 0.4 dB in level.

| Situation | Result |
|---|---|
| AM, FM, guard, intercom, HAVEQUICK, SATCOM, SINCGARS, a radio of the Second World War | The same |
| Encryption with the right key, a wrong key, and a clear call on an encrypted radio | The same |
| Volume at 30% and at 0, another frequency | The same |
| Two callers at once on one radio, with and without interference, and on two radios | The same |
| Lobby frequency, and the server overriding effects | The same |
| Distance, with the position from DCS: 50 to 600 km | The same: full level to 300 km, then fading until only the tones are left at 350 km, and nothing from 400 km |
| Distance, as a controller with the position from LotATC, and callers with `--latitude` and `--longitude` of External Audio: 50 to 400 km | The same |
| Terrain from DCS: 30%, 70% and all of it lost, also together with distance | The same |
| Terrain from LotATC: hidden, and visible again | The same. Both also ask DCS and LotATC about the same callers |
| All 51 cockpit sounds, and an aircraft without one (`--ambient` of External Audio) | The same level within 0.1 dB, and the same spectrum within 2 dB |
| MIDS | No start tone and the MIDS end tone, as decided (#44) |
| Many short calls | 2.5.0.0 plays the last 8 ms of a call too loud, or leaves them out when the incoming volume control is off. The rebuild plays them properly (#81, decided) |
| A caller exactly north of us, 400 km away | 2.5.0.0 plays the call, because it counts no distance (#157). The rebuild doesn't |

## Hours of use

Three hours, with the same life on the 2.5.0.0 server and the rebuilt one: 80 simulated players who talk, change frequency, vanish and come back. Both real clients were
on the rebuilt server and heard a microphone that stayed open all the time and ran slightly too fast. Halfway, both servers were killed and started again.
Packets sent while someone was joining or retuning blur the count, so a loss below about 0.5% wouldn't show.

| | 2.5.0.0 | Rebuild |
|---|---|---|
| Voice packets delivered | 9.4 million, no loss seen | 9.4 million, no loss seen |
| Typical and longest delay in the server | 0.2 ms, 16 ms | 0.2 ms, 16 ms |
| Client: delay of the open microphone | 81 to 114 ms, not growing | 83 to 111 ms, not growing |
| Client: speech missed | Only while the servers restarted | The same |
| Client: memory from the first minute to the last | 204 to 241 MB | 196 to 233 MB |
| Client: processor time | 772 s | 694 s |
| Server: memory at the end | 88 MB | 189 MB |

- **Found and fixed:** the rebuilt server kept the list of all clients in memory for every player (#223). The real clients were only on this server, so the comparison of memory
  wasn't quite fair either.
- **Again with the fix:** 45 minutes with 80 equal players on each server, coming and going three times as often. From minute 26 on, the servers used 87 MB on average (2.5.0.0),
  99 MB (rebuild) and 145 MB (rebuild without the fix). Delivery and delay were the same.
- **Nothing piles up:** with 1,600 new players joining one after the other, talking, and the transmission log on, what is still in use after a full collection stays between
  22 and 25 MB from the 480th player on.

## Not compared

Keys and joysticks, how it sounds to a person, the microphone's own path, the AWACS overlay, the other tabs of the main window, VAICOM, server presets,
reconnecting by hand, and cockpits as they are in DCS.
