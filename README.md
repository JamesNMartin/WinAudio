# WinAudio

An audio converter for Windows. Drop in files or whole folders, pick a format, press **Convert**.

- **42 output formats**: MP3, AAC/M4A, FLAC, WAV, Opus, Ogg Vorbis, ALAC, WMA, M4B audiobooks, WavPack, TTA,
  Matroska, AIFF, Wave64, CAF, AU, VOC, AC-3, E-AC-3, DTS, TrueHD, MLP, aptX, aptX HD, SBC, LC3, AMR-NB/WB,
  Speex, G.711, G.722, G.723.1, GSM, iLBC, Codec 2, MP2, WebM, ADPCM WAV, ADX, RealAudio, DFPWM.
- **Opens almost any audio file**, and takes the soundtrack from video files (MP4, MKV, MOV…).
- **Converts many files at once**: add whole folders, and several files are converted side by side.
- **Keeps your tags and album art**, and can even out loudness across a batch.
- **Never touches your originals.** A canceled or failed conversion leaves no half-written files behind.

## Download

1. Download the latest release from the [Releases page](https://github.com/JamesNMartin/WinAudio/releases/latest):
   `WinAudio-<version>-win-x64.zip` for most PCs, or `-win-arm64.zip` for ARM PCs (such as Snapdragon laptops).
2. Unzip it anywhere and run `WinAudio.exe`. Nothing else needs installing.

Windows may show a SmartScreen warning the first time, because WinAudio isn't code-signed. Choose
**More info** → **Run anyway**.

Requires Windows 10 version 2004 or later, or Windows 11.

## How to use

1. **Add files**: drag files or folders onto the window, or use **Add files** / **Add folder**.
   You can also drop files onto `WinAudio.exe`.
2. **Pick a format and quality** under **Convert to**. The recommended quality is selected for you.
3. **Choose where to save**: next to the originals, or in a folder you choose (optionally recreating the
   subfolders of folders you added). If a file with the same name exists, WinAudio keeps both by default.
4. Press **Convert**. You can cancel at any time.

**Options** lets you change the sample rate and channels (for example, mix down to stereo), even out loudness,
choose whether to keep tags and album art, and set how many files are converted at the same time.

The ⚙ button in the title bar opens **Settings**, where you can choose a light or dark theme and the window
background.

## Uninstall

Delete the WinAudio folder. To remove your settings too, delete `%LOCALAPPDATA%\WinAudio`.

## License and credits

WinAudio is released under the [MIT License](LICENSE).

It converts audio with [FFmpeg](https://ffmpeg.org), which is included under the LGPL v3. FFmpeg's license
and those of the codec libraries it uses are in the app's `ffmpeg\licenses` folder. Their source code is attached
to each release as `WinAudio-<version>-ffmpeg-sources.zip`.

Building WinAudio yourself? See [BUILDING.md](BUILDING.md).
