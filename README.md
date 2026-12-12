# WinAudio

A WinUI 3 audio converter for Windows. Drop in files or whole folders, pick a format, press **Convert**.

- **42 output formats**: MP3, AAC/M4A, FLAC, WAV, Opus, Ogg Vorbis, ALAC, WMA, M4B audiobooks, WavPack, TTA,
  Matroska, AIFF, Wave64, CAF, AU, VOC, AC-3, E-AC-3, DTS, TrueHD, MLP, aptX, aptX HD, SBC, LC3, AMR-NB/WB,
  Speex, G.711, G.722, G.723.1, GSM, iLBC, Codec 2, MP2, WebM, ADPCM WAV, ADX, RealAudio, DFPWM.
- **Reads anything FFmpeg can decode**, including the soundtrack of video files (MP4, MKV, MOV…).
- **Batch conversion**: folders are scanned recursively; several files are encoded at once (one per CPU core by default).
- Keeps tags and album art, matches the source bit depth for WAV/AIFF, downmixes or resamples automatically when
  a format needs it, optional loudness normalization (EBU R128, −16 LUFS).
- Never overwrites the source. Output goes to a temporary file first, so a failed or canceled conversion leaves nothing behind.

## About the GPU

No mainstream audio codec has a GPU encoder. NVENC, AMF and Quick Sync encode video only, and every
GPU filter in FFmpeg works on video frames. Audio encoding is also light work that doesn't benefit from a GPU:
moving the samples to the GPU and back would take longer than encoding them on the CPU. WinAudio speeds up
batches by running many encodes in parallel across all CPU cores instead.

## Requirements

- Windows 10 1904x or later (x64 or ARM64; ARM64 runs the bundled FFmpeg under x64 emulation)
- Docker Desktop, only to build the bundled FFmpeg

## Bundled FFmpeg

FFmpeg is built into WinAudio: an audio-only build ships inside the app (in its `ffmpeg\` folder), so users install nothing.
It's a custom *build* of a pinned upstream FFmpeg release rather than a fork: no FFmpeg code is changed,
only the configuration. It contains every audio decoder, the encoders and writers WinAudio offers, and nothing
for video, hardware or networking.

```powershell
.\build\ffmpeg\build.ps1          # add -Clean to rebuild every library
```

This cross-compiles FFmpeg and its codec libraries (LAME, Opus, Vorbis, Speex, opencore-amr, vo-amrwbenc,
GSM, Codec 2, LC3, iLBC, zlib) in Docker and writes:

- `build/ffmpeg/out/win-x64/`: `ffmpeg.exe`, `ffprobe.exe`, their DLLs, `licenses/` and `BUILDINFO.txt`.
  The app build copies this folder in.
- `build/ffmpeg/out/sources/`: the exact source archives used.

**License.** The build uses `--enable-version3` without `--enable-gpl`, so it is LGPL v3; the codec libraries
are LGPL, BSD, Apache 2.0 or similar. When you distribute WinAudio, include the `licenses` folder (the app
build does this) and publish the `sources` archives with each release to meet the LGPL's source requirement.

The app uses only this built-in copy; it never looks for or asks for an FFmpeg on the PC. Release builds fail
if it hasn't been built; Debug builds warn, and the app then shows that its audio engine is missing.

## Build and run

```powershell
.\build\ffmpeg\build.ps1          # once, to build the bundled FFmpeg
dotnet build src/WinAudio/WinAudio.csproj -p:Platform=x64
.\src\WinAudio\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\WinAudio.exe
```

Files or folders passed on the command line (or dropped onto `WinAudio.exe`) are added to the queue.

The app is unpackaged and self-contained for the Windows App SDK, so the output folder runs as-is.
Open `WinAudio.slnx` in Visual Studio to debug.

## Tests

```powershell
dotnet test tests/WinAudio.Core.Tests
```

To test the bundled FFmpeg instead of the one installed on the PC:

```powershell
$env:WINAUDIO_TEST_FFMPEG = "$PWD\build\ffmpeg\out\win-x64"; dotnet test tests/WinAudio.Core.Tests
```

Test sources are always generated with an installed full FFmpeg. The tests encode generated audio (stereo with cover art, 24-bit 5.1, mono 8 kHz, 32-bit float 96 kHz)
into every format and every quality preset, then verify the results with ffprobe.

## Layout

| Path | What |
|---|---|
| `src/WinAudio.Core` | Format catalog, FFmpeg command builder, runner, probe, output naming |
| `src/WinAudio` | WinUI 3 app (MVVM with CommunityToolkit.Mvvm) |
| `tests/WinAudio.Core.Tests` | xUnit tests against real FFmpeg |
| `build/ffmpeg` | Docker build of the bundled FFmpeg |

Settings (theme, background material and everything in the side panel) are saved to `%LOCALAPPDATA%\WinAudio\settings.json`.
