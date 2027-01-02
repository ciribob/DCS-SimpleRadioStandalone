# Live test plan

One session in DCS that covers as much as possible of [changes-since-2.5.0.0.md](changes-since-2.5.0.0.md). That file stays the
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

The test build is in `install-build-2`. It isn't in git. It was made on 30 December 2026 from commit `ecf4bce9`, with
`publish.ps1 -NoSign -NoRedist -VersionPrefix 2.5.0.1`. It is what a release would have, without the Avalonia client and the DCS gateway. It has the new sound of
[pull request 1062](pull-request-1062.md) and gcask's changes up to 30 December. The packaged programs were tried without DCS: a call, reconnecting, the server window and the settings page.
The one before it (`af02e746`) had the sound of 2.5.0.0, except for [these differences](sound-compared-with-2.5.0.0.md), and ran beside that client, see [side-by-side.md](side-by-side.md). An earlier build was in DCS
on 27 December: the bugs [agreed for the beta](decisions-before-beta.md) in the overlay, auto connect and External AWACS mode are gone, and hearing, guard and push-to-talk work. The rest of part C was tried
with the build before it, from `f193df7a`.

`install-build` has an older build, from `4aac2f48`. It lacks the two structure rounds and those fixes, such as recordings (#164)
and reconnecting in flight (#166), so don't use it for this test. `publish.ps1` **deletes `install-build`** when it runs.

1. Close every other SRS client **and** server: the installed ones and those from `install-build`. They all use the same ports.
   This build shows 2.5.0.1, like the release of 29 December, so check which one is running by its folder.
2. Start `install-build-2\Server\SRS-Server.exe`. It makes a new `server.cfg` with the default settings.
3. Start `install-build-2\Client\SR-ClientRadio.exe` from its own folder. It has a copy of the settings and the default profile of
   the installed client, whose own files are not touched.
4. In DCS, the scripts of 2.5.0.1 work with this build, except the overlay **inside DCS**: it doesn't show who talks or that you transmit. For that, keep a
   copy of `DCS-SRS-OverlayGameGUI.lua` in `Saved Games\DCS\Mods\Services\DCS-SRS\Scripts`, and put the one from `Scripts\DCS-SRS\Scripts` of this build there while DCS
   is closed. Put the old one back afterwards, or the installed client has the same problem. The radios of the UH-60L 3.0 need `UH60L.lua` as well.
   To test #185 and #186 (DCS starting SRS): copy `Scripts\DCS-SRS\bin\lua-srs.dll` over the one in `Saved Games\DCS\Mods\Services\DCS-SRS\bin`.
   This build's `Installer.exe` replaces the installed SRS **programs** as well, and the scripts in every DCS profile, so leave it until last: see the [installer test plan](installer-test-plan.md).

To go back: close both and start the installed ones. After using the new installer, install 2.5.0.0 again.

**A voice to listen to**, instead of a second person. In PowerShell, in `install-build-2\ExternalAudio`:

```powershell
.\DCS-SR-ExternalAudio.exe -t "Radio check, one two three four five six seven eight nine ten" -f 251 -m AM -c 2 -n Tester
```

Change `-f` and `-m` for other radios: `-f 243 -m FM` for guard, `-f 1030.1 -m MIDS` for data link channel 1 (0.1 MHz more for each channel). `-c` is the side: 1 red, 2 blue.

**If something is wrong,** note the time and what you expected, and try the same in 2.5.0.0. Keep `clientlog.txt` and
`serverlog.txt` from the folders of the programs.

**Again in DCS on 24 December with `2d8ee8f0`, and with the build before this one (`c2a65b7c`)**: auto connect, cockpit radios, AM guard, MIDS and the position in the Hornet, reconnecting after losing the server, hearing in the Huey and A-10C II, tuning in the overlay of the F-15C, and an automatic profile for the A-10C II. Also push-to-talk in the Hornet: one start and one end tone, and the server got it on 264 AM and on MIDS. With realistic TX, an AM call goes silent while talking and comes back, and a MIDS call stays audible (#169, as in 2.5.0.0).

**Tried by script on 24 December with the build before it (`772ade5a`):** in DCS the Hornet, Huey, F-15C and A-10C II (auto connect, overlay, hearing,
guard, MIDS, talking with realistic TX). Without DCS, External AWACS, the test voice and own tones, with 2.5.0.0 as the server
and as the client: no difference. Both compiled DIS Gateways work with its server.

## A. Decisions

Everything that could be decided by reading was decided on 23 December 2026. The rows in
[changes-since-2.5.0.0.md](changes-since-2.5.0.0.md) and the bugs in [known-bugs.md](known-bugs.md) say how.

These are left, and need listening or trying first. Write yes or no:

| # | Now | 2.5.0.0 | Where | Yes / no |
|---|---|---|---|---|
| 111 | Overlay volumes change while dragging, and by clicking | When the handle is let go | B4 | |
| 44 | MIDS calls: no start tone, and the MIDS end tone | Normal radio tones | C5 | |
| 82 | A constant hum fades in 2 s | 3 s | D2 | |

## B. Alone, without DCS

**Tried by a script on 24 December 2026** (build of `32ce110d`, two clients on one PC, sound through a virtual cable). Rows with
"Script" in the last column passed. It measured whether there was sound and how loud, not whether it sounds right. Auto connect was
tested with the message that DCS would send. Both recording checks at the end of this plan passed too.

| | Do | Expect | # | OK |
|---|---|---|---|---|
| B1 | Start the client. Look at devices, profile, keys and favourites | All as in the installed client | | |
| B2 | Audio Preview, then connect. In the server window turn on "External AWACS Mode (EAM)" and set a blue password. Connect the mode in the client, tune a radio to 251 AM and play the test voice | The voice is clear, with start and end tones | | Script |
| B3 | Hold push-to-talk on the keyboard, then on the joystick. Select radios and change frequencies with your keys. Press the overlay key | Everything reacts once per press, and the overlay opens and closes | 89, 116 | Script: keyboard. Joystick to do |
| B4 | Drag and click the volume while the test voice speaks | It follows at once | 111 | Script: drag |
| B5 | Unplug the headset while the test voice speaks, then plug it in again. Do it once more while you hold the PTT | The default speakers take over in about 1 s, the headset again in about 2 s. No other microphone is live meanwhile, and the radio stops showing as sending | 76 | |
| B6 | Assign a hat: hold it, click "Set", let go, then press it. Assign Insert. Then clear both | Letting go assigns nothing. Pressing does | 90, 94 | Script: Insert. Hat to do |
| B7 | Unplug the joystick while connected, use push-to-talk on the keyboard, plug it in and rescan | The keyboard goes on working, and so does the joystick afterwards | 91, 95 | |
| B8 | Move the overlay, "Reset Radio Overlay", open it again | It opens at its default place | 109 | Script |
| B9 | Disconnect, then connect. Then stop the server while connected | The icons show an error only in the second case | 72 | Script |
| B10 | Server window: click "Client Admin" twice. Mute and kick yourself | One list. Both work | 124 | Script |
| B11 | Close the client with the headset unplugged, start it, close it, plug the headset in and start it | The headset is chosen again | 79 | |

## C. Alone in DCS

**Tried by a script on 25 December 2026** with the packaged WPF client of `f193df7a` in DCS 2.9.34, on a private server: C1 to C5, C8, tuning in the
F-15C and reconnecting, in the Hornet, Huey, F-15C and A-10C II. The rest was last tried on 24 December, with the radio export from GameGUI. Rows with
"Script" in the last column passed. MIDS is heard while transmitting, as in 2.5.0.0; whether it should be is to be discussed (#169). Not tried: C13 and C14.

Use one aircraft with radios controlled by the cockpit, such as the F/A-18C, F-16C or UH-1H, and one from FC3, whose radios are
controlled by the overlay.

| | Do | Expect | # | OK |
|---|---|---|---|---|
| C1 | Join a server with auto connect on | SRS connects by itself, and the DCS icon turns green | | Script: Hornet, own server, message with the address. Icon not looked at |
| C1a | Settings: turn "Auto Connect Prompt" on, join a DCS server and answer. Then turn "Auto Connect" off and join again | SRS asks before connecting, then does nothing. Turn both back afterwards | 136 | Script, without DCS |
| C2 | Hornet or Huey: turn the frequency, volume, selected radio and power in the cockpit | The overlay follows, as in 2.5.0.0 | | Script: Hornet, Huey. Selected radio to do |
| C3 | Test voice on 251 AM, with a radio on 251 | You hear it. Muted or on another frequency you don't | | Script |
| C4 | Turn on guard on an AM radio. Play `-f 243 -m AM`, then `-f 243 -m FM` | Only AM is heard. A radio on HAVEQUICK hears AM on guard too, and no FM | 10 | Script: Hornet, Huey, and the A-10C II's UHF radio on HAVEQUICK |
| C5 | In an aircraft with MIDS voice, on channel 1: `-f 1030.1 -m MIDS`. Never transmit on MIDS before | No start tone, and the MIDS end tone | 44 | Script: heard. The tones are yours to judge |
| C6 | FC3: tune the radios in the overlay, disconnect and connect | The frequencies of the aircraft, not the lowest ones | 71 | Script: F-15C |
| C7 | Two radios on 251 AM. Mute the first, select the second, play the test voice | You hear it on the second | 30 | Script: F-15C |
| C8 | Realistic TX on ("IRL Radio Tx Behaviour" in the server window), transmit while the test voice speaks. If you have them, also on HAVEQUICK and MIDS | AM and HAVEQUICK go silent. MIDS goes on | 29, 169 | Script: AM, MIDS. HAVEQUICK to do |
| C9 | A-10C with no radio selected on the panel, realistic TX on, hold push-to-talk during the test voice | You hear it | 66 | Script: A-10C II |
| C10 | Automatic presets on, overlay open, change aircraft a few times | The preset list shows the channel | 103 | Script: F-15C |
| C11 | Automatic profiles on, with a profile called `FA-18C_hornet`. Enter a Hornet | It is chosen | 120 | Script |
| C12 | IFF controlled by the overlay: press your key for "Transponder Power Toggle" | It turns on and off | 88 | Script: F-15C |
| C13 | LotATC or VAICOM, if you use them | As before | | |
| C14 | Fly for ten minutes with cockpit sounds on | No clicks, and no sound that stops | 43, 81 | |

## D. With somebody else

They can use this build or 2.5.0.0. Do D1 with both if you can, because both have to work together.

| | Do | Expect | # | OK |
|---|---|---|---|---|
| D1 | Talk normally for a few minutes, with short and long calls | Clear, no missing starts or ends, and the end tone sounds right | | |
| D2 | Talk with a fan or engine noise nearby | The voice sounds as in 2.5.0.0, and the hum fades | 82 | |
| D3 | The other person is on Wi-Fi and talks for a minute without letting go, perhaps during a download. Do it with both versions | As in 2.5.0.0: it can cut words and play tones in the middle of a sentence, but not more often. If a hiccup delays the voice, the next transmission is on time again | 85, 86, 87 | |
| D9 | Hot mic without voice activation in a Huey or Apache, for half an hour | The voice is as late at the end as at the start | 188 | |
| D4 | **Weak signals:** line of sight and distance limits on. Fly out until you lose each other, then behind a ridge, and behind a mountain. Do it with master too | As on master: the voice stays about as loud and noise covers it. A ridge adds noise, a mountain or the horizon ends it. Within a few seconds after coming out again, it is back | 42 | |
| D10 | **Cockpits:** listen to somebody in a Hornet, an F-16, an Apache (both seats), a Spitfire and an aircraft without a model of its own, engine on, canopy open and closed | Each has its own microphone. The cockpit follows how loud they talk, and is never louder than the voice | | |
| D5 | Both talk at once on one frequency, then one on two radios together | As in 2.5.0.0 | | |
| D6 | The other person pulls the network cable | They leave the list after about 45 s, and can come back | 2, 34 | |
| D7 | Encryption with the same key, then different keys | Clear, then noise | | |
| D8 | Somebody joins through a VPN or a mobile network | They are heard. If not, `ALLOW_VOICE_FROM_OTHER_IPS=true` in `server.cfg` helps | 32 | |

## E. Only if there is time

| | Do | Expect | # | OK |
|---|---|---|---|---|
| E1 | Start the server with a copy of your real `server.cfg` | The same rules, and a `.old-format.bak` after the first change | | |
| E2 | A router with UPnP | The ports open, and close when the server stops | 54 | |
| E3 | `ServerCommandLine-Linux` on a Linux machine | The released package has never been run. A build of the same code ran in an Ubuntu 22.04 container | | |
| E4 | The DIS Gateway with real traffic | As before | | |
| E5 | Google or Azure speech in External Audio | As before | | |
| E6 | An Xbox controller | Buttons can be assigned and used | 90 | |
| E7 | Windows set to German | The map link and lobby frequencies work | 38, 105 | |

**Not in this plan:** dark mode, JF-17 data link, `lua-srs.dll`, the radio export from GameGUI and the new key bindings in DCS. They came
from other branches and need their own check. The rows of the checklist marked "Tests" need nothing by hand.

**Recording (#155), alone, 2 min.** Turn on recording in the settings, connect, talk on a radio, and close the window while
connected. The file in `Recordings` must play to the end, and `SR-ClientRadio.exe` must be gone from the Task Manager. Then disconnect in the middle of a
word instead (#164): the word must be in the recording.
