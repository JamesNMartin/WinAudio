namespace WinAudio.Core;

/// <summary>Every output format the app offers, in display order.</summary>
public static class FormatCatalog
{
    private static readonly int[] Mp3Rates = [8000, 11025, 12000, 16000, 22050, 24000, 32000, 44100, 48000];
    private static readonly int[] AacRates = [8000, 11025, 12000, 16000, 22050, 24000, 32000, 44100, 48000, 64000, 88200, 96000];
    private static readonly int[] DolbyRates = [32000, 44100, 48000];

    private static QualityPreset Kbps(int kbps, string? note = null) =>
        new(note is null ? $"{kbps} kbps" : $"{kbps} kbps · {note}", ["-b:a", $"{kbps}k"]);

    private static QualityPreset Pcm(string label, string codec) => new(label, [], codec);

    private static readonly QualityPreset[] PcmLePresets =
    [
        new("Match source bit depth", [], AudioFormat.AutoPcmLittleEndian),
        Pcm("16-bit PCM (CD quality)", "pcm_s16le"),
        Pcm("24-bit PCM", "pcm_s24le"),
        Pcm("32-bit PCM", "pcm_s32le"),
        Pcm("32-bit float", "pcm_f32le"),
        Pcm("8-bit PCM", "pcm_u8"),
    ];

