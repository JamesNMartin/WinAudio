namespace WinConvert.Cli;

internal static class Help
{
    public static string Text(string? command) => command switch
    {
        "convert" => Convert,
        "formats" => Formats,
        "probe" => Probe,
        "presets" => PresetsText,
        _ => Overview,
    };

    private static string Overview => $$"""
        winconvert-cli {{Program.Version}}: convert audio files from scripts and the command line.

        Usage:
          winconvert-cli convert <files or folders>... -f <format> [options]
          winconvert-cli formats [<format>]      List output formats, or one format's quality settings
          winconvert-cli probe <files>...        Show a file's codec, sample rate, channels, length and tags
          winconvert-cli presets                 List your presets and the built-in video presets
          winconvert-cli encoders                Show which video encoders (CPU, NVIDIA, AMD, Intel) work here
          winconvert-cli help <command>          Help for one command
          winconvert-cli --version

        Add --json to any command for machine-readable output.

        Examples:
          winconvert-cli convert "D:\Videos" -p "Fast 1080p" -o "D:\Converted"
          winconvert-cli convert movie.mkv -f mkv --vcodec h265 --rf 20 --audio eng --subs eng
          winconvert-cli convert clip.mov -f mp4 --target-size 9.5MB --res 720
          winconvert-cli convert *.wav -f flac
          winconvert-cli convert song.flac -f opus -n "{artist} - {title}" --if-exists skip

        Exit codes: 0 everything converted (or skipped), 1 some files failed, 2 usage error,
        3 audio engine missing, 130 canceled with Ctrl+C.
        """;

    private static string Convert => """
        Usage: winconvert-cli convert <files or folders>... -f <format> [options]
               winconvert-cli convert <files or folders>... -p <preset> [options]

        Folders are searched for audio and video files, including subfolders. Wildcards such as *.mkv work
        in the file name. Converted files go next to the originals unless you give --output.
        Video formats (mp4, mkv, webm, mov) convert videos; audio formats (mp3, flac, m4a…) keep only the sound.

        Common options:
          -f, --format <id>          mp4, mkv, webm, mov, or an audio format ("winconvert-cli formats")
          -p, --preset <name>        A preset you saved in WinConvert, or a built-in one such as "Fast 1080p"
                                     ("winconvert-cli presets"). Other options override it.
          -o, --output <folder>      Save converted files in this folder
              --keep-structure       With --output, recreate the subfolders of folders you gave
          -n, --name <pattern>       Name files from tags, e.g. "{artist} - {title}". Fields: {name} {title}
                                     {artist} {album} {albumartist} {track} {disc} {year} {genre}
              --if-exists <action>   When the file name is taken: rename (default), overwrite or skip
              --normalize            Even out loudness (EBU R128, -16 LUFS)
              --no-tags              Don't copy tags, title or other details
          -j, --jobs <n>             Files at the same time (audio: processors - 1; video: 1 on CPU, 2 on GPU)
              --recycle-originals    Move each original to the Recycle Bin after it converts
              --dry-run              Show what would be converted, and to where, without converting
              --json                 Print one JSON report on stdout when finished
              --quiet                No progress or summary on stderr

        Video:
              --vcodec <codec>       h264, h265, av1, vp9, prores, ffv1, or copy (no re-encoding)
          -e, --encoder <which>      auto (GPU when available), cpu, nvidia, amd or intel
              --rf <n>               Constant quality, 0-51; lower is better (default 22)
              --vbitrate <kbps>      Average video bitrate instead of constant quality
              --target-size <size>   Aim for a file size, e.g. 25MB or 1.5GB
              --two-pass             Two-pass encoding for --vbitrate/--target-size (x264, x265, VP9)
              --speed <1-5>          1 fastest ... 5 slowest and smallest (default 3)
              --depth <d>            source, 8 or 10 (bit depth)
              --hdr <keep|sdr>       Keep HDR, or convert it to SDR
              --res <height>         Largest size: source, 2160, 1440, 1080, 720, 576, 480, 360
              --upscale              Allow making videos bigger
              --upscaler <u>         standard, or rtx for NVIDIA RTX Video Super Resolution (AI) when
                                     making videos bigger ("winconvert-cli encoders" shows if it's ready)
              --crop <c>             none, auto (remove black bars), or top:bottom:left:right
              --rotate <r>           90, 180, 270, hflip or vflip
              --fps <rate>           Limit the frame rate, e.g. 30; --fps-mode constant makes it fixed
              --deinterlace <d>      off, auto (default) or on
              --denoise <s>          off, light, medium or strong
              --sharpen <s>          off, light, medium or strong
              --deblock              Smooth out blocky old videos
              --grayscale            Black and white
              --audio <tracks>       none, first, all, or languages such as eng,jpn
              --acodec <codec>       auto (keep when possible), copy, aac, opus, ac3, eac3, flac or mp3
              --mixdown <m>          keep, mono, stereo or 5.1
              --abitrate <kbps>      Audio bitrate (default: picked per codec and channels)
              --subs <tracks>        none, first, all, or languages such as eng
              --burn <b>             none, forced or first: burn subtitles into the picture
              --no-sub-files         Don't add Movie.srt / Movie.en.srt files from the same folder
              --start <time>         Start at, e.g. 90, 1:30 or 0:01:30
              --end <time>           End at
              --no-chapters          Drop chapters
              --no-faststart         Don't optimize MP4/MOV for web streaming
              --no-gpu-decode        Decode on the CPU

        Audio formats:
          -a, --audio-only           Keep only the sound of videos (needed for -f webm as audio)
          -q, --quality <n>          Quality setting number from "winconvert-cli formats <id>"
          -r, --rate <hz>            Sample rate, e.g. 44100 or 48k (default: keep)
          -c, --channels <n>         mono, stereo or keep (default: keep)
              --no-cover             Don't copy album art

        Results go to stdout, one line per file; progress, errors and the summary go to stderr.
        Ctrl+C stops the conversion and deletes partly written files.
        """;

    private static string Formats => """
        Usage: winconvert-cli formats [<format>] [--json]

        Without a format, lists every output format and its id. With one, shows its quality settings
        (use their numbers with convert -q), sample rates and channel limits.
        """;

    private static string Probe => """
        Usage: winconvert-cli probe <files>... [--json]

        Shows each file's codec, sample rate, bit depth, channels, length, album art and tags.
        """;

    private static string PresetsText => """
        Usage: winconvert-cli presets [--json]

        Lists the presets saved in WinConvert. Use one with "winconvert-cli convert ... -p <name>".
        """;
}
