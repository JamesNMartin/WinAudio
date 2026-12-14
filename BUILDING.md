# Building WinConvert

## Requirements

- .NET 10 SDK
- Docker Desktop, to build the bundled FFmpeg

## Build and run

```powershell
.\build\ffmpeg\build.ps1          # once, to build the bundled FFmpeg; add -Clean to rebuild every library
dotnet build src/WinConvert/WinConvert.csproj -p:Platform=x64
.\src\WinConvert\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\WinConvert.exe
```

The app is unpackaged and self-contained for the Windows App SDK, so the output folder runs as-is.
Open `WinConvert.slnx` in Visual Studio to debug. Files or folders passed on the command line are added to the queue;
if WinConvert is already running, a second launch hands its files to the open window and exits.

`dotnet publish` of the app also publishes `winconvert-cli.exe` into the same folder, sharing its .NET runtime.
To run the CLI from source:

```powershell
dotnet run --project src/WinConvert.Cli -- convert song.wav -f flac
```

`WINCONVERT_FFMPEG` (a folder with `ffmpeg.exe` and `ffprobe.exe`) and `WINCONVERT_PRESETS` (a presets file) make the CLI
use something other than its built-in FFmpeg and `%LOCALAPPDATA%\WinConvert\presets.json`; the tests use them.

## Bundled FFmpeg

WinConvert uses only the FFmpeg in its own `ffmpeg\` folder; it never looks for one on the PC. Release builds fail
if it hasn't been built; Debug builds warn, and the app then shows that its engine is missing.

`build\ffmpeg\build.ps1` builds a pinned upstream FFmpeg release (no code changes, only configuration) in Docker,
cross-compiling it and its libraries from checksum-verified downloads (each with a backup download location):

- **Video:** x264 (8/10-bit), x265 (8/10/12-bit), SVT-AV1, libvpx (VP8/VP9), dav1d (AV1 decoding).
- **GPU:** NVIDIA NVENC/NVDEC (nv-codec-headers), AMD AMF headers, Intel oneVPL (Quick Sync), D3D11VA/DXVA2 decoding
  and Media Foundation. The GPU drivers provide the runtimes, so nothing GPU-specific ships.
- **Subtitles and color:** libass with FreeType, FriBidi and HarfBuzz (DirectWrite fonts), zimg (HDR tone mapping).
- **Audio:** LAME, Opus, Vorbis, Speex, opencore-amr, vo-amrwbenc, GSM, Codec 2, LC3, iLBC, zlib.

Networking and capture devices are left out. `build/ffmpeg/patches/` holds our own changes to FFmpeg, applied
during the build. Today there's one: it adds a `mode=nvidia` option to the `scale_d3d11` filter that switches on the
NVIDIA driver's RTX Video Super Resolution (the same Direct3D 11 stream extension Chromium and VLC use), and
makes the filter's output textures work on NVIDIA drivers. No NVIDIA SDK or file is involved. The first build takes a while; later runs reuse finished libraries
from a Docker volume (`-Clean` rebuilds everything). It writes:

- `build/ffmpeg/out/win-x64/`: `ffmpeg.exe`, `ffprobe.exe`, their DLLs, `licenses/` and `BUILDINFO.txt`.
  The app build copies this folder in.
- `build/ffmpeg/out/sources/`: the exact source archives used.

**License.** The build uses `--enable-gpl --enable-version3` because of x264 and x265, so it is GPL v3; the other
libraries are LGPL, BSD, MIT or similar. FFmpeg runs as a separate program, so WinConvert's own code stays MIT. Anyone distributing WinConvert must include the `licenses` folder (the app
build does this) and offer the `sources` archives with each release (the release workflow does this).

## Tests

```powershell
$env:WINCONVERT_TEST_FFMPEG = "$PWD\build\ffmpeg\out\win-x64"; dotnet test tests/WinConvert.Core.Tests
```

The tests also run `winconvert-cli.exe` as a separate process and check its output, files and exit codes.
They generate sample audio and video with a full FFmpeg installed on the PC (letterboxed, interlaced and HDR videos
with two audio languages, subtitles and chapters), convert them with the FFmpeg under test into every audio format
and preset and every video container and CPU codec, and check the results with ffprobe. GPU encoder tests run only
when this PC's graphics card supports them. Without `WINCONVERT_TEST_FFMPEG`, the installed FFmpeg is tested.

## Releases

`.github/workflows/release.yml` builds WinConvert on GitHub Actions:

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
| `src/WinConvert.Core` | Audio formats, video engine (`Video/`: encoders, command builder, presets), probing, naming, presets |
| `src/WinConvert.Cli` | `winconvert-cli.exe` |
| `src/WinConvert` | WinUI 3 app (MVVM with CommunityToolkit.Mvvm) |
| `tests/WinConvert.Core.Tests` | xUnit tests against real FFmpeg, including the CLI |
| `build/ffmpeg` | Docker build of the bundled FFmpeg |
| `.github/workflows` | Release build |
