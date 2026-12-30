# Progress of the rebuild

26 December 2026, branch `modernisation/phase1-tests` (draft pull request
[1047](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1047)), compared with 2.5.0.0.

**The rebuild works on Windows and does everything 2.5.0.0 does. It isn't ready to release:** two people still have to test the
voice, and a few decisions are open. Old and new clients and servers work together, and the network format hasn't changed.

## Where we stopped, 26 December 2026, evening

- **Tests.** On GitHub every test passes for this branch, `modernisation/avalonia-client` and `modernisation/dcs-gateway`, on Windows and Linux.
  The SignPath test signing, which failed from 16:42, is switched off in `build.yml` for now.
- **Done today.** The default favourite is selected at start, every text has a Chinese translation, the unused OggVorbisEncoder package is gone,
  and [rebuild-summary.md](rebuild-summary.md) explains the rebuild to other developers.
- **Test build.** `install-build-2` is commit `af02e746`. The one before it, `58a316a7`, was compared with the real 2.5.0.0 client on 27 December: the only
  differences are the M2 light (#114) and the new sound of the La-7. It then ran for two hours with 150 simulated players, without lost voice or wrong data.
  `af02e746` only adds the client's TCP keepalive (#270); its packaged programs were tried. See [side-by-side.md](side-by-side.md).
- **Before a beta.** A voice test with two people, unplugging a real headset and joystick, a real installer run and a real unattended update.
  A native speaker should read the Chinese texts.
- **Since then.** #217, #247, #250, #251, #258 and #264 to #270 are fixed. The F-100D and La-7 have cockpit sounds of their own.
- **Still open.** #29 (HAVEQUICK's conference mode), #249, #259 and #260 can wait until after the release. #261 only needs "beta" in the title of the release. See [known-bugs.md](known-bugs.md).

## What has changed

- **Libraries instead of one big project.** Protocol, settings, radios, sound, network, client and server are separate `SRS.*`
  libraries without windows. [overview.md](overview.md) has the diagram.
- **DCS is an adapter.** The core knows nothing about DCS, LotATC or VAICOM, so another game only needs its own adapter.
- **The windows only show things.** What they show and do is in view models that don't know WPF, which is what an Avalonia client needs. One has been started on the branch `modernisation/avalonia-client`.
- **What both desktop clients do without windows** is in `SRS.Client.Desktop`.
- **No singletons.** The program makes one client and hands it to the windows, so a program can also run several.
- **New settings code.** Existing settings files are read as they are, including special characters that used to break.
- **The DCS voice gateway**, which passes DCS voice chat on to SRS, isn't part of this. It is on the branch `modernisation/dcs-gateway`, and [described here](../dcs-voice-gateway.md) as an example of a gateway.
- **Tests.** 653 run on Windows for every push, and five of the six test projects also run on Linux.

220 bugs are listed in [known-bugs.md](known-bugs.md), many of them older than the rebuild, and about 175 are fixed. The most
serious let any program remove or rename other players, or silence everyone. What users will notice is in
[changes-since-2.5.0.0.md](changes-since-2.5.0.0.md).

The manual is now in the repository and published at <https://ciribob.github.io/DCS-SimpleRadioStandalone/>. It replaces the wiki.

## What has been tested

| | Result |
|---|---|
| Old client on the new server, new client on the old server | Connects, and voice is heard |
| DIS Gateway, two older compiled versions | Its tests pass |
| Both clients side by side with the same input: 100 aircraft types, 1,743 comparisons, and sound in about 100 situations | The same, apart from decided changes: [side-by-side.md](side-by-side.md) |
| In DCS: Hornet, Huey, F-15C, A-10C II | Auto connect, cockpit radios, guard, MIDS, push-to-talk and reconnecting work |
| Without DCS: overlays, keys, server window, recordings, External AWACS | Work |
| Linux | The libraries pass their tests. A build of the command line server ran in an Ubuntu container. The released server package has never been started |

These tests were run by scripts, so nobody has judged the sound by ear yet.

## What is left before a beta

A beta goes to people who asked for betas, so it can come before everything below is done. It needs:

1. **Two people talking** for half an hour, with 2.5.0.0 on one side for part of it (D1 to D4 and D9 of the [test plan](live-test-plan.md)). Nobody has listened to the rebuild yet.
2. **DCS once more** with the current code: done by a script on 25 December 2026 (C1 to C5, C8). Presets and the overlay above a full screen DCS weren't part of it.
3. **A real headset and joystick**, unplugged while connected (B5, B7).
4. **The installer, over an installed 2.5.0.0,** and back again. Done on copies on 25 December 2026, both ways. The real one is still to do: [installer test plan](installer-test-plan.md).
5. **Release notes:** Auto Connect obeys its switch now (#136), voice only from the address of the connection (#32), **gateways on another computer need `GATEWAY_ALLOWED_IPS` or `ALLOW_GATEWAYS`** (#176), the HTTP API key is no longer in the log (#224), bindings to the centre of a hat (#90), exit codes of External Audio (#97), **SRS starts with the default favourite** (#248), an empty API key (D13), and going back: 2.5.0.0 can read the new settings files.

## What is left before a release

**To test** ([live-test-plan.md](live-test-plan.md))

- Voice between two people: weak signals compared with 2.5.0.0, long calls, poor Wi-Fi and encryption.
- Unplugging a headset and a joystick.
- HAVEQUICK with realistic TX, the cockpit radio selector, and LotATC or VAICOM.
- The Linux server on a Linux machine.

**To decide:** see [decisions-before-beta.md](decisions-before-beta.md).

- **#176:** limits on connections, External AWACS password attempts and frequencies per packet. Any program can also claim to be
  a gateway and hear every side. 2.5.0.0 is the same.
- **#178:** GitHub shows a build as failed when VirusTotal is slow.
- **#169:** whether MIDS should go silent while transmitting with realistic TX. It doesn't now, as in 2.5.0.0.
- By ear or eye: MIDS tones (#44), how fast a hum fades (#82) and the volume while dragging (#111).

## Done last

- Typing a frequency is no longer interrupted by a call (#137), and two unreliable tests are repaired.
- `SRS.Audio` gets only the values it needs instead of all settings, and hides its internals. External Audio shares its resampler
  with the client, with exactly the same sound.
- Memory use on the voice path was measured ([optimisations.md](optimisations.md)). The server now sends without allocating. The rest
  is small and stays as it is.
- Measuring found one more old bug: the server's log filled up when a player's program was gone (#182).

## After that

1. The voice test with two people, so sound problems aren't confused with a new user interface.
