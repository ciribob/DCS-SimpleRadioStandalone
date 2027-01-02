# AGENTS.md

## Project

DCS-SimpleRadioStandalone (SRS) is a standalone voice-radio client, overlay, and server for DCS World.
It is a C#/.NET 10 desktop solution plus Lua scripts that run inside the DCS mission environment.

## Prerequisites

- .NET SDK: see `global.json`.
- Windows 11 for a full build (client/server are WPF). Windows 10 is not supported.
- Linux (x64) for `src/SRS.Server.CommandLine`; its entire dependency graph must stay Linux-compatible.
- PowerShell 7 (`pwsh`) for `publish.ps1`.
- Optional: StyLua 2.1.0 for Lua formatting.

## Build, test, publish

```pwsh
dotnet restore --locked-mode

# Fastest inner loop: build one project
dotnet build src/SRS.Client.WPF/SRS.Client.WPF.csproj -c Debug

# Full solution (from VS/Rider, or explicitly select x64)
dotnet build DCS-SimpleRadioStandalone.sln -c Debug -p:Platform=x64

# Tests (matches CI)
dotnet test -c Release --runtime win-x64 --no-restore

# Tests of one library
dotnet test tests/SRS.Protocol.Tests/SRS.Protocol.Tests.csproj
```

Publishing:

```pwsh
./publish.ps1 -NoSign -NoRedist
```

- `-NoSign` avoids the hardcoded `signtool.exe` requirement. `-NoRedist` skips downloading the VC++ redistributable.
- Output goes to `install-build/`; add `-Zip` to create the release archive.
- Release tags drive `VersionPrefix`; `publish.ps1` replaces the `VersionPrefix` token in `Scripts/**/*.lua`.

Package versions are in `Directory.Packages.props`, and settings that projects share in `Directory.Build.props`.
`packages.lock.json` is committed. Do not hand-edit lock files; after changing a package
reference run `dotnet restore --force-evaluate` and commit the updated lock file.

## Solution layout

Libraries and programs are in `src/`, their tests in `tests/`, everything else that is built in `tools/`. What starts with
`SRS.` is a library and a NuGet package, except the tests, `SRS.Client.Desktop`, `SRS.Texts` and the programs that `Directory.Build.props` lists.

| Path | Purpose |
| --- | --- |
| `src/SRS.Protocol/` | Messages, voice packets, what is sent about players and radios, constants (`net10.0`) |
| `src/SRS.Settings/` | Client, profile and server settings, and their files |
| `src/SRS.Radios/` | Radio state and logic |
| `src/SRS.Audio/`, `src/SRS.Audio.Devices*/` | Receiving, effects, mixing, recording; sound devices per platform |
| `src/SRS.Client.Net/`, `src/SRS.Client.Core/` | Connections, and a complete client without windows |
| `src/SRS.Adapters.*/` | Links to games. DCS has LotATC and VAICOM with it |
| `src/SRS.Input/`, `src/SRS.Input.DirectInput/` | Keys and bindings; the Windows devices |
| `src/SRS.Server.Core/` | The server without a window |
| `src/SRS.Client.ViewModels/`, `src/SRS.Server.ViewModels/` | What the windows show and do, without WPF |
| `src/SRS.Client.Desktop/` | What a desktop client needs besides view models: start, sound, keys, which window is open |
| `src/SRS.Updates/` | Check for new releases |
| `src/SRS.Texts/` | Translated texts that the client and server windows share |
| `src/SharedAudio/` | The native libraries of `SRS.Audio`: Opus and libsndfile. No code. What each platform has is in its `README.md` |
| `src/SRS.Client.WPF/` | WPF client and radio overlay (`SR-ClientRadio.exe`) |
| `src/SRS.Server.WPF/` | WPF server GUI (`SRS-Server.exe`) |
| `src/SRS.Server.CommandLine/` | Headless server (`SRS-Server-Commandline`); publishes win-x64 and linux-x64 |
| `src/SRS.ExternalAudio/` | External audio client/relay (`DCS-SR-ExternalAudio.exe`) |
| `src/SRS.DCS.Lua/` | Native Lua <-> .NET bridge (`lua-srs.dll`) |
| `tests/SRS.*.Tests/` | MSTest tests. `SRS.Programs.Tests` has the windows, game links and External Audio |
| `tools/AutoUpdater/`, `tools/Installer/` | Update and packaging executables |
| `tools/SRS.Sample.Headless/`, `tools/SRS.Tools.AudioLatency/` | A sample client, and a measurement of the voice delay |
| `Scripts/` | Lua shipped into DCS (`DCS-SRS/` mod, `Hooks/`) |
| `DCS-SRS-Mobile/` | Android app (`net8.0-android`); not in the solution |

