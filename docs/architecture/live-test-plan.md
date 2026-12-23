# Live test plan

One session in DCS that covers as much as possible of [changes-since-2.4.1.0.md](changes-since-2.4.1.0.md). That file stays the
full checklist: tick a row there once it is checked. Numbers such as #44 are bugs in [known-bugs.md](known-bugs.md).

| Part | What | Needs | Time, roughly |
|---|---|---|---|
| A | Decisions | Nothing, or your ears | 10 min |
| B | Alone, without DCS | A headset | 20 min |
| C | Alone in DCS | DCS | 30 min |
| D | With somebody else | A second person, ideally one on Wi-Fi | 30 min |
| E | Only if there is time | See each row | |

**With only half an hour:** B1 to B4, C1 to C6. They cover what would stop a release.

## Setup

The test build is in `install-build-2`. It isn't in git. It was made on 23 December 2026 from commit `06be4cb5`, with
`publish.ps1 -NoSign -NoRedist`, so it has everything up to and including the fixes of the third review.

`install-build` has an older build, from `4aac2f48`. It lacks the two structure rounds and those fixes, such as recordings (#164)
and reconnecting in flight (#166), so don't use it for this test. `publish.ps1` **deletes `install-build`** when it runs.

1. Close every other SRS client **and** server: the installed ones and those from `install-build`. They all use the same ports.
   They also all show 2.4.1.0, so check which one is running by its folder.
2. Start `install-build-2\Server\SRS-Server.exe`. It makes a new `server.cfg` with the default settings.
3. Start `install-build-2\Client\SR-ClientRadio.exe` from its own folder. It has a copy of the settings and the default profile of
   the installed client, whose own files are not touched.
4. The DCS scripts already installed work with this build, because what DCS and SRS send each other hasn't changed. They don't
   test the new radio export, which runs from GameGUI instead of `Export.lua` (pull request 1046). For that, run this build's
   `Installer.exe`, best after everything else. It replaces the installed SRS **programs** as well as the scripts and
   `lua-srs.dll` in DCS, and takes the old SRS line out of `Export.lua`.

To go back: close both and start the installed ones. After using the new installer, install 2.4.1.0 again.

**A voice to listen to**, instead of a second person. In PowerShell, in `install-build-2\ExternalAudio`:

```powershell
.\DCS-SR-ExternalAudio.exe -t "Radio check, one two three four five six seven eight nine ten" -f 251 -m AM -c 2 -n Tester
```

Change `-f` and `-m` for other radios: `-f 243 -m FM` for guard, `-m MIDS` for data link. `-c` is the side: 1 red, 2 blue.

**If something is wrong,** note the time and what you expected, and try the same in 2.4.1.0. Keep `clientlog.txt` and
`serverlog.txt` from the folders of the programs.

## A. Decisions

Rows marked *Review*: choices made during the rewrite. Write yes or no. The first group can be decided by reading.

| # | Now | 2.4.1.0 | Suggestion | Yes / no |
|---|---|---|---|---|
| 2 | Players who vanish leave the list after about 45 s | Up to two hours | Yes | |
| 21, 34 | A reconnect from the same IP replaces the old connection at once | Two connections with one ID | Yes | |
| 54 | Players can connect while UPnP is still looking for the router; stopping takes up to 4 s | Everybody waits for UPnP | Yes | |
| 15 | `server.cfg`, `global.cfg` and profiles list every setting from the start | A setting appears once it is used | Yes | |
| | `ClientIdLong`, `MicBoost` and `RadioSize` are no longer added | Written, but unused | Yes | |
| | Adding a profile whose file exists opens it | Starts empty and overwrites it | Yes | |
| | Unknown keys in `[General Settings]` stay in the file, but don't reach clients | They reach clients | Yes, unless a tool relies on it | |
| 13 | `true` and `false` always in lower case, also for clients and the HTTP API | Sometimes `True` | Yes, unless a tool compares the text exactly | |

These need listening or trying first:

| # | Now | 2.4.1.0 | Where | Yes / no |
|---|---|---|---|---|
| 111 | Overlay volumes change while dragging, and by clicking | When the handle is let go | B4 | |
| 44 | MIDS calls: no start tone, and the MIDS end tone | Normal radio tones | C5 | |
| 87 | The end tone comes 80 ms later | At once | B2, D1 | |
| 82 | A constant hum fades in 2 s | 3 s | D2 | |

Open questions, where nothing has changed yet:

| # | Question | Suggestion |
|---|---|---|
| 76 | When the chosen **microphone** is unplugged, the default one, such as a webcam, transmits meanwhile. Keep that, or stay silent? | Stay silent: nobody expects another microphone to be live |
| 121 | With profiles `F-1` and `F-16`, an F-16 can get `F-1`. Choose the longest match? | Yes |
| 158 | With RX interference and the distance limit, the farther of two FM callers is heard instead of the nearer one. Turn that round? | Yes: the comment in the code says the strongest should win |
| 58 | DCS and flight panel tools on the same PC are sent fields that were meant to be hidden: position, name, PTT, seat and more. They were hidden up to 2.2.0.3. Hide them again? | No: tools made since 2.3.0.0 may use them, and they never leave the PC |
| 65 | "Disconnect" in External AWACS mode doesn't tell the server. Should it? | Yes |
| 136 | "Auto Connect" and "Auto Connect Prompt" do nothing. Make them work, or remove them? | Make them work: whoever switched them off expects that |
| 63 | Should `SERVER_IP` limit TCP as well as voice? | Not in this release: it could cut off servers that players reach at another address |
| 68 | The start tone of your own transmission ignores the volume curve, so it is louder than the end tone below full volume. Fix it? | Yes, if you notice it |

## B. Alone, without DCS

| | Do | Expect | # | OK |
|---|---|---|---|---|
| B1 | Start the client. Look at devices, profile, keys and favourites | All as in the installed client | | |
| B2 | Audio Preview, then connect. In the server window turn on "External AWACS Mode (EAM)" and set a blue password. Connect the mode in the client, tune a radio to 251 AM and play the test voice | The voice is clear, with start and end tones | 87 | |
| B3 | Hold push-to-talk on the keyboard, then on the joystick. Select radios and change frequencies with your keys. Press the overlay key | Everything reacts once per press, and the overlay opens and closes | 89, 116 | |
| B4 | Drag and click the volume while the test voice speaks | It follows at once | 111 | |
| B5 | Unplug the headset while the test voice speaks, then plug it in again | The default device takes over in about 1 s, and the headset again in about 2 s | 76 | |
| B6 | Assign a hat: hold it, click "Set", let go, then press it. Assign Insert. Then clear both | Letting go assigns nothing. Pressing does | 90, 94 | |
| B7 | Unplug the joystick while connected, use push-to-talk on the keyboard, plug it in and rescan | The keyboard goes on working, and so does the joystick afterwards | 91, 95 | |
| B8 | Move the overlay, "Reset Radio Overlay", open it again | It opens at its default place | 109 | |
| B9 | Disconnect, then connect. Then stop the server while connected | The icons show an error only in the second case | 72 | |
| B10 | Server window: click "Client Admin" twice. Mute and kick yourself | One list. Both work | 124 | |
| B11 | Close the client with the headset unplugged, start it, close it, plug the headset in and start it | The headset is chosen again | 79 | |

## C. Alone in DCS

Use one aircraft with radios controlled by the cockpit, such as the F/A-18C, F-16C or UH-1H, and one from FC3, whose radios are
controlled by the overlay.

| | Do | Expect | # | OK |
|---|---|---|---|---|
| C1 | Join a server with auto connect on | SRS connects by itself, and the DCS icon turns green | | |
| C2 | Hornet or Huey: turn the frequency, volume, selected radio and power in the cockpit | The overlay follows, as in 2.4.1.0 | | |
| C3 | Test voice on 251 AM, with a radio on 251 | You hear it. Muted or on another frequency you don't | | |
| C4 | Turn on guard on an AM radio. Play `-f 243 -m AM`, then `-f 243 -m FM` | Only AM is heard | 10 | |
| C5 | In an aircraft with MIDS voice, on channel 1: `-f 1 -m MIDS`. Never transmit on MIDS before | No start tone, and the MIDS end tone | 44 | |
| C6 | FC3: tune the radios in the overlay, disconnect and connect | The frequencies of the aircraft, not the lowest ones | 71 | |
| C7 | Two radios on 251 AM. Mute the first, select the second, play the test voice | You hear it on the second | 30 | |
| C8 | Realistic TX on ("IRL Radio Tx Behaviour" in the server window), transmit while the test voice speaks. If you have them, also on HAVEQUICK and MIDS | AM and MIDS go silent. HAVEQUICK goes on | 29 | |
| C9 | A-10C with no radio selected on the panel, realistic TX on, hold push-to-talk during the test voice | You hear it | 66 | |
| C10 | Automatic presets on, overlay open, change aircraft a few times | The preset list shows the channel | 103 | |
| C11 | Automatic profiles on, with a profile called `FA-18C_hornet`. Enter a Hornet | It is chosen | 120 | |
| C12 | IFF controlled by the overlay: press your key for "Transponder Power Toggle" | It turns on and off | 88 | |
| C13 | LotATC or VAICOM, if you use them | As before | | |
| C14 | Fly for ten minutes with cockpit sounds on | No clicks, and no sound that stops | 43, 81 | |

## D. With somebody else

They can use this build or 2.4.1.0. Do D1 with both if you can, because both have to work together.

| | Do | Expect | # | OK |
|---|---|---|---|---|
| D1 | Talk normally for a few minutes, with short and long calls | Clear, no missing starts or ends, and the end tone sounds right | 87 | |
| D2 | Talk with a fan or engine noise nearby | The voice sounds as in 2.4.1.0, and the hum fades | 82 | |
| D3 | The other person is on Wi-Fi and talks for a minute without letting go, perhaps during a download | Pauses sound natural. No tones in the middle of a sentence. No words are cut. If a hiccup delays the voice, the next transmission is on time again | 85, 86, 87 | |
| D4 | **Weak signals:** line of sight and distance limits on. Fly out to 80–100% of the range, then behind a ridge. Do it with both versions | The same loudness in both | 42 | |
| D5 | Both talk at once on one frequency, then one on two radios together | As in 2.4.1.0 | | |
| D6 | The other person pulls the network cable | They leave the list after about 45 s, and can come back | 2, 34 | |
| D7 | Encryption with the same key, then different keys | Clear, then noise | | |
| D8 | Somebody joins through a VPN or a mobile network | They are heard. If not, `ALLOW_VOICE_FROM_OTHER_IPS=true` in `server.cfg` helps | 32 | |

## E. Only if there is time

| | Do | Expect | # | OK |
|---|---|---|---|---|
| E1 | Start the server with a copy of your real `server.cfg` | The same rules, and a `.pre-2.5.bak` after the first change | | |
| E2 | A router with UPnP | The ports open, and close when the server stops | 54 | |
| E3 | `ServerCommandLine-Linux` on a Linux machine | It has never been run | | |
| E4 | The DIS Gateway with real traffic | As before | | |
| E5 | Google or Azure speech in External Audio | As before | | |
| E6 | An Xbox controller | Buttons can be assigned and used | 90 | |
| E7 | Windows set to German | The map link and lobby frequencies work | 38, 105 | |

**Not in this plan:** the DCS voice gateway, dark mode, JF-17 data link, `lua-srs.dll`, the radio export from GameGUI and the new key bindings in DCS. They came
from other branches and need their own check. The rows of the checklist marked "Tests" need nothing by hand.

**Recording (#155), alone, 2 min.** Turn on recording in the settings, connect, talk on a radio, and close the window while
connected. The file in `Recordings` must play to the end, and `SR-ClientRadio.exe` must be gone from the Task Manager. Then disconnect in the middle of a
word instead (#164): the word must be in the recording.
