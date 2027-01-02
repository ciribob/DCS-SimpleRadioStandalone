# AGENTS.md

## Project

DCS-SimpleRadioStandalone (SRS) is a standalone voice-radio client, overlay, and server for DCS World.
It is a C#/.NET 10 desktop solution plus Lua scripts that run inside the DCS mission environment.

## Prerequisites

- .NET SDK: see `global.json`.
- Windows 11 for a full build (client/server are WPF). Windows 10 is not supported.
- Linux (x64) for `ServerCommandLine`; its entire dependency graph must stay Linux-compatible.
- PowerShell 7 (`pwsh`) for `publish.ps1`.
- Optional: StyLua 2.1.0 for Lua formatting.

## Build, test, publish

```pwsh
dotnet restore --locked-mode

# Fastest inner loop: build one project
dotnet build DCS-SR-Client/DCS-SR-Client.csproj -c Debug

# Full solution (from VS/Rider, or explicitly select x64)
dotnet build DCS-SimpleRadioStandalone.sln -c Debug -p:Platform=x64

# Tests (matches CI)
dotnet test DCS-SR-CommonTests/DCS-SR-CommonTests.csproj -c Release --runtime win-x64 --no-restore
```

Publishing:

```pwsh
./publish.ps1 -NoSign -NoRedist
```

- `-NoSign` avoids the hardcoded `signtool.exe` requirement. `-NoRedist` skips downloading the VC++ redistributable.
- Output goes to `install-build/`; add `-Zip` to create the release archive.
- Release tags drive `VersionPrefix`; `publish.ps1` replaces the `VersionPrefix` token in `Scripts/**/*.lua`.

`packages.lock.json` is committed. Do not hand-edit lock files; after changing a package
reference run `dotnet restore --force-evaluate` and commit the updated lock file.

## Solution layout

| Path | Purpose |
| --- | --- |
| `Common/` | Shared models, network protocol, audio, settings (`net10.0`) |
| `SharedAudio/` | Opus/LAME native wrappers (`net10.0`, nullable enabled) |
| `DCS-SR-Client/` | WPF client and radio overlay (`SR-ClientRadio.exe`) |
| `Server/` | WPF server GUI (`SRS-Server.exe`) |
| `ServerCommandLine/` | Headless server; publishes win-x64 and linux-x64 |
| `DCS-SR-ExternalAudio/` | External audio client/relay |
| `DCS-SR-Lua/` | Native Lua <-> .NET bridge (`lua-srs.dll`) |
| `AutoUpdater/`, `Installer/` | Update and packaging executables |
| `DCS-SR-CommonTests/` | MSTest tests for `Common` |
| `Scripts/` | Lua shipped into DCS (`DCS-SRS/` mod, `Hooks/`) |
| `DCS-SRS-Mobile/` | Android app (`net8.0-android`); not in the solution |

## Architecture notes

- TCP carries control/state; UDP carries voice.
- The UI projects are Windows-only. `ServerCommandLine` is published for `win-x64` and `linux-x64`,
  so everything it references (`Common`, `SharedAudio`, NuGet packages) must build and run on Linux.
  Keep Windows-only APIs and packages out of that dependency graph.
- `Common/Models/UDPVoicePacket.cs` defines the voice wire format. Changing packet layout is
  protocol-breaking: update encode/decode tests and consider client/server compatibility.
  The full TCP control and UDP voice wire protocol is documented in `PROTOCOL.md`.
- Audio constants live in `Common/Constants.cs`: 16 kHz mic, 48 kHz output, 40 ms frames,
  50 ms jitter buffer, max 11 radios.
- WPF apps use Caliburn.Micro MVVM, MahApps.Metro, Fody `PropertyChanged`, NLog, SharpConfig,
  and Sentry. `SharedAudio` enables nullable + implicit usings; the other projects do not.
- Radio models/presets are JSON under `DCS-SR-Client/RadioModels/` and `DCS-SR-Client/Presets/`,
  selected by the `model` name in Lua. See `DCS-SR-Client/RadioModels/HOWTO.md`. Lua-selected
  `model` names are part of the in-sync Lua<->C# contract: renaming one is a two-sided edit in the
  same change, not a compatibility concern.
- The Lua scripts (`Scripts/`, the `DCS-SR-Lua/` bridge) and the C# applications ship and install
  as one version and are assumed to be in sync. A Lua<->C# version mismatch is a broken install,
  not a state to support. Shared contracts (bridge names/signatures, JSON fields, radio `model`
  names, payloads) change atomically on both sides in the same change. Do not add compatibility
  shims, fallback defaults, dual-format emitters, or legacy-counterpart branches on either side.
  The version token substituted by `publish.ps1` exists to detect a mismatched install, not to
  negotiate compatibility.
- `DCS-SRS-Mobile/` is a standing experiment, not a shipping product. It is outside the solution
  and the build/test/publish pipeline, and it is not a compatibility target. Do not modify it or
  keep it in sync with protocol or feature changes unless explicitly asked.

## Conventions

- Namespaces follow `Ciribob.DCS.SimpleRadio.Standalone.<Area>`; use file-scoped namespaces.
- Keep CRLF for `.cs`, `.xaml`, `.xml`, `.lua`, and `.sln` (see `.gitattributes`).
- Do not edit generated files or build output: `*.Designer.cs`, `bin/`, `obj/`, `TestResults/`,
  `install-build/`, `Server/Server_s3vspq0t_wpftmp.csproj`.
- Tests use MSTest (`[TestClass]` / `[TestMethod]`) in `DCS-SR-CommonTests`.
- Lua is formatted with StyLua 2.1.0 (`.stylua.toml`: 4 spaces, double quotes). CI formats
  `Scripts/` after merges; run `stylua .` before submitting Lua changes.
- In DCS Lua scripts, measure elapsed time and frame budgets with `DCS.getRealTime()`. It has
  sub-millisecond resolution; LuaSocket's `socket.gettime()` does not provide enough resolution
  in DCS.
- Do not commit local config (`default.cfg`, `global.cfg`) or anything under `install-build/`.
- Keep commit subjects short and imperative; PRs are squash-merged with the PR number.

## Guardrails for agents

- Backwards compatibility applies to the TCP/UDP wire protocol between released clients and
  servers (which update independently) and to saved configs/radio model files. Break those only
  for a considerable benefit, and call the break out explicitly. It does not apply between the
  bundled Lua scripts and the C# apps they ship with, nor to `DCS-SRS-Mobile/`.
- The full solution requires Windows. On other platforms build/test only the cross-platform projects.
- Keep `ServerCommandLine`'s dependency graph Linux-compatible; verify its `linux-x64` publish when
  changing `Common`, `SharedAudio`, or package references.
- Treat the UDP voice format and audio constants as public contracts; add or update tests when changing them.
- When the TCP control or UDP voice wire format changes, update `PROTOCOL.md` in the same change.
- Ask before changing `packages.lock.json`, `publish.ps1`, or `.github/workflows/`.
- User-facing docs live in `docs/Readme.txt`, `docs/Examples.txt`, the
  [project wiki](https://github.com/ciribob/DCS-SimpleRadioStandalone/wiki), and the
  [Eagle Dynamics forum thread](http://forums.eagle.ru/showthread.php?t=169387).
