# Building WinAudio

## Requirements

- .NET 10 SDK
- Docker Desktop, to build the bundled FFmpeg

## Build and run

```powershell
.\build\ffmpeg\build.ps1          # once, to build the bundled FFmpeg; add -Clean to rebuild every library
dotnet build src/WinAudio/WinAudio.csproj -p:Platform=x64
.\src\WinAudio\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\WinAudio.exe
```

The app is unpackaged and self-contained for the Windows App SDK, so the output folder runs as-is.
Open `WinAudio.slnx` in Visual Studio to debug. Files or folders passed on the command line are added to the queue.

## Bundled FFmpeg

WinAudio uses only the FFmpeg in its own `ffmpeg\` folder; it never looks for one on the PC. Release builds fail
if it hasn't been built; Debug builds warn, and the app then shows that its audio engine is missing.

`build\ffmpeg\build.ps1` builds a pinned upstream FFmpeg release (no code changes, only configuration) with every
audio decoder and the encoders and writers WinAudio offers, and nothing for video, hardware or networking. It
cross-compiles FFmpeg and its codec libraries (LAME, Opus, Vorbis, Speex, opencore-amr, vo-amrwbenc, GSM,
Codec 2, LC3, iLBC, zlib) in Docker from checksum-verified downloads and writes:

- `build/ffmpeg/out/win-x64/`: `ffmpeg.exe`, `ffprobe.exe`, their DLLs, `licenses/` and `BUILDINFO.txt`.
  The app build copies this folder in.
- `build/ffmpeg/out/sources/`: the exact source archives used.

**License.** The build uses `--enable-version3` without `--enable-gpl`, so it is LGPL v3; the codec libraries
are LGPL, BSD, Apache 2.0 or similar. Anyone distributing WinAudio must include the `licenses` folder (the app
build does this) and offer the `sources` archives with each release (the release workflow does this).

## Tests

```powershell
$env:WINAUDIO_TEST_FFMPEG = "$PWD\build\ffmpeg\out\win-x64"; dotnet test tests/WinAudio.Core.Tests
```

The tests generate sample audio (stereo with cover art, 24-bit 5.1, mono 8 kHz, 32-bit float 96 kHz) with a full
FFmpeg installed on the PC, convert it into every format and quality preset with the FFmpeg under test, and check
the results with ffprobe. Without `WINAUDIO_TEST_FFMPEG`, the installed FFmpeg is tested instead.

## Releases

`.github/workflows/release.yml` builds WinAudio on GitHub Actions:

- **Every push to `main` and every pull request** builds and tests both architectures. The zips are kept as
  artifacts of the run.
- **Push a version tag** such as `v1.2.0` (or `v1.2.0-beta.1` for a pre-release) to build, test and publish a
  GitHub release. The tag sets the app's version.
- **Run the workflow by hand** from the Actions tab to build and test without releasing. The zips are kept as
  artifacts of the run.

It builds FFmpeg on Linux with the same Docker script (cached until `build/ffmpeg` changes), runs the tests on
Windows, and publishes self-contained x64 and ARM64 zips plus a zip of the FFmpeg sources.

## Layout

| Path | What |
|---|---|
| `src/WinAudio.Core` | Format catalog, FFmpeg command builder, runner, probe, output naming |
| `src/WinAudio` | WinUI 3 app (MVVM with CommunityToolkit.Mvvm) |
| `tests/WinAudio.Core.Tests` | xUnit tests against real FFmpeg |
| `build/ffmpeg` | Docker build of the bundled FFmpeg |
| `.github/workflows` | Release build |
