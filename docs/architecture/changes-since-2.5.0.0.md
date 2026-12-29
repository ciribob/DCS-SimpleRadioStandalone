# What behaves differently from 2.5.0.0

Every change that users, server owners or other programs can notice on `modernisation/phase1-tests`, compared with release
2.5.0.0 (`f93bcef6`). It is the checklist for comparing both versions before a release, and raw material for its notes. The review of [25 December 2026](review-2026-12-25.md) added what was missing.

[live-test-plan.md](live-test-plan.md) puts the rows that need a person in a sensible order.

**Anything not listed here must behave the same. If it doesn't, that's a bug.** A commit that changes behaviour adds its row here.

- **#** refers to [known-bugs.md](known-bugs.md).
- **Kind:** *Agreed*: decided by Ciaran. *Fix*: 2.5.0.0 clearly did something wrong. *Review*: a choice made during the rewrite
  that people may be used to having otherwise; needs a yes or no.
- **Checked:** fill in when both versions have been compared by hand. Automated tests don't count here.

The list was made against 2.4.1.0 and moved to 2.5.0.0 on 24 December 2026. Between those two releases the C# code changed only in
the update check, dark mode, the WebSocket listener and how JSON is read; the rows about those were compared again. Rows about
the rest hold for both. What 2.5.0.0 itself brought (radio export from GameGUI, overlay keys, F-104G, dark mode) isn't listed.

## Kept as in 2.5.0.0 on purpose

| What | # | How to compare |
|---|---|---|
| **Loudness of weak signals.** 2.5.0.0 applies range and terrain losses twice by accident, so the voice drops off much faster than the code meant: at 90% of the range it is at 1% (-40 dB), not 10% (-20 dB). The rewrite fixed that for a while, which made weak signals louder; it now has the same curve as 2.5.0.0, written down as `VoiceMath.VolumeAfterLoss`. `WeakSignalsAreAsLoudAsIn2410` compares it with the released code | 42 | Fly out to 80–100% of the range, and behind a ridge, with both versions. To change the drop-off, change that one function |
| **Lost packets.** The next packet plays at once, which can cut words and play the end and start tones in the middle of a sentence. To be improved after the release, see [sound-compared-with-2.5.0.0.md](sound-compared-with-2.5.0.0.md) | 85, 86, 87 | Listen to somebody on bad Wi-Fi with both versions |
| Fields meant to be left out of the messages to DCS are still sent | 58 | Decided: tools may use them by now |
| `SERVER_IP` limits voice only, not TCP | 63 | Decided: not in this release |
| The first automatic profile that fits an aircraft wins, not the longest: with `F-1` before `F-16`, an F-16 gets `F-1` | 121 | Decided |

## Compatibility

- The network protocol is unchanged. Older clients can use a new server and the other way round.
- Compiled DIS Gateway builds 1.0.0.0 and 1.1.0.0 were run against the new server and work. (For 1.0.0.0, only DIS to SRS could be
  checked.) Its source needs changes to compile against this branch.
