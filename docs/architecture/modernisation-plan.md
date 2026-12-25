# SRS modernisation and split plan

**This is the plan as it was made, kept for its reasons.** Names and details in it changed on the way: what the code looks like now
is in [overview.md](overview.md). What is still to do is in the next section.

Status, 24 December 2026: phases 1 to 6 are done for Windows, and so are the WPF clean-up and the structure rounds. Next is the live test, then Avalonia. On Linux sound works, and keys while SRS has the focus; joysticks and keys during a game are still to do. Everything is on `modernisation/phase1-tests`, and [overview.md](overview.md) shows what it looks like now. `changes-since-2.5.0.0.md` lists what behaves differently from the release. Bugs found on the way are in `known-bugs.md`.

## What is left

From the review of 24 December 2026, which compared everything with 2.5.0.0. The split itself holds: nothing should be merged or
split further.

**Before a release**

- The live test, and the Linux server as released: its library passes the tests on Linux and a build of the program ran in a container, but the released package was never started.
- The open rows of [known-bugs.md](known-bugs.md), above all #176 and #177.

**Before packages are published or Avalonia starts** (done)

1. **No state of DCS or LotATC in the core** (`5031c86e`). `PlayerState` knows a source for radios, identity and position, whatever
   the game is. `DependencyTests` now also looks at members.
2. **What is public is decided** (`12246b60`). `public_types.txt` lists every public type of the libraries, and a test compares it.
   Anything new in it is a promise to other programs, so think before adding to it.
3. **What every client needs is out of the WPF program** (`f6019d7e`): sounds, radio models, `awacs-radios.json`, Audio Preview
   (`VoicePreview`) and the choice of a profile for an aircraft.
4. **One way to find files** (`f6019d7e`): what comes with SRS is beside the program, what belongs to the user is in the current
   folder.
5. **Null checks in every library** (`12246b60`, `c3b7d0b1`), except `SRS.Audio`: its effects and mixing code changes as little as
   possible, because it has to sound the same.
6. **The tests run on Linux** (`ee2b067e`, `1517eddb`): the job "Tests (Linux)" in `.github/workflows/build.yml` runs five of the six
   projects, and `SRS.Programs.Tests` stays with Windows. Its first run found #179 and #180. All
   pass since both were fixed, except the 12 that need Windows sound or input devices and are skipped.
7. **The guide for building a window** is [build-your-own-window.md](../build-your-own-window.md). Its code was compiled and
   connected to a server.

8. **`SRS.Audio` is on its own** (`c9b32788`). It gets the values it needs (`RadioEffectOptions` and others) instead of the settings, so
   it no longer refers to `SRS.Settings`. `SRS.Client.Core` makes them, and `AudioOptionsTests` checks that no setting is forgotten. What
   only a client needs is internal, and `SRS.Client.Core` may use it: both packages always have the same version. Opus stays public,
   because the DIS Gateway uses it at 8 kHz. External Audio uses
   the resampler of `SRS.Audio.Devices.Wasapi`.

**Later:** split `RadioMixingProvider.Read` and its tones, and the voice router's loop. Both work and are hard to read.

## 1. Goals

1. **Separate the UI from the core.** Anyone should be able to build a UI, a bot, a web gateway or (one day) a mobile app on the core libraries without touching WPF.
2. **Cross-platform core.** The server, headless clients and gateways run on Windows, Linux and macOS. The desktop client follows where audio and input allow.
3. **Dependency injection instead of singletons**, where it earns its keep.
4. **A set of small, clean libraries**, each with one job and with dependencies that only point downward.
5. **Ready for Avalonia.** After the split, swapping WPF for Avalonia should mean rewriting views and view models only, not logic.

What it's not: a rewrite, and not a change to the Windows installer or auto-updater, which stay as they are. The app has to stay shippable throughout, and the wire protocol stays compatible unless we decide otherwise (see section 7).

## 2. Where the code is today

### Projects

| Project | TFM | Size | What it is |
|---|---|---|---|
| `Common` | net10.0 | 23.5k lines | Everything shared: protocol models, the TCP/UDP client, the **whole server core**, the audio DSP/codec/effects pipeline, settings stores, the event bus, the updater, a vendored NetCoreServer, LAME, recording |
| `DCS-SR-Client` | net10.0-windows | 23.6k lines, 27 XAML | The WPF client. It also holds the **receive logic** (`UDPClientAudioProcessor`, 900 lines), radio helpers, DCS/LotATC/VAICOM integration, input (SharpDX), WASAPI audio and client state |
| `Server` | net10.0-windows | 1.8k lines | The WPF server GUI (Caliburn.Micro, and already some MS DI) |
| `ServerCommandLine` | net10.0 | 0.5k lines | The headless server. It already runs cross-platform |
| `SharedAudio` | net10.0 | 0 lines | Only ships the native binaries (opus, lame) |
| `DCS-SR-ExternalAudio` | net10.0-windows | 1.3k lines | CLI TTS/audio sender (Google, Azure) |
| `DCS-SR-Gateway` | net10.0-windows | 1.2k lines | The new DCS VoIP gateway (NativeAOT) |
| `DCS-SR-Lua` | net10.0-windows | 0.4k lines | `lua-srs.dll` for DCS (NativeAOT) |
| `AutoUpdater`, `Installer` | net10.0-windows | 0.6k + 2.3k lines | WPF/WinForms tools. They stay Windows-only, out of scope (see 7.4) |
| `DCS-SRS-Mobile` | **net8.0-android** | 4.7k lines, 13 XAML | MAUI app. **Not maintained and out of date: out of scope** (decided). **Reference only, no code reuse:** its own copies of client state, the receive logic and the DCS models show what a non-WPF client needed from a shared core, so they serve as a check on the `ISRSClient` API |
| `DCS-SR-CommonTests` | net10.0-windows | 0.4k lines | The only tests |

There's also a stale `Server/Server_s3vspq0t_wpftmp.csproj` (net4.6.1), which is a build leftover.

### What makes the split hard

- **Singletons everywhere.** Counting `X.Instance` call sites across the solution:

  | Singleton | Call sites |
  |---|---|
  | `ClientStateSingleton` | 133 |
  | `ServerSettingsStore` | 102 |
  | `GlobalSettingsStore` | 89 |
  | `EventBus` | 68 |
  | `SyncedServerSettings` | 28 |
  | `ConnectedClientsSingleton` | 18 |
  | `CachedAudioEffectProvider` | 12 |
  | `InputDeviceManager`, `AudioRecordingManager`, `AudioInput`/`AudioOutputSingleton`, `RadioModel`, `UpdaterChecker` | a handful each |

  They are hidden global state, so nothing can be tested or run twice in one process. The gateway needs one connection per dummy player, and it works around this today.
- **Logic lives in the WPF project.** The receive decision (frequency match, LOS, range, encryption, retransmit, guard and so on), `RadioHelper`, `TransponderHelper`, the DCS integration and the jitter buffer all sit in `DCS-SR-Client`. Every other consumer (ExternalAudio, Gateway, Mobile, the planned website gateway) has to reimplement or copy them. Mobile already did.
- **UI types leak into state.** `ClientStateSingleton` holds `PresetChannelsViewModel[]` and uses `Dispatcher`. `DCSRadioSyncManager`, `DCSAutoConnectHandler`, `AudioManager` and `InputDeviceManager` use `System.Windows` and `Dispatcher` directly.
- **The event bus wraps Caliburn.Micro**, a UI framework, inside Common.
- **`Common` mixes client and server.** A client pulls in the server, NAT, the HTTP server and Octokit, and a server pulls in client settings.
- **Windows-only pieces:**
  - **WASAPI** (NAudio.Wasapi and the custom `SRSWasapiOut`).
  - **SharpDX DirectInput and XInput.**
  - **A `kernel32` P/Invoke** in `DejitterBuffer`.
  - **`ntdll`** in `WineDetector`.
  - **`speexdsp.dll`**: Windows-only, and it sits in the client project.
  - **`opus` and `lame`**, which have Linux `.so` builds but none for macOS (Opus has them now).
  - **`WebRtcVadSharp`** for voice detection.
- **Logging is NLog** called statically (`LogManager.GetCurrentClassLogger`) everywhere.
- **Tests:** almost none (10 tests), so moving code is risky until characterisation tests exist.

### What's already good

