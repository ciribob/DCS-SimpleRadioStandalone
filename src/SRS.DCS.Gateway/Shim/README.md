# DCS voice gateway shim (`webrtc_plugin.dll`)

The native half of the DCS voice gateway. It replaces Eagle Dynamics' `webrtc_plugin.dll` on a
DCS **dedicated server**, forwards every call unchanged to ED's real plugin (renamed
`webrtc_plugin_orig.dll`), and inside the server process:

- lets the server's VoiceChat take part in voice (it is gated off on dedicated servers);
- taps each player's decoded voice (16-bit, 48 kHz, mono) before VoiceChat's radio filtering;
- hooks DCS's game radio layer (`wRadio.dll`) for each aircraft's radios: frequency, modulation,
  crypto key, and transmission start/stop;
- mutes the server's own playout;
- loads `srs-gateway\srs-gateway.dll` (the .NET half, `..\`) and hands it all of the above.

It ships no ED code: it loads ED's unmodified DLL at runtime. Client processes are left alone
apart from the call forwarding.

## Build

Needs Visual Studio with the C++ x64 toolset (`cl` + `ml64`). Publishing `SRS.DCS.Gateway`
builds it automatically when that toolset is present; by hand:

```
build.bat
```

Output: `build\webrtc_plugin.dll`.

`src\thunks.asm`, `src\exports.def` and `src\generated_exports.c` are generated from the real
plugin's export table and committed. If a DCS update changes those exports, regenerate them:
`build.bat -Dll "<DCS>\bin-mt\webrtc_plugin.dll"` (the ED original, not this shim).

## Install

See `../README.md` (the shim, the `srs-gateway` folder and the server hook go together).

## Settings (environment variables of the DCS process)

| Variable | Effect |
|---|---|
| `WEBRTC_SHIM_LOG` | Log path (default `%TEMP%\webrtc_shim.log`) |
| `WEBRTC_SHIM_REAL` | Path to ED's plugin (default: sibling `webrtc_plugin_orig.dll`) |
| `WEBRTC_SHIM_VERBOSE=1` | Diagnostic logging, and per-player PCM recording to `%TEMP%\webrtc_tap` |
| `WEBRTC_SHIM_SERVER_PLAYOUT=1` | Don't mute the server's voice playout |
| `WEBRTC_SHIM_NO_GATE` | Don't let the dedicated server join voice |
| `SRS_GATEWAY_DIR` | Folder holding `srs-gateway.dll` (default: sibling `srs-gateway`) |

## Cautions

- The VoiceChat and wRadio hooks depend on the DCS build. Each checks the code it patches first
  and, if it differs, logs that and leaves DCS alone.
- A modified `bin-mt` may affect DCS's integrity check for connecting clients; check against your
  own client first.

## Layout

```
src/dllmain.c            loader, hooks, gateway bridge (hand-written)
src/thunks.asm           forwarding thunks, one per export (generated)
src/exports.def          named exports + ordinals          (generated)
src/generated_exports.c  name table + real-pointer array   (generated)
tools/gen.ps1            generator (parses the real DLL)
tools/exports.csv        snapshot of the real export table
build.bat                assemble + compile + link (+ regenerate with -Dll)
```
