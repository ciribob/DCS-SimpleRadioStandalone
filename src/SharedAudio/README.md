# Native libraries of SRS.Audio

Files in this folder are for `win-x64` (`.dll`) and `linux-x64` (`.so`). Other platforms have a folder of their own.

| | win-x64 | linux-x64 | linux-arm64 | osx-arm64 | osx-x64 |
|---|---|---|---|---|---|
| Opus (needed for any voice) | yes | **doesn't load** | **missing** | **missing** | **missing** |
| SpeexDSP (noise suppression) | yes | yes | yes | yes | yes |
| LAME (MP3 recordings) | yes | yes | **missing** | **missing** | **missing** |

`opus.so` is a build for Android and doesn't load on Linux (#179 in `docs/architecture/known-bugs.md`).

SpeexDSP for Linux and Mac comes unchanged from the NuGet package
[DSharpPlus.Natives.Speex](https://www.nuget.org/packages/DSharpPlus.Natives.Speex/1.2.1.8) 1.2.1.8 (SHA-256 of the package:
`20722b858902500955e6e9f84ae5bc221db0e141654e9cce2cf61261d8de40df`). Its licence is in `speexdsp-license.txt`. The Linux files
need glibc, so they don't work on Alpine. The Windows file is older (1.2rc3) and wasn't changed.