- Everything maintained is on .NET 10, the current LTS. (The unmaintained Mobile project is still on .NET 8.)
- `ServerCommandLine` already runs on plain `net10.0`, so the server core is nearly portable already.
- The protocol models just gained source-generated JSON (`NetworkMessageJsonContext`), which is also the NativeAOT path.
- The version comes from the release tag (CI), and SourceLink is on.
- The audio pipeline is built on `NAudio.Core`'s `ISampleProvider`, which is cross-platform.

## 3. Target architecture

### Naming

**Proposal: rename the namespace root to `SRS.*`** (assemblies `SRS.Protocol.dll` and so on). The current `Ciribob.DCS.SimpleRadio.Standalone.*` is long and ties a general radio engine to one sim, which matters now that the core serves other sims, ATC tools and the web. Do it per library as each one is carved out, because the files move anyway. See 7.3.

### Libraries

Each is one project and one NuGet package. All core libraries target plain `net10.0` with `IsAotCompatible=true`. **Using that TFM is the enforcement mechanism:** a core library can't reference WPF even by accident.

```
                ┌──────────── hosts (apps) ─────────────────────────────────────────┐
                │ SRS.Client.Wpf → SRS.Client.Avalonia   SRS.Server.Cli   SRS.Server.Gui│
                │ SRS.ExternalAudio   SRS.Gateway.DCS   SRS.Lua   SRS.Web.Gateway         │
                └──────────────────────────────┬────────────────────────────────────┘
      ┌────────────────────────────────────────┼────────────────────────────────────┐
      │ SRS.Client.Core (facade, ISRSClient)    │  SRS.Server.Core (hosted services)  │
      └───────┬───────────┬───────────┬────────┴──────────────┬──────────────────────┘
   SRS.Adapters.*      SRS.Input   SRS.Audio.Devices(.*)   SRS.Server.Net(vendored NetCoreServer)
   (DCS, LotATC, VAICOM,  (.DirectInput,(.Wasapi,.Null)
                         .Sdl)
      ┌──────────────┬────────────┴───────┬──────────────────┐
   SRS.Client.Net  SRS.Radios          SRS.Audio          SRS.Settings
      └──────────────┴──────────┬─────────┴──────────────────┘
                           SRS.Protocol   (no dependencies)
```

