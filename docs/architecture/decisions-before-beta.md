# Decisions before the beta

25 December 2026. The rule from now on: **the rebuild behaves as 2.5.0.0, unless we decide to change something.** This page has the last decisions.
Everything marked *Agreed* in [changes-since-2.5.0.0.md](changes-since-2.5.0.0.md) is decided. Numbers are those of [known-bugs.md](known-bugs.md).

## 1. Differences that people can notice

**Decided on 25 December 2026: all of them stay**, also D1 and D6, which I had suggested to put back. D2 still has to sound right in the voice test.

| | 2.5.0.0 | Now | # | Suggestion | Decision |
|---|---|---|---|---|---|
| D1 | A MIDS call starts and ends with the tones of a normal radio, unless you last sent on MIDS | No start tone, and the MIDS end tone | 44 | **Back** | Keep |
| D2 | The microphone's noise suppression works in steps of 40 ms | Steps of 10 ms. The voice arrives 30 to 40 ms earlier, and the noise that is left can sound a little different. (Since pull request 1062: 32 ms, with the suppression of NAudio) | 82 | Keep, if it sounds right in the voice test | Keep |
| D3 | The incoming volume control works on what the sound device asks for, so voices click on some devices | Works on whole packets | 81 | Keep | Keep |
| D4 | An unplugged headset stays silent until you reconnect | The default speakers take over, and the headset when it is back | 76, 196 | Keep | Keep |
| D5 | HF and VHF sent together: VHF is heard through terrain | Terrain counts for VHF | 28 | Keep | Keep |
| D6 | Volumes in the overlays change when the handle is let go, and a click beside it does nothing | They change at once, also with a click or the arrow keys | 111 | **Back** | Keep |
| D7 | Letting go of a hat or button can assign it, and a hat can be bound to its centre | Only pressing assigns. **An existing binding to the centre of a hat stops working** | 90 | Keep, and say so in the release notes | Keep |
| D8 | "Reset radio overlay" does nothing while the overlay is open | It closes the overlay | 109 | Keep | Keep |
| D9 | A profile named exactly like the aircraft isn't chosen if its name has a `_` (`FA-18C_hornet`) | It is chosen | 120 | Keep | Keep |
| D10 | A saved sound device that isn't plugged in is replaced by the default for good | The choice stays saved, and the list says that it isn't connected | 79, 197 | Keep | Keep |
| D11 | The TX end effect switch changes the RX end effect | It changes the TX one | 40 | Keep | Keep |
| D12 | External Audio ends with exit code 0 without a server, and cuts off its last moment | Exit code 1, and it takes half a second longer | 97, 99 | Keep, and say so in the release notes | Keep |
| D13 | An empty `HTTP_SERVER_API_KEY=` lets anybody in who sends an empty key | The server makes a key, so tools that send none get 401 | | Keep, and say so in the release notes | Keep |
| D14 | MIDS stays audible while sending on it with realistic TX | The same | 169 | Leave as it is | Leave as it is |

## 2. Differences that only repair something

About 95 rows marked *Fix*, and the *Internal* ones: crashes, frozen windows, lost settings, passwords or names, wrong texts, memory that grows, and
messages that harm a server. 2.5.0.0 plainly did something wrong there, and nobody can rely on it.

**Decided on 25 December 2026:** they all stay. Whoever sees one in the list that should go back can name it.

## 3. Bugs of 2.5.0.0 that were still open

All of them are in 2.5.0.0 too, so leaving them is what "identical" means.

**Fixed before the beta**, agreed on 25 December 2026.

| # | What happened |
|---|---|
| 216 | The release has no licence texts: GPL, Opus, SpeexDSP, LAME. |
| 206 | After choosing a favourite while connected, SRS asks to switch to the server it is already on, or reconnects |
| 211, 183 | The radio overlay changes its size between aircraft with three and with five radios, and grows by a pixel each time |
| 208 | External AWACS mode loses its side and name every 5 seconds for a spectator on a DCS server |
| 212 | An error while copying a profile closes SRS |
| 214 | A tone file without sound hangs playback and then the window |

**After the release**, agreed as well