## Architecture notes

- TCP carries control/state; UDP carries voice.
- The UI projects are Windows-only. `SRS.Server.CommandLine` is published for `win-x64` and `linux-x64`,
  so everything it references (`SRS.Server.Core`, `SRS.Settings`, `SRS.Protocol`, NuGet packages) must build and run on Linux.
  Keep Windows-only APIs and packages out of that dependency graph.
- `src/SRS.Protocol/UDPVoicePacket.cs` defines the voice wire format. Changing packet layout is
  protocol-breaking: update encode/decode tests and consider client/server compatibility.
  The full TCP control and UDP voice wire protocol is documented in `PROTOCOL.md`.
- Audio constants live in `src/SRS.Protocol/Constants.cs`: 16 kHz mic, 48 kHz output, 40 ms frames,
  max 11 radios.
- WPF apps use MahApps.Metro, NLog and Sentry. Their view models use CommunityToolkit.Mvvm and live in libraries
  that must not know a UI framework (`DependencyTests` checks this). Null checks are on in every library except `SRS.Audio` and in the Lua bridge, where a warning about null fails the build. `public_types.txt` in `SRS.Client.Tests` lists what the libraries promise to others: keep new types internal unless other programs need them.
- Radio models are JSON under `src/SRS.Audio/Files/RadioModels/`,
  selected by the `model` name in Lua. See `src/SRS.Audio/Files/RadioModels/HOWTO.md`. The cockpits around the
  microphones are in `StationModels/` beside it.
- The Lua scripts (`Scripts/`, `src/SRS.DCS.Lua/`) and the C# programs ship and install as one version and are assumed to
  be in sync. A Lua<->C# version mismatch is a broken install, not a state to support. Shared contracts (bridge names and
  signatures, JSON fields, radio `model` names) change on both sides in the same change, without compatibility shims.
- `DCS-SRS-Mobile/` is a standing experiment, not a shipping product or a compatibility target. Do not modify it unless
  explicitly asked.

A diagram and a tour are in `docs/architecture/overview.md`, the design and its reasons in `modernisation-plan.md` beside it. Log bugs in `known-bugs.md` and every
noticeable change since 2.5.0.0 in `changes-since-2.5.0.0.md`, both in the same folder. **Behaviour stays that of 2.5.0.0 unless the maintainer decides otherwise.**

## Conventions

- The namespace is the project and the folder, such as `SRS.Client.Core.Voice` (`DependencyTests` checks the libraries).
  Use file-scoped namespaces.
- Acronyms are in capitals: `SRS`, `DCS`, `AWACS`, `PTT`. Released file names don't change, whatever the project is called.
- What becomes JSON has its name in a `[JsonPropertyName]`, equal to that of 2.4.1.0 (`WireNamesTests` checks this).
- Keep CRLF for `.cs`, `.xaml`, `.xml`, `.lua`, and `.sln` (see `.gitattributes`).
- Do not edit generated files or build output: `*.Designer.cs`, `bin/`, `obj/`, `TestResults/`,
  `install-build/`, `*_wpftmp.csproj`.
- Tests use MSTest (`[TestClass]` / `[TestMethod]`) in the project of the library, with what they share in `tests/Support`. Only `SRS.Programs.Tests` may need Windows.
- Lua is formatted with StyLua 2.1.0 (`.stylua.toml`: 4 spaces, double quotes). CI formats
  `Scripts/` after merges; run `stylua .` before submitting Lua changes.
- Do not commit local config (`default.cfg`, `global.cfg`) or anything under `install-build/`.
- Keep commit subjects short and imperative; PRs are squash-merged with the PR number.

## Guardrails for agents

- Backwards compatibility applies to the TCP/UDP wire protocol between released clients and servers (which update
  independently) and to saved configs and radio model files. Break those only for a considerable benefit, and call the
  break out explicitly. It does not apply between the bundled Lua scripts and the C# programs they ship with.
- The full solution requires Windows. On other platforms build/test only the cross-platform projects.
- Keep `SRS.Server.CommandLine`'s dependency graph Linux-compatible; verify its `linux-x64` publish when
  changing the `SRS.*` libraries or package references.
- Treat the UDP voice format and audio constants as public contracts; add or update tests when changing them.
- When the TCP control or UDP voice wire format changes, update `PROTOCOL.md` in the same change.
- Ask before changing `packages.lock.json`, `publish.ps1`, or `.github/workflows/`.
- User-facing docs are the website in `docs/` (<https://ciribob.github.io/DCS-SimpleRadioStandalone/>, see
  `docs/developers/documentation.md`), `docs/Readme.txt`, `docs/Examples.txt` and the
  [Eagle Dynamics forum thread](http://forums.eagle.ru/showthread.php?t=169387).