- Existing `server.cfg`, `global.cfg` and profile files are read as they are. The first time a file from an older version is
  changed, the original is kept next to it as `.old-format.bak`. Older versions can read the new files, except for the few values
  they never handled (#17, #18).

## The sound: pull request 1062

Since 28 December 2026 the sound is that of gcask's rework. **[pull-request-1062.md](pull-request-1062.md) lists what is different, and comes before
the rows about sound below.** Settings that are gone: noise suppression for received voices, sensitivity of voice detection, MP3 quality, HF Noise Gain.
Voice for radios that are switched off is no longer passed on by the server.

## What players hear

| 2.5.0.0 | Now | # | Kind | How to check | Checked |
|---|---|---|---|---|---|
| Audio settings apply after 3 to 5 s | At once | 15 | Fix | Change an effect while someone talks | |
| Incoming MIDS calls start and end with normal radio tones, unless the player last transmitted on MIDS | No start tone and the MIDS end tone, as before August 2025 | 44 | Agreed | Receive a MIDS call without having transmitted | |
| Guard hears any modulation, even while its radio is blocked | Only the modulation of its radio, and nothing while blocked. A HAVEQUICK radio hears AM there, but not FM. The server applies this too, so 2.5.0.0 clients notice it on a new server | 10 | Agreed | FM on 243 to an AM radio with guard. AM on 243 to an A-10C in HAVEQUICK with the knob on BOTH | |
| Realistic TX: a HAVEQUICK radio stops receiving while transmitting, but not in a simultaneous transmission | It hears one other caller, as in the conference mode of HAVEQUICK. With realistic RX interference on, more than two at once (you included) are garbled; in 2.5.0.0 they never are. MIDS is heard as before; whether it should go silent is **to be discussed** (#169) | 29, 169 | Agreed | Transmit on each with realistic TX on, also with simultaneous transmission | |
| Realistic TX: with no radio selected in the cockpit, holding PTT silences every incoming call | Calls are heard | 66 | Fix | A-10C with the radio panel off, realistic TX on, hold PTT while someone talks | |
| Your radio retransmits people you muted | It doesn't | | Agreed | Mute somebody and let them talk on a radio that you retransmit | |
| Someone who talks right after joining may not be heard until the client knows them | They are heard, on servers without line of sight and distance limits | 69 | Fix | Hard to time by hand: covered by a test | |
| Reconnecting in the same aircraft sets radios that are tuned in the overlay to their lowest frequency. The same after DCS hangs for more than 10 seconds | They get the frequencies of the aircraft | 71 | Fix | Sit in an FC3 aircraft, disconnect and connect again | |
| After disconnecting, the icon could show a failed connection | Only after a connection failed or was lost | 72 | Fix | Disconnect and look at the server and VOIP icons. Then stop the server while connected | |
| Without a working microphone, Audio Preview and connecting showed slightly different messages | The same message | | Fix | Block the microphone in the privacy settings of Windows, then try both | |
| A sound device that can't be used closes SRS, when connecting or in Audio Preview | SRS disconnects and says which device and why | 205 | Agreed | Give another program sole use of the headset, then connect |
| Unplugging a headset while connected silenced it until reconnecting | The default speakers of Windows take over within about a second, and the headset again within about 2 seconds after plugging it in. The microphone, chosen or the default, stays silent until it is back, so no other one is live The mic output never moves to another device | 76 | Fix | Choose the headset in SRS, connect, pull the plug, talk and listen, and plug it in again | |
| Voice reached others 50 ms later than necessary | 30 ms earlier with noise suppression on, which is the default. 50 ms earlier if both sides have it off, and the incoming volume control too | 82 | Fix | Talk to someone next to you, or compare with 2.5.0.0 | |
| Noise suppression needed about 3 seconds to remove a constant hum or tone | About 2 seconds. Voices sound the same: at most 0.4 dB off the original instead of 0.8 | 82 | Agreed | Talk with a fan or engine noise in the background, also for long without a pause | |
| Packets that wait to be sent can go out newest first | In order | | Fix | Tests only |
| With realistic RX interference and the distance limit, the farther of two FM callers on a frequency was heard | The nearer one is. A station without a position, such as External Audio without coordinates, counts as the nearest | 158 | Agreed | Two people at different distances call on FM at the same time | |
| "Transponder Power" did nothing when pressed | It turns the transponder on and off | 88 | Fix | Assign it, connect, press it in an aircraft with IFF controlled by the overlay | |
| Two control keys held together repeated all the time. A held overlay key made the overlay flicker | Each acts once when it is pressed. Two pressed at the same moment both act | 89 | Fix | Hold two frequency keys, then the overlay key | |
| Letting go of a hat, mouse or Xbox button could assign it. A hat could end up bound to its centre | Only pressing assigns. **A binding to the centre of a hat no longer does anything**, and has to be assigned again | 90 | Fix | Hold a hat, click "Set", let go: nothing. Press it: assigned | |
| Clicking "Set" on a second control while the first one waits gave both the same button | The first one stops waiting | 90 | Fix | Click "Set" on two controls, press a button | |
| Up, Down, F13, Home and about 40 other keys had a wrong name or a number. Insert, Delete and some others could not be assigned | The right names, and they can be assigned. Bindings in profiles stay as they are | 93, 94 | Fix | Open the controls with an old profile, then assign Insert | |
| Unplugging a joystick stopped every key until the message was closed. Rescanning while connected could end the client | The other devices go on working | 91, 95 | Fix | Unplug a joystick while connected and use push-to-talk on the keyboard, then plug it in and rescan | |
| Received voices could click on some sound devices | They don't | 81 | Fix | Listen on a device set to 44.1 kHz | |
| Two radios on one frequency: always the lowest numbered, even if muted | The selected one, then an audible one, then the lowest numbered | 30 | Agreed | Mute radio 1, select radio 2, same frequency | |
| HF and VHF sent together: VHF is heard through terrain | Terrain counts for VHF | 28 | Fix | Simultaneous HF and VHF behind a ridge | |
| Exactly on the equator or Greenwich meridian: no terrain or range loss | As everywhere else | 6 | Fix | Tests only | |
| Up to 15 s without audio after joining | Audio from the start | 16 | Fix | Join a busy frequency several times | |
| Lobby frequencies don't work across sides on Windows with a decimal comma | They do | 38 | Fix | German or French region settings | |
| A cockpit sound can click where it repeats | It doesn't | 43 | Fix | Ambient cockpit sounds on, listen for a minute | |

## The client

| 2.5.0.0 | Now | # | Kind | How to check | Checked |
|---|---|---|---|---|---|
| If GitHub refuses the update check (60 an hour for each internet address), neither window opens until it allows it again: 11 minutes when tried | The window opens at once, and the check gives up after a minute | 77, 133 | Fix | Start the client more than 60 times within an hour | Script |
| "Require admin" restarts SRS in its own folder, so settings elsewhere aren't found, and a `-cfg=` that ends in `\` breaks it. The first client opens its window meanwhile | The same folder and arguments, and nothing is opened before | 207 | Fix | Turn it on in a client with `-cfg=`, start it without administrator rights |
| Changing the slot while "switch server?" is open brings the question again for each change | It is asked once | 172 | Fix | On a server, join a DCS server with another SRS server, change slot before answering | |
| A server that sends no version is left without a word | A message, like for one that is too old | 174 | Fix | Tests | |
| Changing the PC's clock upsets DCS and LotATC status, PTT delays and receive lights | No effect | 1 | Fix | Change the clock by an hour while connected | |
| A server's MIDS preset for channel 126 never reaches clients | It does | 146 | Fix | A server preset file `MIDS.txt` with `Last\|126` | |
| Channel down from beyond the last preset does nothing | Goes to the last preset | 55 | Fix | Shorten a preset file, then channel down | |
| "Create" in the overlay makes a preset file that can't be saved in Notepad for a while | It can be saved at once | 104 | Fix | A radio without presets, "Create", open it, add a line and save | |
| The preset list in the overlay is sometimes blank although a channel was chosen automatically | It shows the channel | 103 | Fix | Automatic presets on, overlay open, change aircraft a few times | |
| Favourites with a comma in the name are lost after a restart, and passwords are cut at the comma | They are kept | 100 | Fix | Add "A, B" as a favourite, restart | |
| On a server that is too old, the client disconnects without a word | A message shows both versions | 102 | Fix | Connect to a server older than the minimum version | |
| The map link is wrong on computers with a decimal comma | It opens at the position | 105 | Fix | Windows set to German, click the position in the main window | |
| `-host=` can end the connection DCS auto connect has just made | It leaves it alone | 106 | Fix | Start with `-host=` while DCS is on a server with SRS | |
| The window freezes while a server name is looked up | It doesn't, and "Connect" is greyed out meanwhile | 107 | Fix | Connect to a name that doesn't exist | |
| "Connect" can be pressed while changing to the server DCS is on, which ends in a disconnect | It is greyed out until the change is made | 108 | Fix | Auto connect to another server | |
| "Reset radio overlay" does nothing while the overlay is open | It closes the overlay, which opens at the default place and size next time | 109 | Fix | Move the overlay, reset it, open it again | |
| In the AWACS overlay the lights of other radios freeze while transmitting | They keep up | 110 | Fix | Hold PTT and select another radio | |
| Volumes in the overlays change when the handle is let go. A click beside it does nothing | They change at once, also by clicking or with the arrow keys | 111 | Agreed | Drag and click the volume while someone talks | |
| Clicking in a frequency of the AWACS overlay and out again drops the preset channel | Only a change tunes the radio | 112 | Fix | Choose a preset, click in the frequency, press Enter | |
| Typing in the AWACS overlay is disturbed on receive-only radios and data links that are off. Details of satellite radios keep growing | They are left alone | 113 | Fix | Type a data link channel while it shows OFF | |
| A call that comes in while typing a frequency in the AWACS overlay ends the typing, and the radio tunes to what was typed so far (when the server shows who is talking) | The name of who is talking waits until typing is done | 137 | Fix | Type slowly while somebody talks on that radio | |
| The M2 light stays on without a transponder, and the channel tab stays open without a radio | They go away | 114, 115 | Fix | Leave the aircraft with the channel tab open | |
| The list of keys doesn't follow a change of profile | It does | 117 | Fix | Change the profile with the controls tab open | |
| An overlay sometimes leaves a radio on encryption key 0 | It always gets key 1 | 118 | Fix | Tests | |
| With automatic profiles, one named exactly like the aircraft isn't chosen if its name has a `_`, such as `FA-18C_hornet` | It is chosen, unless there is one for the seat | 120 | Fix | Turn on automatic profiles, name one `FA-18C_hornet`, enter a Hornet | |
| A profile name without Latin letters or digits is chosen for every aircraft | Only for an aircraft of that name | 119 | Fix | Tests | |
| A sound device that isn't plugged in when the client starts is replaced by the default, for good | The default is used, but the choice stays saved. With the device plugged in at the next start it is used again | 79 | Fix | Choose a headset, close, unplug it, start and close, plug it in, start | |
| A saved sound device that isn't plugged in shows as "Default" | It says that the saved device isn't connected | 197 | Fix | Unplug the saved headset and start |
| "Yes" to an update does nothing if `SRS-AutoUpdater.exe` is missing | A message, then the download page | 122 | Fix | Tests | |
| The command line server has no options for line of sight and distance | `--lineOfSight` and `--distanceLimit` | | Agreed | `--lineOfSight=true`, then look into `server.cfg` | Tried |
| An error in an unattended update waits for somebody to close a message, and `-wait` from the SRS folder leaves the installation without a server | It ends with exit code 1, and `-wait` works | 256 | Not discussed yet: a clear fault | With the first beta | |
| `SRS-AutoUpdater.exe -server` closes every server on the computer before it looks for an update, and leaves them off. With `-restart` one starts without its settings and passwords | The installer closes only the servers of its folder, once the download is ready, and starts the same ones again with the same options. One whose settings it can't find stays off | 242, 243 | Agreed | Tried with three servers. The whole update needs a release first | |
| A running SRS server breaks the update of its folder, after the old programs were deleted | The installer closes it first. Servers in other folders keep running | 215 | Fix | Tried | |
| The presets folder label is empty for a whole drive | It shows the drive | 123 | Fix | Choose `D:\` | |
| Server window: every click on "Client Admin" opens another list | It brings the open list to the front | 124 | Fix | Click it twice | |
| Server window: what is typed just before closing is lost | It is saved | 125 | Fix | Type an EAM password, close at once, start again | |
| The client list jumps back to the top every 3 seconds | Only when somebody joins, leaves, or moves in the list after a new name or side | | Fix | Scroll down in a long list | |
| Expansion radios that only the aircraft's own profile allows start on their lowest frequency | They start as the aircraft has them | 209 | Fix | Automatic profiles, with "disable expansion radios" in the default one only |
| Radios stay encrypted when the server forbids it, and can't be switched off | Encryption ends and the key is cleared | 59 | Fix | Turn off encryption on the server while it is on | |
| The TX end effect switch changes the RX end effect | It changes the TX one. Whoever turned it off in 2.5.0.0 sees TX end on and RX end off after updating; the sound is the same | 40 | Fix | Toggle it, look at the profile file | |
| The settings window keeps some values of the previous profile | Shows all of the new one's | 41 | Fix | Switch between two different profiles | |
| With betas allowed, an old beta is offered over a newer release | The newest is offered | 45 | Fix | Tests only | |
| Emptying the intercom number in the AWACS overlay probably crashes the client | It is ignored | 145 | Fix | AWACS overlay, External AWACS mode: select the intercom number and press Delete | |
| The buttons for 0.001 MHz in the AWACS overlay say 0.01 MHz | They say 0.001 MHz | | Fix | Point at them | |
| Changing the profile always reads the preset files again and clears the chosen preset in the list | Only if "server presets" is different in the two profiles. "Reload" still does it | | Agreed | Change the profile with a preset chosen | |
| "Auto Connect" and "Auto Connect Prompt" do nothing | With the first off, SRS ignores the server that DCS reports. The second asks before connecting. Nothing changes with the default settings. **For the release notes:** whoever turned Auto Connect off without effect is no longer connected after updating | 136 | Agreed | Join a server with each of them changed | |
| If the presets folder is gone, or a preset file can't be read, radios that are tuned in the overlay stop every update from DCS | The radios work, without presets. The log says why | 134 | Fix | Choose a presets folder, rename it, and connect in an aircraft with such a radio | |
| The last half second before leaving isn't in a recording | It is | 164 | Fix | Record, talk, and disconnect in the middle of a word | |
| Without a `Recordings` folder that can be written to, connecting fails with a message about sound output | Connecting works, and the log says that nothing is recorded | 164 | Fix | Recording on, make a file called `Recordings` instead of the folder | |
| `-cfg=` with a folder that doesn't exist probably stops SRS from starting (read in the code, not tried) | It starts with default settings and can't save changes. The log says so | | Agreed | A shortcut with a typing error in the folder | |
| In the F-5E, F-100D and F-104C, talking with the transponder's IDENT switch on MIC doesn't send IDENT | It does. In the F-104C only with an SRS key | 250 | Agreed | Switch on MIC, talk, look at the transponder light in the overlay | DCS: F-5E, F-100D |
| In the C-101, talking with the transponder's IDENT switch on MIC doesn't send IDENT | It does, on radio 1 (UHF, in the CC the V/TVU-740) and with an SRS key. The switch is on MIC from the start, so with the transponder on, **every call on that radio sends IDENT** until the pilot moves it to OUT. The transponder is on when starting on the runway, and off after a cold start | 266 | Agreed | Switch on MIC, talk on UHF, look at the transponder light in the overlay | DCS: both versions |
| Others hear no cockpit when somebody talks from an F-100D or La-7 | They hear that aircraft's cockpit, louder with the canopy open | 251 | Agreed | Let somebody talk from one | DCS: what the scripts send |
| DCS crashes some time after "Auto Launch SRS" couldn't start SRS, for example if its folder was moved | It carries on, and `dcs.log` says why SRS didn't start | 265 | Fix | Rename the SRS folder and join a server with auto connect | Test |
| A script of someone else that calls `start_srs` without a text gets a Lua error; one that uses the global `srs` for something else stops the SRS module from loading | `start_srs` returns `false` and the reason, and the module loads | 271 | Fix | Only for authors of scripts | DCS: master's version |
| A custom script that names a radio model with a capital letter gets the sound of an ARC-210 | It gets the model it names | 268 | Agreed | `model = "ARC164"` with `RadioModelsCustom\arc164.json` | Test |
| **Is Default** in the favourites does nothing: SRS starts with the address used last | SRS starts with that favourite selected, and its address and password filled in. **The first favourite somebody adds is marked automatically, so they get it at every start.** Without a mark, the address used last | 248 | Agreed | Mark a favourite, use another server, restart | |
| Several dialogs and labels are only in English, and the Chinese names of the channel keys are swapped | Everything is in Chinese too | 217 | Agreed | Start with `-lang:zh` | |
| A favourites file that can't be read shows the whole error | A short message with a title and icon | | Internal | Put a folder called `FavouriteServers.csv` in its place | |

| A profile can be called `CON` or the like, which Windows reserves for itself | It gets " 1" added | 26 | Fix | Add a profile called `CON` |
| A renamed profile can move in the list | It keeps its place | | Internal | Rename one of several |
| With each change of aircraft the overlay shrinks to three radios and grows again, and a minimised one comes back | Only when the number of radios changes | | Fix | Change between two aircraft with five radios |
| The radio overlay gets wider or narrower when the number of radios changes, and grows by a pixel each time it is opened with five | It stays as wide, and only gets higher or lower | 183, 211 | Agreed | Change between an aircraft with three and one with five radios, also with the overlay closed in between | Script, in DCS |
| After choosing a favourite while connected, SRS asks to switch to the server it is already on, or reconnects. The same if only one of two addresses has `:5002` | It knows which server it is on | 206 | Agreed | Connect, choose another favourite, and wait for DCS to report its server | Script, in DCS |
| An error while copying a profile closes SRS | A message, and nothing changes | 212 | Agreed | Automated | |
| A tone file without sound hangs the sound, and then the window | That tone is off | 214 | Agreed | Put an empty `.wav` in `AudioEffects` | |
| Wrong text in the mode 3 box empties mode 1 for a moment | It doesn't | | Fix | Type letters in mode 3 |
| DCS and LotATC icons follow within a second | Within 0.1 s | | Internal | |
| Radios are taken from DCS as soon as the connection is there, even if the server's first answer can't be read | After the first answer, because it says which radios are allowed | | Internal | Only with a faulty server | |
| **?** in the overlay says a hot mic is "Disabled in SRS" with some settings, although it stays open, and describes nine aircraft wrongly | It says what is true. How the aircraft work hasn't changed | 245, 246 | Agreed | Open **?** in a Huey with ALWAYS allow SRS Hotkeys on | |

### External AWACS mode

| 2.5.0.0 | Now | # | Kind | How to check | Checked |
|---|---|---|---|---|---|
| "Disconnect" doesn't tell the server, which keeps the player on that side until the next message from DCS or a reconnect | The side is given up at once | 65 | Agreed | Leave the mode without DCS running, look at the client list | |
| A spectator on a DCS server loses the side and name of the mode every 5 seconds. While DCS exports radios, the button can't end the mode | The mode keeps its side and name, and the button ends it | 208 | Agreed | Join a DCS server as spectator, start the mode, and look at the client list for a minute | Script, in DCS |
| A channel without a preset in the radio file stops all updates | It is ignored | 56 | Fix | Channel 0 in `awacs-radios-custom.json`, automatic presets off | |
| The radio file is read once, until SRS restarts | Read at every connection | 57 | Fix | Edit it, disconnect and connect the mode | |
| A presets folder without `awacs-radios.json` gives eleven "No Radio" | The radios that come with SRS are used | | Fix | Choose an empty presets folder, start the mode |
| A wrong password does nothing | A message says that the server didn't accept it | 217 | Agreed | Connect the mode with a wrong password | |
| After "Stop", instructor mode still names the aircraft, and opening the list starts it again | The choice is cleared | 258 | Agreed | Join an intercom, press Stop, open and close the list | |
| When the mode ends during instructor mode, the old radio is put back | It is forgotten, as there are no radios any more | 101 | Fix | Disconnect while in instructor mode |
| Reconnecting quickly can switch the player between both sides | It can't | 60 | Fix | Disconnect and connect the mode at once, with the other side's password | |

### Settings files and profiles

| 2.5.0.0 | Now | # | Kind | How to check | Checked |
|---|---|---|---|---|---|
| Names, passwords and device names lose quotes, and `{x}` causes errors | Kept exactly | 17, 18, 19 | Fix | Use `{x}` and `"x"` as name and password, restart | |
| A bad value counts as false or 0; an unreadable line resets the whole file | A bad value gets its default; other lines are kept | | Fix | Break one line by hand | |
| Each change is written at once | About 0.25 s later, all together | | Internal | |
| Settings appear in the file once used | All are written at the start | | Agreed | Start with empty files and compare them | |
| `ClientIdLong`, `MicBoost` and `RadioSize` are written, but unused | Not added; left alone if there | | Agreed | As above | |
| A profile that can't be read is emptied | Kept as `.cfg.bak` | 25 | Fix | Put rubbish in a profile file | |
| A profile called `global` overwrites `global.cfg` | It doesn't | 26 | Fix | Add one | |
| A profile list without `default` is reset | It is kept | 27 | Fix | Edit the list in `global.cfg` | |
| Renaming with `-cfg=` loses the profile | It works | 35 | Fix | Start with `-cfg=`, rename a profile | |
| Adding, copying or renaming to an existing name overwrites that profile | The name is refused | 36 | Fix | Try each | |
| Adding a profile whose file exists starts empty and overwrites it | Opens the file | | Agreed | Remove a profile from the list only, add it again | |

## Server owners

| 2.5.0.0 | Now | # | Kind | How to check | Checked |
|---|---|---|---|---|---|
| Someone who joins at the instant another player changes radios or leaves can see the old radios, or a player who has gone | They always see the latest state | 184 | Fix | Too rare to try by hand; a test forces it | |
| On Windows, `serverlog.txt` gets an error for nearly every voice packet to a player whose program is gone, until they are dropped | Nothing is logged | 182 | Fix | End a client in Task Manager while others talk on its frequency | |
| If DCS started SRS, terrain stops blocking radio from the next mission on | It keeps working | 185 | Fix | Turn "Auto Launch SRS" on, let DCS start SRS, change the mission, and look for "line of sight" in `dcs.log` | |
| `--globalLobbyFrequencies` does nothing | It sets the lobby frequencies | 138 | Fix | Start the command-line server with it | Script |
| Clients get only the rules written in `server.cfg`, and use their own defaults for the rest | Always every rule | 14 | Agreed | New server without a `server.cfg` | |
| `server.cfg` lists settings once used | Lists every setting from the start | 15 | Agreed | Start without a file and compare | |
| Unknown keys in `[General Settings]` are passed on to clients | Kept in the file, not passed on | | Agreed | Does any tool rely on it? | |
| One bad line resets the file or stops the server | Only that line is ignored | | Fix | Break one line by hand | |
| Changed test and lobby frequencies reach clients later | At once | 39 | Fix | Change one while a client is connected | |
| Players who vanish stay listed for up to two hours | About 45 s | 2 | Agreed | Pull a client's network cable | |
| A client may not notice for a long time that the server vanished | It disconnects after about 45 s | 270 | Agreed | Pull the server's network cable while a client is connected | |
| A corrupt `server.cfg` is backed up to the current folder | Next to the file | 12 | Fix | With `-cfg=` elsewhere | |
| Booleans are sometimes `True`, sometimes `true` | Always lower case, also towards clients and the HTTP API | 13 | Agreed | Does any tool compare text exactly? | |
| No such setting | `ALLOW_VOICE_FROM_OTHER_IPS`, off by default | 32 | Agreed | See Security | |
| Nobody can connect until UPnP has finished; ports can stay open after exit | Clients connect at once; stopping waits up to 4 s to close the ports | 54 | Agreed | A router with UPnP | |
| A port in use ends the program silently with code 0, or leaves it without voice | The window shows why; the command line exits with code 1 | 51 | Fix | Start two servers | |
| The release has no licence texts | They are in `Licenses` | 216 | Agreed | Look | |
| A relative client list path stops the server from starting | It works | 52 | Fix | Set one | |
| Quick restarts leave old exports running | They end with their run | 48 | Fix | Stop and start several times | |
| The server window uses more and more memory | It doesn't | 53 | Fix | Leave it running with players for hours | |
| `HTTP_SERVER_ENABLED=true` without an address crashes the server | It runs without the API, and the log says why | 129 | Fix | Tests | |
| `HTTP_SERVER_ADDRESS` 0.0.0.0 crashes the server at the start | The web interface answers on every address. On Windows only if the server runs as administrator; without that, the log says why it doesn't start | 264 | Fix | A server on Linux with it, `GET /clients` from another computer | Test |
| `CHAT_COMMANDS_ENABLED` in `DCS-SRS-AutoConnectGameGUI.lua` does nothing: `-freq` always answers | It works, and is on in the file that comes with SRS | 247 | Agreed | Set it to false on a DCS server and type `-freq` | |
| `HTTP_SERVER_API_KEY=` left empty lets anybody in who sends an empty key | The server makes a key and saves it. Tools that send an empty one get 401 | | Fix | Empty it and start the server | |
| A number that can't be read, such as `SERVER_PORT=54O2`, crashes the server | The default is used, and the log says so | 130 | Fix | Try it, and read `serverlog.txt` | |
| With a `SERVER_IP` that isn't on the computer, the server runs without voice | It says why it can't start. The command line exits with code 1 | 63 | Fix | Set it to an address of another computer | |
| The question before a kick is titled "Ban Confirmation" | "Kick Confirmation" | | Fix | Kick somebody in the server window | |
| The list of clients starts from the top with every change, and doesn't show new names | It keeps its place, and names are up to date | | Fix | Scroll in Client Admin while players join | |

## Security

| 2.5.0.0 | Now | # | Kind | How to check | Checked |
|---|---|---|---|---|---|
| Any connection can change, rename or remove any player | Only the player it joined as; a gateway only its own clients | 21, 22 | Agreed | Tests | |
| Voice is accepted from any address | Only from the IP of the player's TCP connection. **Players whose voice and TCP leave from different addresses lose voice** unless the server allows it | 32 | Agreed | A client behind a VPN or a mobile network | |
| A rejected client's messages still count | Ignored | 20, 37 | Fix | Tests | |
| Messages can grow without limit | A message over 64 KB closes the connection | 24, 173 | Fix | Tests | |
| Names, lists of radios and the clients of a gateway can be as long as a program likes, and everybody gets them | 128 characters, 11 radios and 2000 clients | 173 | Fix | Tests | |
| A program that never reads what it is sent makes the server use more and more memory | Disconnected when 10 MB are waiting | 173 | Fix | Tests | |
| A program without a readable version fills the log with errors | Disconnected at once | 173 | Fix | Tests | |
| Any program can be a gateway: it hears every side and speaks for others | Only from the server's own computer, from `GATEWAY_ALLOWED_IPS`, or from anywhere with `ALLOW_GATEWAYS`. **Gateways on another computer stop working until the server owner allows them.** The log names the address | 176 | Agreed | A gateway on another computer | |
| The side comes from what a player's program says | `EAM_COALITION_FROM_PASSWORD_ONLY`, off by default: only from the External AWACS password. Not for servers with DCS players | 176 | Agreed | Tests | |
| No limit on password attempts, list requests, waiting connections or the voice packets of one player | Limits far above normal use, listed in [PROTOCOL.md](../../PROTOCOL.md) | 176 | Agreed | Tests | |
| The log has the key of the HTTP API, and the command line server shows the passwords | `***`. The key is in `server.cfg` | 224 | Agreed | Look at the log | |
| Warnings that others can cause are written every time | Once a minute for each kind, with how many were left out | | Agreed | Tests | |
| Bad voice packets fill the log, and can decode wrongly | Dropped quietly | 9 | Fix | Tests | |
| Two connections can use one ID at the same time | A reconnect from the same IP replaces the old one; from another IP it waits | 21, 34 | Agreed | Kill a client and start it again | |

## Other programs

| 2.5.0.0 | Now | # | Kind | How to check | Checked |
|---|---|---|---|---|---|
| A web page that stops reading its WebSocket holds up what DCS and the overlay get, for up to half a second each time. A message that can't be read ends the connection | Neither: each page has a queue of its own, and a bad message is skipped | | Internal | Tests |  |
| Missing modulations in a voice packet count as HAVEQUICK | As AM | 8 | Agreed | Tests | |
| A gateway can't change its clients after registering them | It can change radios, name, side and seat | 31 | Agreed | Retune through a gateway | |
| Names with accents or other alphabets are sometimes corrupted | They aren't | 23 | Fix | Several players with such names | |
| HTTP kick and ban need an ID straight after the path, and fail for names with spaces | A slash and spaces work too; the old form still does | 47 | Fix | Kick `/client/kick/name/Two%20Words` | |
| Stopping the server with the HTTP API on, or while someone connects, can crash it | It doesn't | 46, 50 | Fix | Stop it with clients connecting | |
| A taken HTTP port stops the server from starting | It logs an error and runs without the API | 49 | Fix | Occupy the port | |
| External Audio stops after 10 minutes, and can report an error when it disconnects at the end | It plays to the end | 61, 64 | Fix | Play a 12 minute file | |
| An update can reach the server before the message that joins it | The join always goes first | | Fix | Tests | |
| External Audio never ends if the file can't be read or voice is blocked | It says why, and ends with exit code 1. Not when text to speech fails (143) | 96 | Fix | Play a file that doesn't exist | |
| Google text to speech refuses the credentials of a service account | They work (tried with Google's library, not with a real account) | | Fix | `--googleCredentials` with such a file |
| External Audio can make a `global.cfg` in its folder | It doesn't | | Internal | |
| External Audio ends with exit code 0 when there is no server | Exit code 1. Scripts that check it will notice | 97 | Fix | Run it without a server | |
| External Audio with more or fewer modulations than frequencies says "QUITTING!", but sends. Those without one go out as HAVEQUICK | It says so, uses AM for them and sends | 189 | Fix | `--freqs=251.0,252.0 --modulations=AM` |
| The last moment of External Audio can be cut off | It leaves half a second later, so that others hear the end. The program takes that much longer | 99 | Fix | Play a file that ends abruptly | |
| A program that joins without radios can't be heard: each of its updates fails | It gets empty radios until it sends some | 144 | Fix | Compared with the 2.5.0.0 server | |
| Another program that joins without a position can't change its name, side or position | It can | 147 | Fix | Automated | |
| When a gateway gives somebody a new DIS entity id, others keep the old one until the next radio update | They get the new one at once | 148 | Fix | Automated: the server's messages are otherwise the same as before | |
| After a failed ping, each voice packet can go out one packet late, and losing the network while connecting can close the client | Neither can happen: pings, sending and receiving no longer wait for each other. A failed ping is tried again after a second | 67, 149 | Fix | While connected and talking, turn the network off for a few seconds, then listen for the end of each transmission | |
| Started from another folder, SRS doesn't find its radio models and External AWACS radios, so radios sound plainer and all are "No Radio" | It finds them beside the program. The user's own `RadioModelsCustom`, `awacs-radios.json` and `awacs-radios-custom.json` still come first, and settings stay in the current folder | | Fix | Start `SR-ClientRadio.exe` from a shortcut with another "Start in" folder, and use External AWACS mode | |
| The order of the settings in a new `global.cfg` | Game and window settings come after the others. Names and values are the same | | Internal | Automated: `ClientSettingsStoreTests` | |
| The name of another player's cockpit sound can be any path | Only letters, digits, `-` and `_`. Own sounds with other characters in their names aren't played any more | 228 | Agreed | Tests | |
| One faulty or hostile program can stop all voice, or keep others from joining | Its message is corrected or ignored | 151 | Fix | Automated | |
| Another program can use any text as the id of its client | It needs 22 characters that stand for 16 bytes, as SRS, SkyEye and DCS Olympus use. Anybody else is missing from the list and not heard | | Agreed (pull request 1063) | Automated: `ClientIdTests` | |
| Some lobby frequencies with decimals, such as 256.001, aren't recognised by clients. `1e3` and `(248)` are read as numbers | All decimals work. Only plain numbers count | 273 | Fix | Automated: `FrequenciesCanHaveDecimals` | |
| A gateway's client with fewer than 11 radios is refused | It is accepted | 141 | Fix | Only for other gateway programs | |
| Names of classes in `clientlog.txt` and `serverlog.txt` start with `Ciribob.DCS.SimpleRadio.Standalone` | Those of the libraries start with `SRS.`. An own `NLog.config` with rules by name needs changing | | Internal | Read a log | |
| The message about a sound output error has a "Close" button | "OK" | | Internal | Choose an output that is in use | |
| Settings and presets of the last server stay if a older server doesn't send its own | Every connection starts afresh | 142 | Fix | Leave a server with presets, join a 2.5.0.0 server without | |
| Two stations exactly north, south, east or west of each other count as no distance apart | The real distance counts | 157 | Fix | Only with typed positions, such as External Audio's | |