| # | What happens | Why later |
|---|---|---|
| 85, 86, 87 | Lost and late packets cut words and play tones in a sentence | Agreed. Needs a listening test |
| 29 | HAVEQUICK has a conference mode for two who talk at the same time. So the player should hear one other caller while talking on it, also with realistic TX, and more than two at once should be garbled if realistic RX interference is on | **Decided:** no changes of behaviour until there is a release. The code and its tests are in git, at `a21e0d27` |
| 203 | Hearing someone on a radio they haven't used for long can stop all sound for a moment | Voice path |
| 204 | The volume knob does nothing on lobby frequencies without radio effects | Voice path |
| 80, 83 | Wrong order of arrival times; one decoder used twice with interference on | Voice path, hardly audible |
| 176 | How many players may join from one address has no limit. The rest is done: gateways need permission, and there are limits for passwords, lists and voice | Could hit real groups behind one address |
| 33 | Somebody can join with the ID of a player who is offline | Needs a change of the protocol |
| 210 | Kick and ban do nothing for people a gateway speaks for | |
| 170 | Whoever hosts a DCS server in their own game isn't connected by the message with only a port | Easy, but in the DCS scripts |
| 171 | A Hornet radio loses its guard in SRS when its volume goes to 0 and back | DCS scripts |
| 135 | Automatic presets do nothing for the aircraft you are in when connecting | |
| 139, 218 | The command line server prints passwords, and `--consoleLogs false` leaves the logs on | |
| 143 | External Audio ends with exit code 0 when text to speech fails | |
| 152 | A client can stay listed if its connection breaks while it joins | Very rare |
| 159 | MIDS presets of a server show their channel twice | |
| 160 | `lua-srs.dll` writes no log in a release | |
| 213 | Preset files with unusual names fit every radio | |
| 217 | A wrong External AWACS password gives no message. (The dialogs that were only in English are translated since 26 December 2026) | **Decided and done:** it shows one |
| 221 | The installer reports an error if the Visual C++ file is missing | Only in incomplete packages |
| 178 | GitHub shows a failure when VirusTotal is slow | Running it again helps. Changes the workflow |
| 219 | The Android app can't be built | Not maintained |

**Decided already:** 42, 58, 63, 121 and 163 stay as they are. **On other branches:** 162, 177 and 198 (DCS gateway), 199, 200 and 201 (Avalonia client).

## New, from the review of 26 December 2026

Each fix would change what 2.5.0.0 does, so none is made yet.

| # | What happens now, as in 2.5.0.0 unless it says otherwise | Suggestion |
|---|---|---|
| 242 | An unattended server update with `-restart` starts the server without its `server.cfg`: default port, no passwords | **Decided:** fixed |
| 243 | An unattended server update closes all servers, and without `-restart` starts none again | **Decided:** fixed. Those it closes are started again |
| 237 | With MP3 recording on, a connection without voice leaves 11 empty files | **Decided:** stays, so that recording matches 2.5.0.0 |
| 238 | In the server window, a new number of transmission logs to keep only counts after a restart | **Fixed** along with improvement 4 |
| 245 | The **?** window says a hot mic is "Disabled in SRS" with ALWAYS allow SRS Hotkeys on or in-cockpit PTT off, but it stays open | **Decided:** corrected. That it stays open was decided for a release in November 2023, and only this window was forgotten |
| 246 | **?** in the overlay says the wrong thing for a few aircraft, because their scripts describe themselves wrongly | **Decided:** corrected. Nothing else changes |
| 247 | `-freq` in the chat answers even if `CHAT_COMMANDS_ENABLED` is off | **Decided and done:** the switch works. It is on by default, so nothing changes unless somebody turns it off |
| 248 | **Is Default** in the favourites does nothing | **Decided and done:** SRS selects that favourite when it starts |
| 249 | JF-17 on datalink channel 200: the overlay always shows 127 | Fix after the release. Only the number shown is wrong |
| 250 | IDENT with the cockpit's push-to-talk never starts in the F-5E, F-100D and F-104C | **Decided and done.** Tried in DCS, except for the F-104C, a community mod |
| 251 | F-100D and La-7 have no cockpit sound | **Decided and done:** both cockpits are recorded in DCS |
| 257 | With **Default Microphone**, SRS switches to the new default if the microphone is unplugged, so a webcam's could go live. 2.5.0.0 was silent until you reconnected | **Decided:** silent until the same one returns |
| 258 | After **Stop**, Instructor Mode still names the aircraft, and opening its list starts it again | **Decided and done:** the choice is cleared |
| 259 | The LotATC export stops at about 155 players, because everybody goes into one UDP packet | Ask LotATC whether the list may be split |
| 260 | A new gateway can't change somebody it added on a 2.5.0.0 server | Documented for authors. Work around it if a gateway needs it |
| 261 | The updater only takes a beta whose release has "beta" in its **title**, but `release.yml` calls every release "Release x" | Put "beta" in the title of the beta by hand, or testers get the last stable version again |
| 239 | A program that adds radios after joining isn't announced for up to 3 minutes. Not SRS itself | Fix, after the release |
