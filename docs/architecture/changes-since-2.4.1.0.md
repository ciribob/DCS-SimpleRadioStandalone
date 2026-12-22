# What behaves differently from 2.4.1.0

Release 2.4.1.0 is commit `f7bdcd42`. This lists what users, server owners and other programs can notice on
`modernisation/phase1-tests`, as raw material for release notes. Numbers refer to [known-bugs.md](known-bugs.md). Changes that
came from other branches (such as the DCS voice gateway and dark mode) aren't listed. Anything not listed here is meant to behave
the same: if it doesn't, that's a bug.

## Compatibility

- The network protocol is unchanged. Older clients can use a new server and the other way round.
- Compiled DIS Gateway builds 1.0.0.0 and 1.1.0.0 were run against the new server and work. (For 1.0.0.0, only DIS to SRS could be
  checked.)
- Existing `server.cfg`, `global.cfg` and profile files are read as they are. The first time a file from an older version is
  changed, the original is kept next to it as `.pre-2.5.bak`. Older versions can read the new files, except for the few values
  they never handled (#17, #18).

## Players

| Change | Bug |
|---|---|
| Weak signals are louder: losses to range and terrain are applied once, not twice, as before 2.3.0.1 | #42 |
| Audio settings apply immediately instead of after 3 to 5 seconds | |
| Incoming MIDS calls play the MIDS tones again instead of the normal radio ones | #44 |
| With betas allowed, the update prompt offers the newest release, not an older beta | #45 |
| A radio's guard receiver only hears its own modulation, and nothing while the radio is blocked. A HAVEQUICK radio no longer hears AM calls on 243 | #10 |
| With realistic TX, MIDS always stops receiving while transmitting, and HAVEQUICK never does | #29 |
| With two radios on one frequency, audio plays on the selected one, then on one that can be heard, then on the lowest numbered | #30 |
| Transmitting on HF and VHF together no longer lets the VHF through terrain | #28 |
| Players exactly on the equator or the Greenwich meridian get terrain losses like everyone else | #6 |
| No more missing audio for up to 15 s after joining | #16 |
| Global lobby frequencies work on Windows versions that use a decimal comma | #38 |
| Changing the PC's clock (daylight saving, time sync) no longer affects DCS and LotATC status, PTT delays or receive lights | #1 |
| The TX end effect switch changes the TX end effect, not the RX one | #40 |
| The settings window shows all of the new profile's values after switching profiles | #41 |

## Client settings and profiles

| Change | Bug |
|---|---|
| Names and passwords with quotes or `{ }` are kept exactly | #17, #18 |
| One bad value falls back to its own default. An unreadable line no longer resets the whole file | |
| A profile that can't be read is kept as `.cfg.bak` | #25 |
| A profile called `global` no longer overwrites `global.cfg` | #26 |
| A profile list without `default` is no longer reset | #27 |
| Renaming a profile works with `-cfg=`, and an existing profile is never overwritten | #35, #36 |
| Adding a profile whose file already exists opens that file instead of starting empty | |

## Server owners

| Change | Bug |
|---|---|
| Clients always receive every rule, with defaults filled in, so a new server and its clients agree | #14 |
| Changes to the test and lobby frequencies reach connected clients at once | #39 |
| Players who vanish without disconnecting are removed after about 45 s (not yet tried with a machine that really drops off) | #2 |
| A corrupt `server.cfg` is backed up next to itself | #12 |
| `true` and `false` are always written in lower case | #13 |
| New setting `ALLOW_VOICE_FROM_OTHER_IPS`, off by default. See the next section | #32 |

## Security

| Change | Bug |
|---|---|
| A connection can only change the player it joined as, and a gateway only its own clients | #21, #22 |
| Voice is only accepted from the IP address of the player's TCP connection. Players whose voice and TCP leave from different addresses lose voice unless the server allows it | #32 |
| A client that fails the version check is ignored completely | #20, #37 |
| A connection that sends over 1 MB without finishing a message is dropped | #24 |
| Malformed voice packets are dropped without filling the log | #9 |
| A reconnect from the same IP replaces the old connection at once | #34 |

## Other programs

| Change | Bug |
|---|---|
| A voice packet with fewer modulations than frequencies counts as AM for the rest, not HAVEQUICK | #8 |
| Voice packets whose audio and frequency lengths don't add up to the packet's size are rejected | #9 |
| A gateway can change its clients' radios, name, side and seat after registering them | #31 |
| Names with accents or other alphabets are no longer corrupted at random on the way through the server | #23 |
| Stopping the server with the HTTP API on no longer crashes it, and a taken HTTP port no longer stops the server from starting. Players connecting while it stops can no longer crash it either | #46, #49, #50 |
| The HTTP API also accepts `/client/kick/guid/<guid>` and names with spaces; the old form without the slash still works | #47 |
| A port in use is reported: the server window shows a message and the command line exits with code 1, instead of ending silently with 0 | #51 |
| The server accepts clients at once, without waiting for UPnP | #54 |
| A relative client list path in `server.cfg` works | #52 |
| External AWACS mode keeps working if the radio file has a channel without a preset | #56 |
| External AWACS mode reads the radio file again at every connection | #57 |
| Reconnecting quickly in External AWACS mode no longer switches the player between both sides | #60 |
| Radios stop being encrypted when the server forbids encryption | #59 |
| External Audio plays files longer than 10 minutes to the end | #61 |