    public static IReadOnlyList<AudioFormat> All { get; } =
    [
        // ---------- Popular ----------
        new()
        {
            Id = "mp3", Name = "MP3", Extension = "mp3", Category = FormatCategory.Popular,
            Description = "Plays everywhere. Good quality at small sizes.",
            Codec = "libmp3lame", Muxer = "mp3", ExtraArgs = ["-id3v2_version", "3"],
            Presets =
            [
                new("VBR V0 · ~245 kbps (best)", ["-q:a", "0"]),
                new("VBR V2 · ~190 kbps (recommended)", ["-q:a", "2"]),
                new("VBR V5 · ~130 kbps", ["-q:a", "5"]),
                Kbps(320, "CBR"), Kbps(256, "CBR"), Kbps(192, "CBR"), Kbps(128, "CBR"), Kbps(96, "CBR"), Kbps(64, "CBR"),
            ],
            DefaultPreset = 1, SampleRates = Mp3Rates, MaxChannels = 2, SupportsCoverArt = true,
        },
        new()
        {
            Id = "aac", Name = "AAC (M4A)", Extension = "m4a", Category = FormatCategory.Popular,
            Description = "Apple Music, iPhone, YouTube. Better than MP3 at the same size.",
            Codec = "aac", Muxer = "ipod", ExtraArgs = ["-movflags", "+faststart"],
            Presets = [Kbps(320), Kbps(256, "recommended"), Kbps(192), Kbps(160), Kbps(128), Kbps(96), Kbps(64)],
            DefaultPreset = 1, SampleRates = AacRates, SupportsCoverArt = true,
        },
        new()
        {
            Id = "flac", Name = "FLAC", Extension = "flac", Category = FormatCategory.Popular,
            Description = "Lossless and compressed. The standard for archiving music.",
            Codec = "flac", Muxer = "flac", Lossless = true, SupportsCoverArt = true,
            Presets =
            [
                new("Level 5 · balanced (recommended)", ["-compression_level", "5"]),
                new("Level 8 · smallest files", ["-compression_level", "8"]),
                new("Level 0 · fastest", ["-compression_level", "0"]),
            ],
        },
        new()
        {
            Id = "wav", Name = "WAV", Extension = "wav", Category = FormatCategory.Popular,
            Description = "Uncompressed PCM. Universal for editing, large files.",
            Codec = AudioFormat.AutoPcmLittleEndian, Muxer = "wav", ExtraArgs = ["-rf64", "auto"],
            Presets = PcmLePresets, Lossless = true,
        },
        new()
        {
            Id = "opus", Name = "Opus", Extension = "opus", Category = FormatCategory.Popular,
            Description = "The most efficient modern codec. Great at low bitrates.",
            Codec = "libopus", Muxer = "opus", ExtraArgs = ["-vbr", "on"],
            Presets = [Kbps(256), Kbps(192), Kbps(160), Kbps(128, "recommended"), Kbps(96), Kbps(64), Kbps(48), Kbps(32, "voice")],
            DefaultPreset = 3, SampleRates = [8000, 12000, 16000, 24000, 48000],
            ChannelLayouts = "mono|stereo|3.0|quad|5.0|5.1|6.1|7.1",
        },
        new()
        {
            Id = "ogg", Name = "Ogg Vorbis", Extension = "ogg", Category = FormatCategory.Popular,
            Description = "Open, royalty-free lossy codec used by games and Spotify.",
            Codec = "libvorbis", Muxer = "ogg",
            Presets =
            [
                new("Quality 10 · ~500 kbps", ["-q:a", "10"]),
                new("Quality 8 · ~256 kbps", ["-q:a", "8"]),
                new("Quality 6 · ~192 kbps (recommended)", ["-q:a", "6"]),
                new("Quality 5 · ~160 kbps", ["-q:a", "5"]),
                new("Quality 4 · ~128 kbps", ["-q:a", "4"]),
                new("Quality 2 · ~96 kbps", ["-q:a", "2"]),
                new("Quality 0 · ~64 kbps", ["-q:a", "0"]),
            ],
            DefaultPreset = 2,
        },
        new()
        {
            Id = "alac", Name = "Apple Lossless (ALAC)", Extension = "m4a", Category = FormatCategory.Popular,
            Description = "Lossless audio that plays in Apple Music and on iPhone.",
            Codec = "alac", Muxer = "ipod", ExtraArgs = ["-movflags", "+faststart"],
            Presets = [new("Lossless", [])], Lossless = true, SupportsCoverArt = true,
        },
        new()
        {
            Id = "wma", Name = "Windows Media Audio", Extension = "wma", Category = FormatCategory.Popular,
            Description = "WMA v2 for older Windows devices and players.",
            Codec = "wmav2", Muxer = "asf",
            Presets = [Kbps(256), Kbps(192, "recommended"), Kbps(160), Kbps(128), Kbps(96), Kbps(64)],
            DefaultPreset = 1, SampleRates = [8000, 11025, 16000, 22050, 32000, 44100, 48000], MaxChannels = 2,
        },
        new()
        {
            Id = "m4b", Name = "Audiobook (M4B)", Extension = "m4b", Category = FormatCategory.Popular,
            Description = "AAC audiobook that remembers your place in Apple Books.",
            Codec = "aac", Muxer = "ipod", ExtraArgs = ["-movflags", "+faststart"],
            Presets = [Kbps(128), Kbps(96), Kbps(64, "recommended"), Kbps(48), Kbps(32)],
            DefaultPreset = 2, SampleRates = AacRates, SupportsCoverArt = true,
        },

        // ---------- Lossless ----------
        new()
        {
            Id = "wavpack", Name = "WavPack", Extension = "wv", Category = FormatCategory.Lossless,
            Description = "Lossless with strong compression and hi-res support.",
            Codec = "wavpack", Muxer = "wv", Lossless = true,
            Presets =
            [
                new("High compression (recommended)", ["-compression_level", "3"]),
                new("Normal", ["-compression_level", "1"]),
                new("Extra high · slowest", ["-compression_level", "8"]),
            ],
        },
        new()
        {
            Id = "tta", Name = "True Audio (TTA)", Extension = "tta", Category = FormatCategory.Lossless,
            Description = "Simple, fast lossless codec.",
            Codec = "tta", Muxer = "tta", Lossless = true, Presets = [new("Lossless", [])],
        },
        new()
        {
            Id = "mka", Name = "Matroska Audio (FLAC)", Extension = "mka", Category = FormatCategory.Lossless,
            Description = "FLAC inside a Matroska container.",
            Codec = "flac", Muxer = "matroska", Lossless = true,
            Presets = [new("Level 5 (recommended)", ["-compression_level", "5"]), new("Level 8 · smallest", ["-compression_level", "8"])],
        },

        // ---------- Uncompressed ----------
        new()
        {
            Id = "aiff", Name = "AIFF", Extension = "aiff", Category = FormatCategory.Uncompressed,
            Description = "Apple's uncompressed PCM format, used by Logic and GarageBand.",
            Codec = AudioFormat.AutoPcmBigEndian, Muxer = "aiff", Lossless = true,
            Presets =
            [
                new("Match source bit depth", [], AudioFormat.AutoPcmBigEndian),
                Pcm("16-bit PCM (CD quality)", "pcm_s16be"),
                Pcm("24-bit PCM", "pcm_s24be"),
                Pcm("32-bit PCM", "pcm_s32be"),
            ],
        },
        new()
        {
            Id = "w64", Name = "Sony Wave64", Extension = "w64", Category = FormatCategory.Uncompressed,
            Description = "WAV variant without the 4 GB size limit.",
            Codec = AudioFormat.AutoPcmLittleEndian, Muxer = "w64", Presets = PcmLePresets, Lossless = true,
        },
        new()
        {
            Id = "caf", Name = "Core Audio Format", Extension = "caf", Category = FormatCategory.Uncompressed,
            Description = "Apple container used in Xcode and iOS development.",
            Codec = "alac", Muxer = "caf", Lossless = true,
            Presets = [new("ALAC (lossless, compressed)", [], "alac"), Pcm("16-bit PCM", "pcm_s16le"), Pcm("24-bit PCM", "pcm_s24le")],
        },
        new()
        {
            Id = "au", Name = "Sun AU", Extension = "au", Category = FormatCategory.Uncompressed,
            Description = "Unix and Java audio format.",
            Codec = "pcm_s16be", Muxer = "au",
            Presets = [Pcm("16-bit PCM", "pcm_s16be"), Pcm("24-bit PCM", "pcm_s24be"), Pcm("μ-law 8-bit", "pcm_mulaw"), Pcm("A-law 8-bit", "pcm_alaw")],
        },
        new()
        {
            Id = "voc", Name = "Creative Voice", Extension = "voc", Category = FormatCategory.Uncompressed,
            Description = "Sound Blaster-era format for DOS games.",
            Codec = "pcm_u8", Muxer = "voc", MaxChannels = 2,
            Presets = [Pcm("8-bit PCM", "pcm_u8"), Pcm("16-bit PCM", "pcm_s16le")],
        },

        // ---------- Surround & cinema ----------
        new()
        {
            Id = "ac3", Name = "Dolby Digital (AC-3)", Extension = "ac3", Category = FormatCategory.Surround,
            Description = "5.1 surround for DVDs and home theater.",
            Codec = "ac3", Muxer = "ac3",
            Presets = [Kbps(640), Kbps(448, "recommended"), Kbps(384), Kbps(256), Kbps(192)],
            DefaultPreset = 1, SampleRates = DolbyRates, MaxChannels = 6,
        },
        new()
        {
            Id = "eac3", Name = "Dolby Digital Plus (E-AC-3)", Extension = "eac3", Category = FormatCategory.Surround,
            Description = "Streaming surround used by Netflix and Blu-ray.",
            Codec = "eac3", Muxer = "eac3",
            Presets = [Kbps(1024), Kbps(768), Kbps(640, "recommended"), Kbps(448), Kbps(256), Kbps(192)],
            DefaultPreset = 2, SampleRates = DolbyRates, MaxChannels = 6,
        },
        new()
        {
            Id = "dts", Name = "DTS", Extension = "dts", Category = FormatCategory.Surround,
            Description = "DTS Coherent Acoustics surround (experimental encoder).",
            Codec = "dca", Muxer = "dts", ExtraArgs = ["-strict", "-2"], Experimental = true,
            Presets = [Kbps(1536), Kbps(768, "recommended"), Kbps(384)],
            DefaultPreset = 1, SampleRates = DolbyRates, MaxChannels = 6,
            ChannelLayouts = "mono|stereo|5.0|5.1",
        },
        new()
        {
            Id = "truehd", Name = "Dolby TrueHD", Extension = "thd", Category = FormatCategory.Surround,
            Description = "Lossless Blu-ray surround (experimental encoder).",
            Codec = "truehd", Muxer = "truehd", ExtraArgs = ["-strict", "-2"], Experimental = true, Lossless = true,
            Presets = [new("Lossless", [])], SampleRates = [44100, 48000, 88200, 96000, 176400, 192000],
            ChannelLayouts = "stereo|5.1|7.1",
        },
        new()
        {
            Id = "mlp", Name = "Meridian Lossless (MLP)", Extension = "mlp", Category = FormatCategory.Surround,
            Description = "Lossless DVD-Audio format (experimental encoder).",
            Codec = "mlp", Muxer = "mlp", ExtraArgs = ["-strict", "-2"], Experimental = true, Lossless = true,
            Presets = [new("Lossless", [])], SampleRates = [44100, 48000, 88200, 96000, 176400, 192000],
            ChannelLayouts = "mono|stereo|2.1|3.0|4.0|5.0|5.1",
        },

        // ---------- Bluetooth ----------
        new()
        {
            Id = "aptx", Name = "aptX", Extension = "aptx", Category = FormatCategory.Bluetooth,
            Description = "Raw aptX stream, as sent to Bluetooth headphones.",
            Codec = "aptx", Muxer = "aptx", FixedChannels = 2,
            Presets = [new("Standard", [])], SampleRates = [16000, 32000, 44100, 48000],
        },
        new()
        {
            Id = "aptxhd", Name = "aptX HD", Extension = "aptxhd", Category = FormatCategory.Bluetooth,
            Description = "Raw 24-bit aptX HD stream.",
            Codec = "aptx_hd", Muxer = "aptx_hd", FixedChannels = 2,
            Presets = [new("Standard", [])], SampleRates = [16000, 32000, 44100, 48000],
        },
        new()
        {
            Id = "sbc", Name = "SBC", Extension = "sbc", Category = FormatCategory.Bluetooth,
            Description = "The baseline Bluetooth A2DP codec.",
            Codec = "sbc", Muxer = "sbc", MaxChannels = 2,
            Presets = [Kbps(328, "high"), Kbps(229, "medium"), Kbps(127, "low")],
            SampleRates = [16000, 32000, 44100, 48000],
        },
        new()
        {
            Id = "lc3", Name = "LC3", Extension = "lc3", Category = FormatCategory.Bluetooth,
            Description = "Bluetooth LE Audio codec.",
            Codec = "liblc3", Muxer = "lc3",
            Presets = [Kbps(192), Kbps(128, "recommended"), Kbps(96), Kbps(64), Kbps(32)],
            DefaultPreset = 1, SampleRates = [8000, 16000, 24000, 32000, 48000], MaxChannels = 2,
        },

        // ---------- Voice & telephony ----------
        new()
        {
            Id = "amrnb", Name = "AMR Narrowband", Extension = "amr", Category = FormatCategory.Voice,
            Description = "Mobile phone voice recordings.",
            Codec = "libopencore_amrnb", Muxer = "amr",
            Presets =
            [
                new("12.2 kbps (best)", ["-b:a", "12.2k"]), new("10.2 kbps", ["-b:a", "10.2k"]),
                new("7.95 kbps", ["-b:a", "7.95k"]), new("5.9 kbps", ["-b:a", "5.9k"]), new("4.75 kbps", ["-b:a", "4.75k"]),
            ],
            SampleRates = [8000], FixedChannels = 1,
        },
        new()
        {
            Id = "amrwb", Name = "AMR Wideband", Extension = "awb", Category = FormatCategory.Voice,
            Description = "HD Voice recordings.",
            Codec = "libvo_amrwbenc", Muxer = "amr",
            Presets =
            [
                new("23.85 kbps (best)", ["-b:a", "23.85k"]), new("19.85 kbps", ["-b:a", "19.85k"]),
                new("15.85 kbps", ["-b:a", "15.85k"]), new("12.65 kbps", ["-b:a", "12.65k"]), new("6.6 kbps", ["-b:a", "6.6k"]),
            ],
            SampleRates = [16000], FixedChannels = 1,
        },
        new()
        {
            Id = "speex", Name = "Speex", Extension = "spx", Category = FormatCategory.Voice,
            Description = "Open speech codec.",
            Codec = "libspeex", Muxer = "spx",
            Presets =
            [
                new("Quality 10 (best)", ["-cbr_quality", "10"]), new("Quality 8 (recommended)", ["-cbr_quality", "8"]),
                new("Quality 5", ["-cbr_quality", "5"]), new("Quality 2", ["-cbr_quality", "2"]),
            ],
            DefaultPreset = 1, SampleRates = [8000, 16000, 32000], MaxChannels = 2,
        },
        new()
        {
            Id = "g711", Name = "WAV (G.711 telephony)", Extension = "wav", Category = FormatCategory.Voice,
            Description = "μ-law / A-law at 8 kHz for phone systems and IVR.",
            Codec = "pcm_mulaw", Muxer = "wav",
            Presets = [Pcm("μ-law (North America, Japan)", "pcm_mulaw"), Pcm("A-law (Europe)", "pcm_alaw")],
            SampleRates = [8000], FixedChannels = 1,
        },
        new()
        {
            Id = "g722", Name = "G.722", Extension = "g722", Category = FormatCategory.Voice,
            Description = "Wideband VoIP codec.",
            Codec = "adpcm_g722", Muxer = "g722", SampleRates = [16000], FixedChannels = 1,
        },
        new()
        {
            Id = "g723", Name = "G.723.1", Extension = "tco", Category = FormatCategory.Voice,
            Description = "Low-bitrate VoIP codec.",
            Codec = "g723_1", Muxer = "g723_1", Presets = [new("6.3 kbps", ["-b:a", "6300"])],
            SampleRates = [8000], FixedChannels = 1,
        },
        new()
        {
            Id = "gsm", Name = "GSM 06.10", Extension = "gsm", Category = FormatCategory.Voice,
            Description = "Classic mobile and voicemail codec.",
            Codec = "libgsm", Muxer = "gsm", SampleRates = [8000], FixedChannels = 1,
        },
        new()
        {
            Id = "ilbc", Name = "iLBC", Extension = "lbc", Category = FormatCategory.Voice,
            Description = "Internet Low Bitrate Codec for VoIP.",
            Codec = "libilbc", Muxer = "ilbc",
            Presets = [new("30 ms frames · 13.3 kbps", ["-mode", "30"]), new("20 ms frames · 15.2 kbps", ["-mode", "20"])],
            SampleRates = [8000], FixedChannels = 1,
        },
        new()
        {
            Id = "codec2", Name = "Codec 2", Extension = "c2", Category = FormatCategory.Voice,
            Description = "Ultra-low-bitrate speech for ham radio.",
            Codec = "libcodec2", Muxer = "codec2",
            Presets = [new("3200 bps", ["-mode", "3200"]), new("2400 bps", ["-mode", "2400"]), new("1600 bps", ["-mode", "1600"]), new("1200 bps", ["-mode", "1200"])],
            SampleRates = [8000], FixedChannels = 1,
        },

        // ---------- Legacy & specialty ----------
        new()
        {
            Id = "mp2", Name = "MPEG Layer II (MP2)", Extension = "mp2", Category = FormatCategory.Specialty,
            Description = "Broadcast radio and DVB audio.",
            Codec = "mp2", Muxer = "mp2",
            Presets = [Kbps(384), Kbps(320), Kbps(256, "recommended"), Kbps(192), Kbps(128)],
            DefaultPreset = 2, SampleRates = [16000, 22050, 24000, 32000, 44100, 48000], MaxChannels = 2,
            // Below 32 kHz MP2 switches to MPEG-2 LSF, which tops out at 160 kbps.
            MaxKbps = (rate, _) => rate < 32000 ? 160 : 384,
        },
        new()
        {
            Id = "webm", Name = "WebM Audio (Opus)", Extension = "webm", Category = FormatCategory.Specialty,
            Description = "Opus in WebM, for the web.",
            Codec = "libopus", Muxer = "webm",
            Presets = [Kbps(192), Kbps(128, "recommended"), Kbps(96), Kbps(64)],
            DefaultPreset = 1, SampleRates = [8000, 12000, 16000, 24000, 48000],
            ChannelLayouts = "mono|stereo|3.0|quad|5.0|5.1|6.1|7.1",
        },
        new()
        {
            Id = "adpcm", Name = "WAV (ADPCM)", Extension = "wav", Category = FormatCategory.Specialty,
            Description = "4:1 compressed WAV for games and embedded devices.",
            Codec = "adpcm_ima_wav", Muxer = "wav", MaxChannels = 2,
            Presets = [Pcm("IMA ADPCM", "adpcm_ima_wav"), Pcm("Microsoft ADPCM", "adpcm_ms")],
        },
        new()
        {
            Id = "adx", Name = "CRI ADX", Extension = "adx", Category = FormatCategory.Specialty,
            Description = "ADPCM format used in Sega and console games.",
            Codec = "adpcm_adx", Muxer = "adx", MaxChannels = 2,
        },
        new()
        {
            Id = "ra", Name = "RealAudio 1.0", Extension = "ra", Category = FormatCategory.Specialty,
            Description = "Retro 14.4 kbps RealAudio.",
            Codec = "real_144", Muxer = "rm", SampleRates = [8000], FixedChannels = 1,
        },
        new()
        {
            Id = "dfpwm", Name = "DFPWM", Extension = "dfpwm", Category = FormatCategory.Specialty,
            Description = "1-bit audio for ComputerCraft speakers in Minecraft.",
            Codec = "dfpwm", Muxer = "dfpwm", SampleRates = [48000], FixedChannels = 1,
        },
    ];

    public static AudioFormat Get(string id) =>
        All.FirstOrDefault(f => f.Id == id) ?? All[0];
}
