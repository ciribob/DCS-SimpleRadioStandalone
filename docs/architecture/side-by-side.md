# Both clients side by side

25 and 26 December 2026. The released client of 2.5.0.0 (`SR-ClientRadio.exe` from the release) and the rebuilt one ran at the same time, each on ports of its own.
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
- **Repeated on 26 December 2026:** the five F-14 types, the F-4E, the JF-17 and the MB-339 types, nine in all. The made-up cockpit had answered with numbers where
  these scripts expect yes or no, and both clients refuse such a message, so the first comparison said little about them. With proper answers: 136 comparisons, no differences.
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

## Recordings

Both clients recorded the same calls, two callers on one radio and on two radios, with one file per radio.

| | Result |
|---|---|
| MP3 | 11 files each with the same names, also those of silent radios (#237, kept). Same sample rate, same amount of speech, and the same level within 0.1 dB |
| Opus | 11 files each with the same names. Sizes within 100 bytes. What is in them wasn't compared |

The rebuild's files are half a second longer, because it also keeps the last half second before disconnecting (#164).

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

### Two more hours, with aircraft

26 December 2026, build of `cf1ef8ba`: 150 simulated players on each server, in 94 aircraft types with positions, transponders and all 8 kinds of radio. Both real clients
were on the rebuilt server and got a new aircraft over DCS's UDP connection every minute. After an hour both servers were killed and started again.

| | 2.5.0.0 | Rebuild |
|---|---|---|
| Voice packets, 9.8 million in all | About 2,100 fewer than due, in 9 of the 120 minutes | None missing in any minute |
| What the server told players about others, checked again and again | 103 times outdated | Always right |
| Voice to a radio that shouldn't hear it | 37,227 packets | None |
| Client: delay of an open microphone on AM | 80 to 106 ms, not growing | The same |
| Client: memory from the first minute to the last | 208 to 303 MB | 204 to 284 MB |
| Client: processor time | 479 s | 408 s |
| Server: memory | 88 to 122 MB | 150 to 213 MB |

- **The outdated data of 2.5.0.0** came after the restart: a player who is back before the server noticed that the old connection is gone isn't attached properly (#34, fixed in
  the rebuild).
- **Both clients showed and sent the same** in all 118 comparisons.
- **The server's memory** isn't quite comparable, because the real clients were only on the rebuilt one.

### An open intercom microphone

26 December 2026: both real clients and simulated players in the same aircraft, all with an open intercom microphone, for 30 minutes.

| | 2.5.0.0 | Rebuild |
|---|---|---|
| Delay, measured every minute | 85 to 115 ms, not growing | 80 to 106 ms, not growing |
| Speech missed | None | None |
| Packets sent by the client's own hot mic in 25 minutes | 37,826 | 37,826 |

## Not compared

Keys and joysticks, how it sounds to a person, the microphone's own path, the AWACS overlay, the other tabs of the main window, VAICOM, server presets,
reconnecting by hand, and cockpits as they are in DCS.

## Again after the ten improvements

On 26 December 2026, with commit `c88287a6`, which has all [ten improvements](review-2026-12-26.md):

| | Compared | Result |
|---|---|---|
| Messages, radios, push-to-talk and overlay | 306 messages of 102 aircraft types, with four random commands for each: 1,534 comparisons, 524 of them with voice | 15 differences, all the M2 light (#114) |
| Sound | Terrain and LotATC, many short calls, 55 cockpit sounds | The same level to within 0.1 dB, except the end of short calls (#81) |

## Again on 27 December 2026

With commit `8bcd052d`, the build in `install-build-2`:

| | Compared | Result |
|---|---|---|
| Messages, radios, push-to-talk and overlay | The same 1,534 comparisons, 524 of them with voice | 15 differences, all the M2 light (#114) |
| Voice | Terrain, LotATC and many short calls | The same level to within 0.1 dB, and 0.3 dB for many short calls, whose ends differ (#81) |
| Cockpit sounds | 55, by the names in the files and in the scripts | The same level to within 0.1 dB. Only the La-7 differs, as it has a sound now (#251). The F-100D's new sound wasn't in this list |

### The last changes, and two more hours

With commit `58a316a7`, which adds the IDENT fixes of the C-101 (#266), lower-case sound names (#267) and radio model names in any case (#268):

| | Compared | Result |
|---|---|---|
| Messages, radios, push-to-talk and overlay | The same 1,534 comparisons | 15 differences, all the M2 light (#114) |
| Voice | Terrain, LotATC and many short calls | The same level to within 0.1 dB, and 0.4 dB for many short calls (#81) |
| Cockpit sounds | 55 | The same level, except the La-7 (#251) |

Then two hours with 150 simulated players on each server, in 94 aircraft types and all 8 kinds of radio, as on 26 December. Both real clients ran all the time,
with a microphone left open. After an hour both servers were killed and started again.

| | 2.5.0.0 | Rebuild |
|---|---|---|
| Voice packets, 9.8 million to each | 2,136 fewer than due, in 9 of the 120 minutes | None missing in any minute |
| Delay in the server: typical, longest | 0.2 ms, 21 ms | 0.2 ms, 21 ms |
| What the server told players about others, about 14,370 checks | 105 times outdated | Always right |
| Voice to a radio that shouldn't hear it | 37,259 packets | None |
| Client: delay of the open microphone | 64 to 142 ms, not growing | 64 to 150 ms, not growing |
| Client: memory | 206 to 333 MB | 207 to 306 MB |
| Client: processor time | 476 s | 361 s |
| Server: memory | 92 to 146 MB | 115 to 238 MB, up and down without a trend |
| Server: processor time | 612 s | 933 s, about an eighth of one core |

- **Both clients showed and sent the same** in all 118 comparisons. During the restart both missed the same 5 packets.
- **The missing packets of 2.5.0.0** are in the same nine minutes as in the run of 26 December, where they weren't noticed at first. The simulated players
  do the same in every run, so it isn't the network. Outdated radios in the server would explain it, but that wasn't traced.
- **The rebuilt server uses more** memory and processor time than that of 2.5.0.0. Neither grows.
