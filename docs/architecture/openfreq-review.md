# What SRS can learn from OpenFreq

27 December 2026. [OpenFreq](https://github.com/UOAF/OpenFreq) is voice radio for Falcon BMS: a server, a client in Avalonia, and a small test
client, all in C# on .NET 10. Read at commit `fe236f0`, not run. Its sound library, `OpenFreqAudio`, is a separate repository and isn't covered.

It is a year old, has about 21,000 lines plus 8,000 of tests, and doesn't have to work with old versions: client and server must be the same version.
SRS can't do that, so not everything fits.

## Worth taking over

Everything here is for after the release, as it changes behaviour.

| What | In OpenFreq | For SRS |
|---|---|---|
| **Hiding lost packets** | The sender turns on Opus's forward error correction for 15 % loss. The receiver rebuilds a lost packet from the next one, or lets Opus continue the voice for at most 300 ms | SRS has both switched off. Older clients can still decode the voice, as it is the same codec, so it can come step by step. It fits the open work on lost packets in [sound-compared-with-2.5.0.0.md](sound-compared-with-2.5.0.0.md). To be tried first: SRS sends 40 ms at a time and not 20, so one lost packet is a longer hole |
| **A buffer that adapts** | Starts at 60 ms and moves between 20 and 500, from how late the worst recent packets were. It mostly changes between two transmissions, and grows at once if a packet comes too late | SRS always waits 50 ms. On a good connection that is more than needed, on a bad one too little. This also answers how to catch up after a hiccup (improvement 15 in [optimisations.md](optimisations.md)): between transmissions, where nobody hears it |
| **Joysticks found by themselves** | Looks for new ones every 5 seconds | SRS needs **Rescan Controller Input Devices**. Our bindings already keep the id of the device |
| **Server in a container** | A `Dockerfile`, published for every release | Our command line server already runs on Linux, so this is little work. Several server owners would use it |
| **A log for each run** | The file name has the time and process, and files older than 30 days are deleted | Easier for support than one file that grows to 100 MB |
| **Stricter builds** | Every pull request is checked for formatting, and any warning fails it. The coverage of the tests is posted as a comment | We only fail on warnings about null and names. Worth doing after the merge, with one commit that formats everything |

Its receiver also counts lost, late and repeated packets for each speaker. Showing that in SRS would help to answer "why does he sound broken up".

## What SRS already does, or does better

- **Project split.** OpenFreq has one library, `OpenFreq.Common`, and everything else is in the client: view models, sound, keys, the link to the game. Its
  Avalonia view models can't be used by another program. Ours are in libraries without a user interface, which is why the WPF and Avalonia clients share them. The common library also needs the sound library, so
  the server has to delete the sound files again when it is published.
- **Links to games.** Falcon BMS is built into the client. In SRS each game is an adapter.
- **Class size.** Its `OpenFreqService` has 2,127 lines and does radios, terrain, sound and connection. Our largest own class has under 500.
- **Dependency injection.** It uses a container for 14 services, all of them singletons, and reaches it through a static property. Our `ClientFactory` does the same in plain
  code. I'd keep that.
- **Linux.** Joysticks work only on Windows there. Our Avalonia client reads them on Linux too. Keyboard keys have the same limit in both: they come from X11.
- **Old versions.** Our tests pin the network format. OpenFreq has no need for that.

## Tests

The approach is the same as ours: a real server on a free port for each test, and real connections. One idea to copy: its server can be told to use port 0, so that the system picks a free port. Ours looks for a free one first,
which can fail if another program takes it in between.

## Before copying code

OpenFreq is under MPL-2.0, which may be combined with our GPL-3.0. Copied files keep their licence and notice. Its sound uses BASS, which isn't open source and
**must not** come into SRS. Ideas are free to use, and for the points above our own code is the better way, as the packets are different.

## My order

1. Joysticks found by themselves, and the container. Small, and no risk for the sound.
2. Forward error correction and hiding lost packets, together with the lost packets we postponed.
3. The adapting buffer, measured with `SRS.Tools.AudioLatency` before and after.
4. Stricter builds, right after the merge into master.
