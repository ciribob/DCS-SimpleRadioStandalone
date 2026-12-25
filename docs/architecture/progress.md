# Progress of the rebuild

25 December 2026, branch `modernisation/phase1-tests` (draft pull request
[1047](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1047)), compared with 2.5.0.0.

**The rebuild works on Windows and does everything 2.5.0.0 does. It isn't ready to release:** two people still have to test the
voice, and a few decisions are open. Old and new clients and servers work together, and the network format hasn't changed.

## What has changed

- **Libraries instead of one big project.** Protocol, settings, radios, sound, network, client and server are separate `SRS.*`
  libraries without windows. [overview.md](overview.md) has the diagram.
- **DCS is an adapter.** The core knows nothing about DCS, LotATC or VAICOM, so another game only needs its own adapter.
- **The windows only show things.** What they show and do is in view models that don't know WPF, which is what an Avalonia client needs. [One has been started](avalonia-client.md) beside the WPF client.
- **What both desktop clients do without windows** is in `SRS.Client.Desktop`.
- **No singletons.** The program makes one client and hands it to the windows, so a program can also run several.
- **New settings code.** Existing settings files are read as they are, including special characters that used to break.
- **The DCS voice gateway** is new. It passes DCS voice chat on to SRS from the DCS server.
- **Tests.** 653 run on Windows for every push, and five of the six test projects also run on Linux.

220 bugs are listed in [known-bugs.md](known-bugs.md), many of them older than the rebuild, and about 175 are fixed. The most
serious let any program remove or rename other players, or silence everyone. What users will notice is in
[changes-since-2.5.0.0.md](changes-since-2.5.0.0.md).

## What has been tested

| | Result |
|---|---|
| Old client on the new server, new client on the old server | Connects, and voice is heard |
| DIS Gateway, two older compiled versions | Its tests pass |
| In DCS: Hornet, Huey, F-15C, A-10C II | Auto connect, cockpit radios, guard, MIDS, push-to-talk and reconnecting work |
| The Avalonia client in DCS, same four aircraft | Works, also the overlays above DCS and giving the focus back |
| Without DCS: overlays, keys, server window, recordings, External AWACS | Work |
| Linux | The libraries pass their tests. A build of the command line server and the Avalonia client ran in an Ubuntu container. The released server package has never been started |

These tests were run by scripts, so nobody has judged the sound by ear yet.

## What is left before a beta

A beta goes to people who asked for betas, so it can come before everything below is done. It needs:

1. **Two people talking** for half an hour, with 2.5.0.0 on one side for part of it (D1 to D4 and D9 of the [test plan](live-test-plan.md)). Nobody has listened to the rebuild yet.
2. **DCS once more** with the current code: done by a script on 25 December 2026 (C1 to C5, C8). Presets and the overlay above a full screen DCS weren't part of it.
3. **A real headset and joystick**, unplugged while connected (B5, B7).
4. **The installer, over an installed 2.5.0.0,** and back again. Done on copies on 25 December 2026, both ways. The real one is still to do, and a running server breaks it (#215): [installer test plan](installer-test-plan.md).
5. **Release files:** decide about the DCS voice gateway (#177: its DLLs aren't signed) and add the licence texts (#216).
6. **Release notes:** Auto Connect obeys its switch now (#136), voice only from the address of the connection (#32), and going back: 2.5.0.0 can read the new settings files.

The WPF client only. The Avalonia client has open faults (#199 to #201).

## What is left before a release

**To test** ([live-test-plan.md](live-test-plan.md))

- Voice between two people: weak signals compared with 2.5.0.0, long calls, poor Wi-Fi and encryption.
- Unplugging a headset and a joystick.
- HAVEQUICK with realistic TX, the cockpit radio selector, and LotATC or VAICOM.
- The Linux server on a Linux machine.

**To decide**

- **#176:** limits on connections, External AWACS password attempts and frequencies per packet. Any program can also claim to be
  a gateway and hear every side. 2.5.0.0 is the same.
- **#177:** signing and scanning the two DLLs of the DCS voice gateway.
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
2. The Avalonia client has everything the WPF client has on Windows (see [avalonia-client.md](avalonia-client.md)). Next is deciding whether and how a release has it: `publish.ps1`, the installer and `SR-ClientRadio.exe`, which DCS starts.
3. On Linux: a try on a real desktop with a real joystick and headset. Sound, joysticks and keys in the background work in a container, except keys on Wayland (see [avalonia-client.md](avalonia-client.md)).
