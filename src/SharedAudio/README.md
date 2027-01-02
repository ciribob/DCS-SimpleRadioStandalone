# Native libraries of SRS.Audio

Files in this folder are for `win-x64` (`.dll`) and `linux-x64` (`.so`). Other platforms have a folder of their own.

| | win-x64 | linux-x64 | linux-arm64 | osx-arm64 | osx-x64 |
|---|---|---|---|---|---|
| Opus (needed for any voice) | yes | yes | yes | yes, see below | yes |
| libsndfile (MP3, FLAC and Ogg recordings) | yes | from the system | from the system | from the system | from the system |

Opus for Linux and Mac is 1.6.1 from the NuGet package
[DSharpPlus.Natives.Opus](https://www.nuget.org/packages/DSharpPlus.Natives.Opus/1.6.1.27) 1.6.1.27 (SHA-256 of the package:
`c768a461c15a296528b48f31f3750bd1abb3e866ac87f5c277706395edf11174`). Its licence is in `opus-license.txt`. The Linux files are
unchanged and need glibc 2.29 or newer. **Don't update to 1.6.1.34:** that needs glibc 2.43, which few systems have. The Mac files are
the Intel and ARM parts of the package's one file. The Windows file wasn't changed.

Nobody has tried the Mac files or those for ARM. On a Mac with an ARM processor, `opus_encoder_ctl` and `opus_decoder_ctl` probably
need other declarations in C#, because they take a varying number of arguments.

libsndfile for Windows is 1.2.2 and comes from gcask's [pull request 1062](https://github.com/ciribob/DCS-SimpleRadioStandalone/pull/1062) (SHA-256:
`4e3bd2de8e1485110eaebef8e1239471f73d608773831c323bf528e05645655e`). It isn't signed, and where it was built isn't written down yet. It contains
LAME, mpg123, FLAC, Ogg, Vorbis and Opus. See `sndfile-license.txt` and `lame-license.txt`. On Debian and Ubuntu it is the package `libsndfile1`;
without it recordings are Opus files.

The jitter buffer in C# is derived from that of SpeexDSP, see `speexdsp-license.txt`.

**Still to do:** `publish.ps1` doesn't copy `sndfile-license.txt` to the `Licenses` folder yet.