| Library | Contains | Depends on |
|---|---|---|
| **SRS.Protocol** | Wire models (`NetworkMessage`, `SRClientBase`, radio info, IFF, LatLng), the UDP voice packet codec, the JSON source-gen context, protocol version and capabilities, golden-file tests | nothing |
| **SRS.Audio** | Opus/Speex/LAME interop with per-RID natives, DSP (filters, AGC, compression), radio effects, noise, mixing providers, jitter buffer, recording. PCM in, PCM out, **no devices** | Protocol, NAudio.Core |
| **SRS.Radios** | The radio simulation as pure logic: which radio receives a packet (frequency, modulation, encryption, guard, retransmit, intercom, LOS/range), transmit selection, `RadioReceivingState`, `RadioHelper`/`TransponderHelper` logic. **No I/O at all**, so it's the easiest win for tests | Protocol |
| **SRS.Client.Net** | TCP sync connection, UDP voice transport, reconnect and backoff, client list, synced server settings (instances, not singletons) | Protocol |
| **SRS.Settings** | Typed settings models, an `ISettingsStore` with change notifications, the `.cfg` reader/writer (compatible with today's files), per-OS paths | Protocol |
| **SRS.Audio.Devices** | Abstractions `IAudioCaptureDevice`, `IAudioPlaybackDevice`, `IAudioDeviceCatalog` with device-change events | Audio |
| ├ `.Wasapi` | Today's NAudio.Wasapi/`SRSWasapiOut` code. Windows, the default there | |
| ├ (`.MiniAudio`) | For Linux, macOS and mobile. Used by the Avalonia client on Linux (see 4.3) | |
| └ `.Null` | Headless, gateways and tests | |
| **SRS.Input** | `IPttSource`/`IInputBindingService` abstractions, bindings model | Settings |
| ├ `.DirectInput` | Today's SharpDX code, Windows | |
| └ `.Sdl` | Joysticks and gamepads on Linux and macOS (SDL3 input only) | |
| **SRS.Adapters.Abstractions** | The game-adapter contract (`IGameAdapter`, see 3.1): what a game feeds the core (radios, position, coalition, unit and seat, LOS queries) and what it gets back (transmitting and receiving state, for the cockpit and overlays) | Protocol, Radio |
| **SRS.Adapters.DCS** | Export/GameGUI UDP listeners, autoconnect, the LOS handler, the DCS radio sync. It implements `IGameAdapter` and doesn't own state | Adapters.Abstractions |
| (LotATC and VAICOM) | In `SRS.Adapters.DCS`: they are small, and only used with DCS. LotATC is a position/ATC source, VAICOM a PTT and inhibit source | |
| *future adapters* | Arma, Star Citizen, IL-2 and others as separate, optional packages, which third parties could write too | Adapters.Abstractions |
| **SRS.Client.Core** | **The public API.** `ISRSClient`: connect and disconnect, the radios model, PTT, transmit audio, receive events (`TransmissionStarted`/`Ended`, decoded audio per radio), client list, connection status. It composes Net, Radio, Audio and Settings, and wires them up with `services.AddSRSClient(...)` | all of the above (abstractions only for devices and input) |
| **SRS.Server.Core** | Server state, sync, the UDP voice router, bans, transmission logging, NAT, the HTTP admin API, all as `IHostedService`s, plus `services.AddSRSServer(...)` | Protocol, Settings, the vendored NetCoreServer |
| **SRS.Updates** | The GitHub release check (Octokit). It comes out of Common so the core doesn't carry it | Protocol |

### Where things went

The programs that people have don't notice any of this: files in a release, settings and messages keep their names.

| 2.4.1.0 | Now |
| --- | --- |
| `Common/` | `src/SRS.Protocol`, `SRS.Settings`, `SRS.Radios`, `SRS.Audio`, `SRS.Client.Net`, `SRS.Server.Core` |
| `DCS-SR-Client/` | `src/SRS.Client.WPF`, with most of it in `SRS.Client.Core`, `SRS.Client.ViewModels`, `SRS.Client.Desktop`, `SRS.Adapters.DCS`, `SRS.Input*` and `SRS.Audio.Devices*` |
| `Server/`, `ServerCommandLine/` | `src/SRS.Server.WPF`, `src/SRS.Server.CommandLine` |
| `DCS-SR-ExternalAudio/`, `DCS-SR-Lua/` | `src/SRS.ExternalAudio`, `src/SRS.DCS.Lua` |
| `Installer/`, `AutoUpdater/` | `tools/` |
| `SRClientBase` | `ClientData` (sent), `ServerClient` (the server's own), `RemoteClient` (the client's own) |
| `PlayerRadioInfoBase`, `RadioBase` | `PlayerRadioData`, `RadioData` |
| `DCSPlayerRadioInfo`, `DCSRadio` | `PlayerRadios`, `Radio` (the state); `DCSRadios`, `DCSRadio` in `SRS.Adapters.DCS` (what the scripts of DCS send) |
| `CombinedRadioState` | `DCSState` (what DCS and flight panels are told) |
| `ClientStateSingleton`, `GlobalSettingsStore.Instance` and the rest of `Singletons` | `ClientSession`, made once in `App` with `ClientFactory` and handed to the windows |
| `CachedAudioEffectProvider`, `RadioModelFactory` | `RadioSounds` with its `AudioEffectLibrary`, one per program |
| `TCPClientHandler`, `UDPVoiceHandler` | `ServerConnection`, `VoiceConnection` |
| `JitterBufferProviderInterface` | `VoiceJitterBuffer` |
| `ConversionHelpers`, `AudioManipulationHelper` | `PCM16`, `SampleMath` |

### 3.1 SRS is game-agnostic: games plug in through adapters

SRS is used well beyond DCS, mostly in EAM mode (Arma, Star Citizen, and ATC and training setups). So the core has no idea which game, if any, is running:

- **EAM is the core's default mode, not a DCS feature.** "No game connected: the user sets radios, frequencies, coalition and position by hand" is simply `ISRSClient` with no adapter, or with the built-in `ManualAdapter`. Today the EAM logic lives in `DCS-SR-Client/Network/DCS/DCSRadioSyncHandler.cs` and the EAM messages sit beside the DCS code. All of that moves into `SRS.Client.Core`.
- **The radio model is SRS's, not DCS's.** `DCSPlayerRadioInfo`, `DCSRadio` and `DCSPlayerSideInfo` (now in the client's `Network/DCS` folder) are really the general player and radio state that everything uses. They became `PlayerRadios`, `Radio` and `PlayerSideInfo` in `SRS.Protocol` and `SRS.Radios`, and the DCS adapter maps DCS's JSON onto them. The **wire format stays the same**, so the JSON field names are unchanged: only the C# names change. **Done.**
- **The adapter contract** (`IGameAdapter`), roughly:
  - **Inputs to the core:** a stream of `PlayerRadios` updates (radio count, frequencies, modulation, encryption, volume, which radio is selected), position and coalition, unit id and seat, a game-driven PTT, and whether the game is connected.
  - **Capabilities it declares:** LOS checks (`ILineOfSightProvider`, which only DCS offers today), whether the game controls the radios or the user can (the current "in cockpit" versus overlay control), intercom, ambient cockpit sound.
  - **Outputs from the core:** transmitting and receiving state per radio, so the game can show it (as DCS does via its export scripts).
- **Adapters are optional packages.** The desktop client ships DCS, LotATC and VAICOM by default. Headless tools, the website gateway and bots take none, and new games are a new package rather than edits to the client.
- **A rule for the architecture test:** nothing outside `SRS.Adapters.*` may contain "DCS" in a type or namespace name. The DCS gateway (`SRS.Gateway.DCS`) and `lua-srs` are DCS-specific apps, so they sit above the adapter layer.

### Dependency rules

- Arrows only point down. `SRS.Protocol` depends on nothing in the solution.
- Core libraries never reference a UI framework, `System.Windows`, `Dispatcher`, the registry or Windows-only packages. Platform code lives only in leaf backend packages (`*.Wasapi`, `*.DirectInput`) and hosts.
- Core never marshals to a UI thread. It raises events on its own threads (documented), and UIs marshal.
- Client and server code never reference each other. What both need sits in Protocol, Settings or Audio.
- **Enforced in CI** by an architecture test project (NetArchTest or ArchUnitNET) plus the TFMs above, so the rules can't quietly decay.

### 3.2 Settings: a redesign, not a move

**Today:** three singletons (`GlobalSettingsStore`, `ProfileSettingsStore`, `ServerSettingsStore`) hold about 160 settings (72 global, 48 per profile, 39 server). Callers ask by enum key and section name, and get back a `SharpConfig.Setting`, so the INI library leaks into every caller (`.BoolValue`, `.IntValue`, `.RawValue`). Other problems:
- **Defaults live in string dictionaries**, separately on client and server (known-bugs #14).
- **Reads write to disk:** reading a missing key saves the file (#15).
- **Values are cached as boxed objects** in a `ConcurrentDictionary<string, object>`.
- **There's no validation:** a corrupt file is replaced wholesale with defaults (#12).
- **Each store has its own file-locking and retry code.**

**Proposal:**

1. **Typed settings models, one per area.** Each is a C# `record` holding every setting as a typed property, with its default written once, as the initialiser:
   ```csharp
   public sealed record ServerSettings
   {
       public int Port { get; init; } = 5002;
       public bool CoalitionAudioSecurity { get; init; }
       public bool LineOfSightEnabled { get; init; }
       public TimeSpan TransmissionLogRetention { get; init; } = TimeSpan.FromDays(2);
       public ExternalAwacsSettings ExternalAwacs { get; init; } = new();
       // ...
   }
   ```
   Planned models: `ServerSettings`, `ClientSettings` (the global ones of every client; `AppSettings` for the windows and `DCSSettings` for the game links are in the same file, but belong to their own libraries), `ProfileSettings` (per profile: volumes and radio options), and `InputBindings`, kept separate because each platform will implement input differently.
2. **Callers see only typed members: no keys, sections, strings or library types.**
   - **Reading:** `settings.Current.CoalitionAudioSecurity` reads a plain field from an immutable snapshot. No lock, no cache, no I/O, so it's safe on the audio and network hot paths.
   - **Writing:** everything goes through one method, `settings.Update(s => s with { CoalitionAudioSecurity = true })`, so validation, saving and change notification can't be bypassed. Each update is atomic: readers see either the old snapshot or the new one, never half of each.
   - **Changes:** subscribers get one `Changed(old, new)` event, or an `IObservable<T>`, and can compare just the properties they care about.
   - **This replaces the hand-made caches on the audio path.** Today `ClientEffectsPipeline` and `ClientTransmissionPipelineProvider` copy about a dozen settings into fields and re-read them every 3 s, because reading the stores was too slow per frame (an enum-to-string key, a `ConcurrentDictionary` lookup and unboxing, per setting, per frame, per radio). That works, but changes take up to 3 s to apply, and each component carries its own copy of the refresh logic. With snapshots:
     - **Cheap reads:** a hot-path component reads `Current` **once per audio buffer** into a local and uses its fields. That costs one reference read, so it can be done every frame, and the whole buffer sees one consistent set of values.
     - **Derived objects rebuild on change, not on a timer.** Where a setting feeds something expensive (tone providers, radio models, filters), the component rebuilds it in its `Changed` handler and swaps it in atomically. The audio thread only ever reads the current object.
     - **Changes apply immediately,** instead of up to 3 s later.
     - **A benchmark guards it:** a BenchmarkDotNet test of the per-frame settings read, run in CI, so nobody reintroduces a slow read and a new cache to hide it.
   - **Why properties rather than one method per setting:** about 160 settings would mean 300+ get/set methods. Init-only properties on an immutable record give the same encapsulation (callers can't reach the storage), plus compile-time names and safe renames. Where a setting needs logic (a port in range, a profile name that must exist), it gets a dedicated method on top, e.g. `SetPort(int)`.
3. **One interface, several backings:** `ISettingsStore<T>` with `Current`, `Update` and `Changed`. A file-backed version is used in the apps, and an in-memory one in tests and headless tools. It's injected (one per process), never a singleton.
4. **Drop SharpConfig, and keep the file format.**
   - **Why keep the format:** server owners, hosting panels and guides all hand-edit `server.cfg`, so its INI layout stays byte-compatible. The characterisation tests in `DCS-SR-CommonTests/Settings` pin it.
   - **How:** a small in-house INI reader and writer (about 150 lines, no dependencies, AOT-friendly) with an explicit mapping table: model property ↔ section and key. The existing key names stay exactly as they are, e.g. `COALITION_AUDIO_SECURITY`. Comments and unknown keys are kept on save, so a file from a newer SRS version isn't damaged by an older one.
   - **Strings round-trip exactly.** SharpConfig mangles some values: anything in `{ }` becomes an array (an EAM password `{x}` throws when read back), and surrounding quotes are eaten (known-bugs #17–19). Values SharpConfig already kept intact are still written in exactly its form. The ones it lost are written as `\"…\"`, with anything unusual inside as `\uXXXX`. SharpConfig never wrote that form, so it can't be mistaken for an old value; plain escaping inside `"…"` could be. An older SRS can still open the file, but shows those few values differently. Arrays are stored with the same per-element quoting, and the empty-string-versus-empty-array case is kept. Every value in `SpecialCharacterSettingsTests` (names like `-=JTF=- Viper`, `{JTF}`, `Pilot "Maverick" Mitchell`, tabs, Unicode, `#`, `;`, `=`) plus FsCheck-generated strings must round-trip.
   - **Old files stay readable in place.** Values written by SharpConfig are read exactly as SharpConfig would read them, quirks included, so existing `server.cfg`, `global.cfg` and profile files keep the same meaning. The golden tests check this against files SharpConfig wrote. The fixes only apply to values the new code writes.
   - **A copy of the old file is kept.** The first time the new code saves a file that an older SRS wrote, it first copies the original alongside, e.g. `server.cfg.old-format.bak`. Anyone who goes back to an older SRS can restore it, and nothing is silently lost.
   - **The client's files** (`global.cfg`, profile `.cfg`) use the same reader. JSON could come later, through a one-way migration, but isn't needed for the split.
5. **The server also reads environment variables and the command line**, through `Microsoft.Extensions.Configuration` layered over `server.cfg`, e.g. `SRS_SERVER_PORT=5010` or `--Server:Port=5010`. That's what Docker and hosting panels expect. It replaces the hand-rolled `-cfg=` and per-option command-line code in `ServerCommandLine`, and the existing CLI options become aliases. Overrides apply at runtime only and aren't written back into `server.cfg`.
6. **Validation on load, per setting.** An out-of-range or unreadable value is logged and falls back to that setting's default, instead of the whole file being reset. A file that can't be parsed at all is still backed up, but next to the original (fixes #12).
7. **Saving off the hot path.** Saves are debounced (bursts of UI changes give one write), run on a background thread, and write atomically: a temp file plus a rename, so a crash mid-save never leaves a half-written config. That replaces today's file-lock polling.
8. **Server-controlled settings are one shared, typed model** in `SRS.Protocol`. The server always sends the **full** set, defaults included, and the client applies it as a whole (fixes #14). The wire stays the same `Dictionary<string,string>`, produced from the model, so old clients are unaffected.
9. **Versioned files.** `global.cfg` already has a version number. Every file gets one, and migrations are small, tested functions (v1 → v2), so renames and changes of meaning are handled explicitly rather than by ad hoc key checks.

**Status:** done for the server (`ServerSettingsStore`), including what clients receive, and for the client (`ClientSettingsStore`, `ProfileStore`), on the same building blocks in `Common/Settings/Files`. The client still finds its store through `ClientSettingsStore.Instance`, which goes with dependency injection in phase 4. Point 5 (environment variables, and command-line options that aren't saved) is still to do: for now the options are saved to `server.cfg`, as in the release.

**Migration order:** done, all of it: characterisation tests, the typed settings and file reader/writer, the callers, and the audio path's caches. SharpConfig is only used by the tests now, as the reference for what older files mean.

### Hosting, DI, logging and configuration

- **Every host uses `Microsoft.Extensions.Hosting`** (generic host): the CLI server, gateways and ExternalAudio, and the GUIs too (WPF and Avalonia both work fine with a host started in `App`). Libraries expose `IServiceCollection` extensions, e.g. `AddSRSClient(o => …)`, `AddSRSServer()`, `AddWasapiAudio()`, `AddDcsIntegration()`.
- **The container: plain `Microsoft.Extensions.DependencyInjection`.** It's the .NET standard, built into the generic host, logging and options, and it works under NativeAOT as long as registrations are explicit (no assembly scanning). Keyed services pick between backends (`[FromKeyedServices("miniaudio")]`). No third-party container (Autofac and the like): nothing here needs one. If the NativeAOT apps (`lua-srs`, the DCS gateway) ever want compile-time-checked wiring, Pure.DI is a source-generated option, but MS DI is fine to start.
- **Constructor injection only.** No service locator in the core. The only places allowed to reach into the container directly are the outer edges where we don't create the objects ourselves: the NativeAOT entry points DCS calls (`lua-srs`, the gateway's native exports), and XAML-created objects in the UI (converters, markup extensions).
- **What happens to each singleton** ("singleton" as a lifetime is fine; the static `Instance` pattern goes):

  | Becomes | What | Why |
  |---|---|---|
  | **Process-wide singleton service** | Settings stores, the audio device catalog and backends, the input device manager, cached audio effects (loaded once from disk), the native library loader, the update checker, `TimeProvider`, logging | There really is one per process, but injected, so tests can swap them |
  | **Per client** (one per `SRSClient` instance) | Client state, radios and PTT, connected clients, synced server settings, the TCP and UDP connections, the client's message bus, audio recording | The gateway, bots, the website gateway and tests all run many clients in one process |
  | **Per server** | Server state, settings, bans, the voice router | Same reason: several servers in one test process |
  | **A plain static class** (no DI at all) | Stateless maths and helpers: frequency and range calculations, encryption maths, the packet codec | Pure functions gain nothing from injection |

- **Per-client wiring: a factory, not DI scopes.** `ISRSClientFactory.Create(options)` builds each client's own object graph, while the process-wide services come from the container. Each `SRSClient` owns and disposes its parts. MS DI scopes are designed for web requests and would make this harder to follow.
- **The event bus:** drop Caliburn.Micro from the core. The global `EventBus.Instance` goes, because it hides who depends on what and stops several clients running in one process. Three layers:
  - **Public API:** typed .NET events or `IObservable<T>` on `ISRSClient` and `ISRSServer`. This is what third parties see.
  - **Internal:** a tiny in-house `IMessageBus` that keeps the existing `IHandle<T>`/`Publish` shape, so the 68 call sites migrate mechanically. Over time, replace internal messages with direct calls where there's only one subscriber.
  - **UI only:** CommunityToolkit.Mvvm's `WeakReferenceMessenger`, for view models that don't know about each other. The core never uses it.
- **Logging:** libraries use `ILogger<T>` (Microsoft.Extensions.Logging.Abstractions), and hosts plug in NLog as the provider, so the existing `NLog.config` files keep working. Hot paths (the audio callbacks) use `LoggerMessage` source generators.
- **Configuration:**
  - **Server and gateways:** the Options pattern (`IOptionsMonitor<T>`), bound from the `.cfg`/JSON files.
  - **The client's live, user-edited settings:** stay in `ISettingsStore` with change notifications. The Options pattern is a poor fit for settings the UI writes at runtime.

## 4. Cross-platform specifics

### 4.1 Native libraries

Package natives per runtime identifier inside the `SRS.Audio` NuGet: `runtimes/{win-x64,linux-x64,linux-arm64,osx-arm64,osx-x64}/native/{opus,speexdsp,mp3lame}` (and miniaudio in the devices package), so .NET resolves them automatically. That replaces `SharedAudio` and the hand-copied DLLs. **So far:** SpeexDSP is there for all five; Opus and LAME are missing for linux-arm64 and Mac (see `SharedAudio/README.md`). Build them in CI from pinned upstream sources (a small matrix job), or take vcpkg/conan artefacts. Switch `DllImport` to `LibraryImport` (source-generated, AOT-friendly).

### 4.2 Windows-only code to replace

| Today | Replacement |
|---|---|
| `kernel32` in `DejitterBuffer` (timer resolution, presumably) | `Stopwatch` with a `PeriodicTimer`, or guard it behind `OperatingSystem.IsWindows()` |
| `WineDetector` (ntdll) | Keep it, behind an `OperatingSystem.IsWindows()` check |
| WASAPI | `SRS.Audio.Devices.Wasapi`, unchanged code, just moved |
| SharpDX DirectInput/XInput | `SRS.Input.DirectInput`, and SDL3 input elsewhere. SharpDX is archived: consider SDL3 input on Windows too, later |
| Registry, `%AppData%` | `ISettingsPaths` with per-OS implementations (XDG on Linux, `~/Library/Application Support` on macOS) |

### 4.3 Cross-platform audio backend: miniaudio for now, confirmed by a bake-off

**miniaudio** becomes the cross-platform audio backend, as `SRS.Audio.Devices.MiniAudio`.

> **Back since 24 December 2026** for the Avalonia client on Linux. What follows is why it was gone for two days.
>
> **Removed for now** (decided on 22 December 2026): it works on Windows and passes the shared tests, but isn't clearly faster than the WASAPI code there, and no program used it. When work on a client for Linux starts, take it back from commit `713a0703`. **It is back since 24 December 2026,** in `src/SRS.Audio.Devices.MiniAudio`, for the Linux version of the Avalonia client.

**The key requirement is low latency, for both capture and playback.** Concretely:
- Use miniaudio's low-latency performance profile, with small periods (10–20 ms, aligned with the 20 ms and 40 ms Opus frames), and on Windows try WASAPI exclusive mode as an option.
- Do no allocation and no locking in the audio callbacks: ring buffers between the callbacks and the codec and network threads.
- **Measure it.** A latency test harness reports end-to-end mouth-to-ear delay (capture, encode, network over loopback, jitter buffer, decode, playback) and underrun and overrun counts per backend. It runs in the nightly job, and **the miniaudio backend must match or beat the current WASAPI numbers** on Windows before it can become the default.

- **Why it fits SRS:**
  - It's a single C file with no dependencies, so it builds in the same CI native job as opus, speexdsp and lame, one per RID.
  - It talks to each OS's native audio API: WASAPI on Windows, PulseAudio, PipeWire and ALSA on Linux, CoreAudio on macOS and iOS, and AAudio on Android. It has low latency, a clean callback model, and device enumeration and change notifications.
  - **It covers mobile too.** It's the natural backend if Mobile moves to Avalonia (see 7.6), so one audio code path could serve every platform.
- **Binding: our own thin P/Invoke layer** (`LibraryImport`, AOT-friendly) over the device API only: the context, device enumeration, device init, start and stop, the data callback, and notifications. That's about 20 functions.
  - **Interop performance:** not a concern if the binding follows these rules.
    - **The data callback** is a static `[UnmanagedCallersOnly]` method, passed as a function pointer (`delegate* unmanaged[Cdecl]`): no delegate marshalling, and nothing for the GC to collect. Per-device state comes back through `pUserData` as a `GCHandle`.
    - **Only blittable types** (pointers, ints, floats) and `LibraryImport`, so a call is a plain native call with no marshalling, at tens of nanoseconds.
    - **Audio buffers are never copied into managed arrays by the binding.** The native buffer is wrapped as `Span<float>` over the pointer (zero-copy), using the f32 sample format.
  - **The real risks in the callback are managed-side:** allocation (which triggers GC pauses), locks, logging, and first-call JIT. So the callbacks allocate nothing, exchange data with the other threads through preallocated lock-free ring buffers, and are warmed up (or run under NativeAOT or ReadyToRun). The client runs with `GCSettings.LatencyMode = SustainedLowLatency`.
  - **Why not a wrapper library:** the existing .NET wrappers (MiniAudioEx, or SoundFlow, which is a whole engine) would pull in more than we need and tie us to their release cadence. SRS already has its own mixing and effects pipeline, so it only needs the raw device layer.
- **Alternatives, decided by measurement.** The device layer sits behind `IAudioCaptureDevice` and `IAudioPlaybackDevice`, so phase 5 starts with a **bake-off**: two or three backends prototyped (each is a few hundred lines) and run through the latency harness on real hardware for each OS. The winner becomes the default. Candidates:

  | Option | Strengths | Weaknesses |
  |---|---|---|
  | **miniaudio** (the current pick) | One C file; WASAPI, PipeWire/Pulse/ALSA, CoreAudio and AAudio; easy to build | A smaller community than PortAudio |
  | **PortAudio** | Mature, pro-audio heritage, low latency; also supports ASIO and JACK for people who care | Build and packaging are heavier; no Android |
  | **cubeb** (Mozilla) | Built for real-time voice: it's the audio layer under Firefox's WebRTC. WASAPI, Pulse, CoreAudio and AAudio | A C++ library with a C API, little used outside Firefox, and **no .NET binding exists**, so we'd write and maintain the P/Invoke ourselves. Keep it in reserve |
  | **Native per platform** | The lowest possible latency: WASAPI low-latency shared mode (`IAudioClient3`, Windows 10+), PipeWire, CoreAudio, Oboe/AAudio on Android | Four backends to write and maintain instead of one |
  | SDL3 audio, OpenAL Soft | Easy | Not aimed at low-latency capture; ruled out |

  A sensible end state may be a mix: one cross-platform library for most platforms, plus a native backend where it measurably wins (likely Windows `IAudioClient3` and Android Oboe).
- **The device API is probably not the biggest source of delay.** The 40 ms Opus frames and the jitter-buffer depth likely add more than the device layer does. The latency harness should break the delay down by stage, so tuning goes where it pays. Possible wins: 20 ms frames (fewer bytes per packet but more packets; needs checking against the protocol and older clients), and an adaptive jitter buffer that shrinks on good connections.
- **Windows:** keep the current WASAPI code (`SRS.Audio.Devices.Wasapi`) as the default at first, because it's tuned and battle-tested. Make miniaudio selectable on Windows as well, so it gets real-world testing. Once it's proven equal on latency and stability, consider making it the only backend everywhere, which would retire `SRSWasapiOut` and NAudio.Wasapi.
- **PTT and joystick input: a separate decision, later.** It needs to work on Android too, so it gets its own abstraction (`SRS.Input`) with **platform-specific implementations** rather than one cross-platform library. Starting points:
  - **Windows:** keep the current DirectInput code (`SRS.Input.DirectInput`).
  - **Linux (done):** `SRS.Input.Linux` reads the kernel's joystick devices and asks X11 for keys. It needs no extra library.
  - **macOS:** SDL3's joystick and gamepad subsystem, or HIDSharp.
  - **Android:** the platform's own input APIs (on-screen PTT, Bluetooth buttons and headset keys).

### 4.4 What "cross-platform client" realistically means

- **Server, gateways, ExternalAudio, website gateway and headless bots:** fully cross-platform after phase 3.
- **The desktop client on Linux and macOS:** possible after the Avalonia phase plus miniaudio for audio and SDL3 for input. DCS integration is moot there, but SRS is used by other sims, ATC tools and Wine users, so it's still worth having.
- **Overlays** (always-on-top transparent windows over the game) are Windows-specific in practice. Keep them Windows-only in the Avalonia UI, behind a platform check.

## 5. Migration path

The principle is **strangler, not big bang.** Every phase ends with a shippable release built from `master`. The 2023 `huge-refactor` branch ("Broken everything", 199 files, never merged) is the cautionary tale: long-lived branches die. Small PRs, merged weekly.

During migration, a singleton's `Instance` property becomes a thin shim over the DI container (`ClientStateSingleton.Instance => Services.Get<ClientState>()`), so call sites can move one PR at a time. The shims are deleted when the last caller is gone, and the architecture test then forbids `.Instance`.

### Testing as we go: the rule that makes the rest safe

There are about 10 tests today, so tests aren't a phase; they're part of every PR:

- **No code moves without a test pinning its behaviour first.** Order: write a characterisation test against the current code, see it pass, move or refactor, see it still pass. The test lands in its own PR, before the move PR.
- **Every new library gets a test project from day one** (`SRS.Protocol.Tests`, `SRS.Radios.Tests` and so on), mirroring its folders. A library with no tests can't be packaged.
- **Every bug fix during the migration comes with a regression test.**
- **Flag bugs as we find them; don't fix them silently inside a move.** Characterisation tests will expose existing bugs, especially in networking (reconnects, races between the TCP sync and the UDP voice, threading in the client list) and in the receive logic. The rule:
  1. The characterisation test **pins the current behaviour, even when it's wrong**. It's marked `[TestCategory("KnownBug")]` and names the bug, so the move stays a pure move.
  2. The bug is recorded straight away in `docs/architecture/known-bugs.md` (what, where, how it shows up, how severe), and later as a GitHub issue.
  3. The fix lands in its own PR: flip the test to the correct behaviour, then fix the code. Release notes then say what behaviour changed.
  4. Optimisations are handled the same way. Allocation on hot paths, copies that could be `Span<T>`, and pooling opportunities are logged in `docs/architecture/optimisations.md` and done in their own PRs, each with a BenchmarkDotNet or allocation measurement before and after. They're never mixed into a move.
  5. Security- or crash-level bugs (for example malformed packets crashing the server) skip the queue and get fixed straight away, still in a separate PR.
- **Coverage only ratchets up.** CI publishes coverage per library and fails if a PR lowers it for a library it touches. Rough targets by the end of the split:

  | Library | Target |
  |---|---|
  | Protocol, Radio | ~90% |
  | Client.Net, Server.Core, Settings | ~70% |
  | Audio DSP and effects | golden tests for every chain |
  | Device backends, UI | smoke tests only |

- **Kinds of test, cheapest first:**
  - **Unit and table tests** for the pure logic: receive decisions, frequency and encryption maths, transponder and IFF, settings parsing, packet encode and decode.
  - **Golden-file tests** where output is data: protocol JSON, UDP packet bytes, audio PCM within a tolerance, `.cfg` files from real users (anonymised).
  - **Property-based tests** (FsCheck) for codecs and round-trips: any packet encodes and decodes back to itself; any settings file saves and loads back unchanged.
  - **In-process integration tests:** a real `SRS.Server.Core` on a loopback port, plus headless `ISRSClient`s with the Null audio backend. They cover connect, sync, radio updates, voice routing, kick and ban, reconnect, and the DCS gateway's dummy clients. They're fast enough to run on every PR, on Linux.
  - **Adapter contract tests:** one shared test suite every `IGameAdapter` must pass, fed by recorded DCS export and GameGUI UDP traffic (captured once from a real session, then replayed).
  - **Soak and latency tests (nightly):** 100 or more headless clients against one server for 10 minutes, tracking packet loss, jitter-buffer underruns, CPU and memory. This catches the audio regressions that unit tests can't.
  - **Architecture tests:** the dependency rules, no `.Instance`, no "DCS" outside the adapters.
- **Tooling:** keep **MSTest**, which the existing tests use (MSTest 4 is modern and fast, and switching frameworks is churn for no gain). Use a small in-house golden-file helper (Verify now needs a paid sponsorship licence to build), FsCheck for property tests, and coverlet with ReportGenerator for coverage.
- **Design for testability as code moves:** clocks behind `TimeProvider` (built into .NET), randomness behind a seeded source, sockets and devices behind interfaces. That's most of what DI buys for tests.

### Phase 0: groundwork (about 1–2 weeks)
- Add `Directory.Build.props`: shared TFM, `LangVersion`, nullable (on, with warnings, per project), analyzers, the version from `VersionPrefix`.
- Add `Directory.Packages.props` (Central Package Management), which also dedupes the many package versions.
- CI: build and test on **windows-latest and ubuntu-latest** for everything that targets plain `net10.0`, and add the C# formatter check that `formatter.yml` has as a TODO (the `jb cleanupcode` tool used for the gateway).
- Delete dead weight: `Server_s3vspq0t_wpftmp.csproj` and stale branches.
- Add the test infrastructure: a test project template, coverage in CI (coverlet plus ReportGenerator), the golden-file helper, FsCheck, and the architecture-test project.
- **Done when:** CI is green on both OSes, runs the tests and reports coverage, and the rules are written down.

### Phase 1: characterisation tests (about 2–3 weeks, and ongoing)
Pin today's behaviour before moving anything:
- **Protocol:** golden JSON for every message type, round-tripped (started with `NetworkMessageDecodeTests`), plus golden bytes for UDP voice packets.
- **Receive decisions:** extract the decision table from `UDPClientAudioProcessor` into a pure function (the first real refactor, small and safe) and table-test it: frequency, modulation, encryption, guard, retransmit, LOS, range and intercom combinations.
- **Audio pipeline:** fixed input PCM plus fixed seeds in, compared against golden PCM within a tolerance, for each effect chain.
- **End-to-end:** an in-process server plus two headless clients exchanging voice, asserting packet counts and decoded duration. The `rxprobe` tool built while testing the gateway is exactly this, so promote it into a test harness.
- **Settings:** load and save real `.cfg` files (global, profile, server) and compare against golden copies.
- **Server:** in-process tests for connect, sync, kick and ban, and voice routing (who gets forwarded what, by coalition and frequency).
- **Done when:** the tests above exist and pass on Windows and Linux, coverage is reported, and the end-to-end test runs on every PR.

### Phase 2: carve the bottom layers out of Common (about 2–3 weeks)
- **Status:** `SRS.Protocol` (no dependencies), `SRS.Settings` (only Protocol and NLog), `SRS.Audio` (Protocol, Settings and audio packages; no devices, no networking, no per-client singletons) and `SRS.Updates` (Protocol, NLog, Octokit) are done, and `DependencyTests` keeps them that way. Their types keep the old `Ciribob.DCS.SimpleRadio.Standalone.Common` namespaces for now, because renaming them would touch nearly every file and conflict with every open branch. Do the rename in one go when those are merged.
- Move Protocol, Audio (codecs, DSP, effects, recording, natives per RID), Settings and Updates into their own projects. `Common` stays temporarily as a shell that references them.
- Replace `SharedAudio` with natives packaged per RID.
- Introduce `ILogger` in the moved code.
- **Done when:** Common is mostly empty; each new library has its own test project; the audio golden tests pass with both Windows and Linux natives; and the client ships unchanged.

### Phase 3: server first, as the pilot for DI (about 2–3 weeks)
- **Status:** `SRS.Server.Core` is done: one class, `SRSServer` (start, stop, kick, ban, clients, two events), with no singletons and no message bus, so one program can run several servers. The command-line server runs on the generic host through `AddSRSServer`, and the server window uses the same class. Still to do: the Docker image, running it on Linux in CI, a soak test, and measuring coverage.
The server is small, already partly on DI, already has a CLI host, and has no audio devices or UI threading, so it's the ideal place to settle the patterns.
- Create `SRS.Server.Core` from `Common/Network/Server` and the vendored NetCoreServer, as hosted services.
- Remove the server singletons (`ServerSettingsStore` and friends).
- The CLI moves onto the generic host. Publish a **Docker image** and a Linux and macOS self-contained build.
- The WPF server GUI becomes a thin shell over the same core.
- **Done when:** the server runs in Docker on Linux, the WPF server uses the same core, and no server singletons remain; `SRS.Server.Core` has about 70% coverage, plus a nightly soak test against the Docker image.

### Phase 4: client core, the big one (about 6–10 weeks, in many small PRs)
In this order, each step shippable:
1. `SRS.Radios`: move the pure logic (`RadioHelper`, `TransponderHelper`, the receive decision table from phase 1). **Done**, with the radio models, the presets, the External AWACS radio files and `PlayerState`: the part of `ClientStateSingleton` that needs no user interface (step 3 started).
2. `SRS.Client.Net`: the TCP and UDP handlers, client list and synced settings, as per-connection instances. **Done**: typed events instead of the message bus, which now lives in the WPF client only. The gateway and External Audio use it directly.
3. Split `ClientStateSingleton` into a **core state model** (radios, PTT, connection, DCS link status) and **view models** (preset channels and so on). This is the riskiest refactor in the plan, because 133 call sites and UI bindings depend on it. **Done**: `ClientSession` in `SRS.Client.Core` is one whole client (settings, radios, controls, presets, server, everyone on it) and a program can have several. The WPF client has one, `CurrentClient.Session`, and `ClientStatusViewModel` for what its window binds to.
4. Define `IGameAdapter` and move EAM into the core as the no-adapter default. Then make `SRS.Adapters.DCS`, LotATC and VAICOM implement it, with the `Dispatcher` calls removed. Rename `DCSPlayerRadioInfo`, `DCSRadio` and `DCSPlayerSideInfo` to the general names (the wire JSON stays the same). **Done**: the radio model is now `PlayerRadioInfo`, `Radio` and `PlayerSideInfo` in the namespace `Client.State` (also `CustomRadio` and `AircraftCapabilities`), and a test keeps "DCS" out of the type names of every library except `SRS.Adapters.DCS`. The namespace all of them start with still has it: that changes with the NuGet packages. `ExternalAwacsMode` is part of the session, and `SRS.Adapters.DCS`, `.LotATC` and `.VAICOM` know no window, dispatcher or message bus. `IGameAdapter` is only `Start` and `Dispose`: an adapter gets the session and reports to it, so a separate abstractions library had nothing to hold and the contract is in `SRS.Client.Core`.
5. Move the receive and transmit pipelines (`UDPClientAudioProcessor`, `AudioManager` minus device code) into `SRS.Client.Core`. **Done**: `VoiceClient` is the voice of one session. A program feeds it a microphone (16 kHz samples), plays its `Mixer.Output` and reports pressed keys; each is optional. It consists of `PushToTalk`, `VoiceTransmitter`, `VoiceReceiver`, `VoiceMixer` and `Microphone`. `AudioManager` only opens the WASAPI devices and resamples. Voice detection (VOX) is behind `IVoiceDetector`, because the WebRTC library in use only exists for Windows: Linux and Android need another build of it.
6. Introduce `ISRSClient` and `AddSRSClient()`, and make the WPF client a consumer of the facade. **Done**: `SRSClient` puts a `ClientSession`, its connection, its voice and its games together, says why a connection ended, and can be used again. `OwnRadios` gives a program without a game its radios. `SRS.Sample.Headless` shows it in about 100 lines. The WPF client uses it through `ServerConnection`, which only passes its events to the message bus. There is no factory: a program with several clients makes each `SRSClient` itself. Not there yet: events for the start and end of a transmission (`Player.Receiving` has to be polled), and a run on Linux.
- **Tests per step:** each of steps 1–6 lands its characterisation tests first. Step 3 needs the most: tests on every public member of the current client state before it's split. Step 4 brings the adapter contract test suite and recorded DCS traffic.
- **Done when:** `DCS-SR-Client` contains only views, view models, the WASAPI and DirectInput wiring, and `App` startup; a headless `ISRSClient` sample runs on Linux; and the in-process integration tests drive `ISRSClient` end to end.

### Phase 5: device abstractions and backends (about 3–4 weeks)

**Status:** the abstraction is done. `SRS.Audio.Devices` has `IAudioBackend` and the Null backend, `SRS.Audio.Devices.Wasapi` has the Windows code from the client, and `VoiceDevices` in `SRS.Client.Core` connects a voice to them. `AudioBackendTests` is the contract every backend must pass. On Windows it runs for WASAPI with VB-Audio Virtual Cable, and is skipped without it. `SRS.Tools.AudioLatency` measures the delay. `SRS.Audio.Devices.MiniAudio` (removed for now, see 4.3) did the same through miniaudio 0.11.26, with a small C layer so that .NET needs no struct layouts (`native/build.bat`, `native/build.sh`). No program uses it yet. `SteadyAudioStream` replaces a device that is unplugged. `SRS.Input` has the devices and bindings without any system, `SRS.Input.DirectInput` has the Windows code from the client, and `KeyListener` in `SRS.Client.Core` lets keys control a session. The WPF client has only the window for assigning them. Not done: building and running miniaudio on Linux, choosing it in the client, and input for other systems.

Measured on 22 December 2026, from a tone in the mixer to the microphone callback, over a virtual cable that adds a delay of its own. Only the differences count, and other backends must be measured on the same cable:

| Speaker buffer | WASAPI today | Runs |
|---|---|---|
| 80 ms | 148 to 153 ms | 2 |
| 40 ms (what SRS uses) | 101 to 109 ms | 3 |
| 20 ms | 92 to 102 ms | 3 |
| 10 ms | 85 to 101 ms | 3 |

Against miniaudio, measured the same day on the same cable (average of the medians). Single runs of the same setup differ by up to 22 ms:

| Speaker buffer | WASAPI today | miniaudio | Runs each |
|---|---|---|---|
| 40 ms | 111 ms (100 to 122) | 100 ms (94 to 109) | 10 |
| 20 ms | 95 ms (85 to 101) | 106 ms (103 to 108) | 4 |

Neither had gaps. **No clear winner, so WASAPI stays the default on Windows** and miniaudio is for the other systems. A real headset may differ: the cable has delay of its own. PortAudio and cubeb haven't been tried.

The voice itself, from the microphone of one client through a local server to the mixer of another, took 106 to 129 ms. 50 ms of that was noise suppression holding sound back (bug 82). It now takes 51 to 80 ms without noise suppression, and by the tests of each stage 20 ms more with it.

- Start with the backend bake-off (see 4.3): prototype the candidates and measure them with the latency harness on Windows, Linux and macOS.
- `SRS.Audio.Devices` with the Wasapi, MiniAudio and Null backends (the miniaudio native built per RID in CI); `SRS.Input` with DirectInput and Sdl.
- **Done when:** a headless client on Linux can capture, transmit, receive and play audio through miniaudio; the miniaudio backend works on Windows as an option; the backends pass a shared device contract suite (using virtual or loopback devices in CI); and the Null backend is used throughout the integration tests.

### Phase 6: rebase every consumer onto the core (about 2–4 weeks)
- **Done: External Audio and the DCS gateway are on the shared client code**, but not on `ISRSClient`. That one is for programs that talk and listen: it needs settings files, cleans up the microphone, decodes all it receives and has 10 radios. A connection per DCS player would also be a change for servers. What they share instead:
  - `SendOnlyClient` (`SRS.Client.Net`): one connection of a program that has its sound already and plays none.
  - `GatewayClient` (`SRS.Client.Net`): speaks for many people over one connection, keeps their registrations up to date and reconnects. The DIS Gateway has the same logic of its own and could use this.
  - `VoiceSender` (`SRS.Client.Net`) and `VoiceEncoder` (`SRS.Audio`): numbering packets and encoding frames. `VoiceClient` uses them too.
- The website gateway moves onto whichever fits: `ISRSClient` if it plays voice to the browser.
- Mobile is out of scope: it's unmaintained. It stays in the repo untouched, excluded from the architecture tests and CI, until you decide to delete it or a future Avalonia mobile client replaces it (see 7.6).
- **Packages: ready, not uploaded.** `dotnet pack DCS-SimpleRadioStandalone.sln -c Release` makes all 15, with the version of the release, under GPL-3.0. `SRS.Audio` brings the native libraries and the effect sounds. The guide is `docs/build-your-own-client.md`, which is also the readme of every package. Both its programs were built from the packages alone and run against a server. Before the first upload to nuget.org: an account and key, whether the `SRS.*` names are free, and the licence texts of Opus and LAME in `SRS.Audio` (SpeexDSP has its own).
- **Done when:** no project except `SRS.Client.Wpf` contains radio or network logic.

### Before phase 7: clean up WPF
- `SRS.Client.ViewModels` has what the windows show and do, on CommunityToolkit.Mvvm and without any user interface framework. An architecture test keeps it that way. What it needs from the desktop is `IDialogs`. The views keep the timers and call `Refresh`.
- **Done:** favourites, preset channels, instructor mode, client list, server settings and the status of the game links. The main window too: `MainViewModel` with `ConnectionViewModel`, `AudioViewModel` and `ExternalAwacsViewModel`. What they need is `IClientDialogs`, `IClientAudio` and `IClientWindows`, so the words, sounds and windows stay with each user interface. `ViewTests` opens the real views and fails when a binding finds nothing. Both radio overlays as well: `RadioOverlayViewModel`, `AwacsOverlayViewModel` and one view model per radio, intercom and transponder. `OverlayWords` has their texts, and `OverlayRecordingTests` compares the real windows with a recording of the old ones. The settings page and the keys: `SettingsViewModel` and `KeysViewModel`, which need `ISettingsDialogs` and `IKeys`. The sound devices, presets folder and update check are in `AudioViewModel` and `MainViewModel`, with `IUpdates` for the releases. The client has no message bus any more, and no Caliburn, `DelegateCommand` or Fody.
- **The server window** has its own library, `SRS.Server.ViewModels`, on top of `SRS.Server.Core`. `ServerWindowTests` compares every row with a recording of the old window. Both programs offer updates through `UpdateOffer` in `SRS.Updates`.
- **Left:** nothing. Caliburn and Fody are gone from every program. The main window of the client only places itself, opens links and handles `-host=`.

### Structure and names (done, before Avalonia)

What was moved in the phases above still had the shape and many of the names of 2.4.1.0. Two rounds put that right. Nothing that is sent or saved changed, and `WireNamesTests` compares every JSON name with those of 2.4.1.0.

1. **Names and folders** (up to `c710583f`): every JSON name is written on its property, classes are called what they are, acronyms are in capitals, and the projects are in `src/`, `tests/` and `tools/`. "Where things went" above has the old names.
2. **Structure:**
   - `46a4f286`: DCS has its own messages. `DCSRadios` is what the scripts send and `DCSState` what DCS and flight panels are told; `PlayerRadios` is only SRS's state. A game with another format needs its own adapter and no change to the core.
   - `85ab829b`: one way of stepping through channels and radios in `RadioControls`.
   - `346c1435`: the last globals are gone. `App` makes one client with `ClientFactory` and hands it to the windows.
   - `2e758a55`: External Audio reads every kind of file in one place.
   - `42ad947c`: the libraries up to `SRS.Client.Net` check for null, and the build enforces that and the names of private fields. **Left:** `SRS.Audio`, `SRS.Client.Core`, the adapters, view models, servers and windows; one library at a time, from the bottom up.
3. **Third review against 2.4.1.0** (`06be4cb5`): known bugs #164 to #168, all fixed. The worst came from an earlier fix on this branch: a recording that couldn't be completed ended SRS.

**Left alone on purpose:** the number of libraries, the layout of voice packets, message numbers, the chain of audio effects, third-party code, and `retransmit`, which never reaches the server (#163).

### Phase 7: Avalonia (a separate plan)

**Started on 24 December 2026** as a separate program beside the WPF client. It is on the branch `modernisation/avalonia-client` since 25 December, where `avalonia-client.md` says what it has and what is missing.

**Not before the codebase is modernised and the WPF client runs properly on top of it** (decided). WPF stays the shipping UI until then.
By this point the UI consumes `ISRSClient` and view models only. The port means rewriting the XAML, converters and windowing (overlays); a CommunityToolkit.Mvvm view-model layer can be shared. It could run alongside WPF for a release or two.

### Biggest risks

| Risk | Mitigation |
|---|---|
| Audio latency or glitch regressions from moving threads and buffers | Golden PCM tests, plus a latency/underrun counter in the end-to-end harness. Beta channel releases for each phase |
| Hidden UI-thread assumptions (code that only works because it ran on the `Dispatcher`) | Turn on thread-affinity asserts in debug builds while extracting phase 4 |
| Settings files no longer load | Round-trip tests on real users' `.cfg` samples. Never change the format during the split |
| Conflicts with contributors' open branches | Announce a "move window" for each phase, do moves as scripted, pure-move commits, and keep PRs small |
| Third parties depending on `Common.dll` or the protocol | Protocol untouched. Publish packages with `PublicApiAnalyzers` so the API surface is deliberate |
| Scope creep: "while we're here, fix X" | Behaviour changes go in separate PRs from moves, always |

## 6. Packaging and versioning

- **NuGet packages** for `SRS.Protocol`, `SRS.Audio`, `SRS.Radios`, `SRS.Client.Net`, `SRS.Client.Core`, `SRS.Server.Core`, and the device and input backends. The version comes from the release tag (the same `VersionPrefix` flow `release.yml` already uses).
- Publish to **nuget.org**: public, the easiest for third parties. GitHub Packages needs authentication even for public consumers.
- Track the API surface with `Microsoft.CodeAnalysis.PublicApiAnalyzers`, and treat Protocol and Client.Core as semver: break only in a major version.
- One repo, one solution, one version for everything (simpler than independent versioning, and it matches how SRS releases today).
- **Licence check (important):** the repo is **GPL-3.0**, so anything linking the NuGet packages has to be GPL too. If the goal is "anyone can build their own UI", including closed-source ATC tools, consider **relicensing the core libraries as LGPL-3.0 or MPL-2.0**. That needs every contributor to the moved code to agree, so decide early (see the open questions).

## 7. Bold options and trade-offs

### 7.1 Wire protocol: keep JSON-over-TCP plus binary UDP for now, then add transports
- **Keep it during the split:** LotATC, overlays, ATIS plugins, the DIS gateway and older clients all speak it. Changing transport and structure at the same time doubles the risk.
- **Add an explicit protocol version and capability negotiation** in the handshake (phase 2). That costs little and makes everything later possible.
- **Later (bold): add a WebSocket transport in `SRS.Server.Core`** for sync and voice (Opus frames in binary WebSocket messages, or WebRTC for voice). Browsers and phones could then connect to the server **directly**, and the website gateway disappears or becomes trivial. It would be additive: TCP and UDP stay.
- **Not recommended yet:** switching the TCP sync to protobuf or MessagePack. The JSON is small and infrequent; the gain doesn't pay for the ecosystem break. Revisit only if a v3 protocol happens anyway.

### 7.2 Strangler versus hard break
- **Recommended: strangler.** Releases keep flowing, the risk is spread out, and contributors aren't blocked.
- A hard break (a new solution, everything rewritten cleanly, then switch over) gives the cleanest code, but it's the `huge-refactor` path, which already failed once.
- **Hybrid worth considering:** do the *new* libraries cleanly in strangler style, but write **`SRS.Client.Core`'s public API first** (interfaces plus a sample client), then back it with moved code. Designing the API up front stops it from just mirroring the singletons.

### 7.3 Namespace rename to `SRS.*`
- **For:** short, sim-agnostic, matches the packages; and since phases 2–4 move the files anyway, the rename comes almost free.
- **Against:** it breaks every open branch and any third-party code using `Common.dll`, and the history gets harder to follow (`git log --follow` copes with moves).
- **Recommendation:** rename as each file moves, in the same scripted, pure-move commit. Don't do a separate global rename.

### 7.4 Merge or drop projects
- `SharedAudio`: removed (natives move into `SRS.Audio` by RID).
- `Common`: dissolved by the end of phase 4.
- The server GUI: **make it a client of the server's HTTP admin API** rather than hosting the server in-process. Then the same GUI can manage a headless Linux server remotely, and the server has exactly one hosting model.
- **Installer and AutoUpdater: out of scope, staying Windows-only (decided).** They make many Windows assumptions (the DCS `Saved Games` script install, firewall rules, the registry, elevation), so they stay as they are and only follow renames. The one change is that `SRS.Updates` (the "is there a new release?" check) moves into the core, so any UI can show an update prompt; the Windows AutoUpdater keeps doing the actual install. Velopack, or packages per platform (deb, rpm, dmg, Docker), can be revisited once a Linux or macOS client exists. Until then, non-Windows builds ship as plain archives and the Docker image.
- **ExternalAudio:** rebuild on Client.Core, with the Google and Azure TTS SDKs as optional plugin packages, so the core CLI isn't 15 Google/WCF packages heavy.

### 7.5 .NET version
Already on .NET 10, the current LTS, so stay there. Plan the move to .NET 12 (the next LTS, November 2027) as a routine bump.

### 7.6 Mobile (out of scope for now)
The MAUI app is unmaintained and out of scope. If a mobile client comes back later, the cheapest route is Avalonia on Android and iOS: the same view models as the desktop client on top of `ISRSClient`, plus a miniaudio backend and a platform input backend. The split is designed so that's possible, but nothing in it depends on mobile.

### 7.7 UI pattern and MVVM toolkit
**Keep MVVM for the desktop and mobile UIs.** It's the pattern WPF and Avalonia are built around (data binding, commands, templates), so it costs the least and ports directly. The alternatives considered:
- **MVU** (Avalonia.FuncUI, a Comet-style approach): elegant, but a different mindset from today's code, and a smaller ecosystem.
- **ReactiveUI:** MVVM plus Rx, powerful, but heavy to learn for contributors.
- **Blazor Hybrid:** web UI in a desktop shell. Tempting with a website gateway on the way, but the overlays and latency-sensitive meters suit native UI better.

How to apply MVVM here:
- **Toolkit:** standardise on **CommunityToolkit.Mvvm** (source-generated `ObservableProperty` and `RelayCommand`, AOT-friendly). It replaces PropertyChanged.Fody, the hand-rolled `DelegateCommand`, and Caliburn in the server GUI. It's what Avalonia's own templates use now, and it works identically in WPF, so the view models written during phase 4 carry straight over into phase 7.
- **The core stays UI-pattern-agnostic.** `SRS.Client.Core` doesn't implement `INotifyPropertyChanged` and doesn't know about UI threads. It exposes state as immutable snapshots (records) plus change events or `IObservable<T>`. The view models adapt that for binding and marshal to the UI thread. That keeps the core usable by a web UI, a bot or a game overlay that isn't MVVM at all.
- **High-frequency data** (VU meters, receive indicators, which update 20–60 times a second) is polled by a UI timer from a cheap snapshot, rather than raising a property-changed event per audio frame.
- **View models are tested without a UI.** Because they only depend on `ISRSClient` and services, they get plain unit tests, so phase 7 can swap the views and keep the tests.

## 8. Open questions for you

1. ~~**Licensing**~~ Decided: the libraries stay GPL-3.0, so programs built on them have to be GPL-3.0 too.
2. ~~**Namespace and brand**~~ Decided: `SRS.*`, with game support in separate `SRS.Adapters.*` packages and EAM as the core default.
3. **Public NuGet on nuget.org**, or internal-only packages for now?
4. **Protocol guarantee:** will you commit to keeping the current wire protocol stable for third parties through the split? And is the WebSocket transport wanted (it would also solve the website gateway)?
5. ~~**Mobile**~~ Decided: unmaintained and out of scope. Delete the project, or leave it, at your convenience.
6. ~~**Installer and updater**~~ Decided: they stay Windows-only and out of scope for the split.
7. **Cross-platform client:** is a Linux/macOS desktop client a real goal, or is "cross-platform" mainly the server, headless tools and gateways?
8. **Audio backend:** miniaudio is the starting pick. PortAudio, cubeb and native backends (IAudioClient3, Oboe) are in a measured bake-off at the start of phase 5, and the lowest end-to-end latency wins.
9. **Server GUI as a remote admin client** of the HTTP API: yes or no?
10. **Feature freeze:** can new features pause during phase 4 (the client core), or do they need to keep landing in parallel?
11. **Who's helping:** just you (plus Claude), or contributors too? That changes how strict the "move windows" and PR sizes need to be.
