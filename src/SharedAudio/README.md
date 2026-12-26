# Native libraries of SRS.Audio

Files in this folder are for `win-x64` (`.dll`) and `linux-x64` (`.so`). Other platforms have a folder of their own.

| | win-x64 | linux-x64 | linux-arm64 | osx-arm64 | osx-x64 |
|---|---|---|---|---|---|
| Opus (needed for any voice) | yes | yes | yes | yes, see below | yes |
| SpeexDSP (noise suppression) | yes | yes | yes | yes | yes |
| LAME (MP3 recordings) | yes | yes | **missing** | **missing** | **missing** |

Opus for Linux and Mac is 1.6.1 from the NuGet package
[DSharpPlus.Natives.Opus](https://www.nuget.org/packages/DSharpPlus.Natives.Opus/1.6.1.27) 1.6.1.27 (SHA-256 of the package:
`c768a461c15a296528b48f31f3750bd1abb3e866ac87f5c277706395edf11174`). Its licence is in `opus-license.txt`. The Linux files are
unchanged and need glibc 2.29 or newer. **Don't update to 1.6.1.34:** that needs glibc 2.43, which few systems have. The Mac files are
the Intel and ARM parts of the package's one file. The Windows file wasn't changed.

Nobody has tried the Mac files or those for ARM. On a Mac with an ARM processor, `opus_encoder_ctl` and `opus_decoder_ctl` probably
need other declarations in C#, because they take a varying number of arguments.

SpeexDSP for Linux and Mac comes unchanged from the NuGet package
[DSharpPlus.Natives.Speex](https://www.nuget.org/packages/DSharpPlus.Natives.Speex/1.2.1.8) 1.2.1.8 (SHA-256 of the package:
`20722b858902500955e6e9f84ae5bc221db0e141654e9cce2cf61261d8de40df`). Its licence is in `speexdsp-license.txt`. The Linux files
need glibc, so they don't work on Alpine. The Windows file is older (1.2rc3) and wasn't changed.

LAME is used under the GNU LGPL, see `lame-license.txt`. `publish.ps1` puts all three licences and that of SRS in the `Licenses` folder of a release.
