#!/usr/bin/env bash
# Builds WinAudio's audio-only FFmpeg for Windows x64. Runs inside the Docker image from ./Dockerfile;
# start it with build.ps1. Mounts: /src (this folder), /cache (downloads), /work (scratch), /out (result).
#
# Licensing: built with --enable-version3 and without --enable-gpl, so the result is LGPL v3.
# Every external library below is LGPL, BSD, Apache 2.0 or similarly permissive.
set -euo pipefail

HOST=x86_64-w64-mingw32
PREFIX=/work/deps
CACHE=/cache
SRC=/work/src
OUT=/out/win-x64
JOBS=$(nproc)

# name | version | url | sha256
SOURCES=(
  "ffmpeg|8.1.2|https://ffmpeg.org/releases/ffmpeg-8.1.2.tar.xz|464beb5e7bf0c311e68b45ae2f04e9cc2af88851abb4082231742a74d97b524c"
  "zlib|1.3.1|https://zlib.net/fossils/zlib-1.3.1.tar.gz|9a93b2b7dfdac77ceba5a558a580e74667dd6fede4585b91eefb60f03b72df23"
  "lame|3.100|https://downloads.sourceforge.net/project/lame/lame/3.100/lame-3.100.tar.gz|ddfe36cab873794038ae2c1210557ad34857a4b6bdc515785d1da9e175b1da1e"
  "libogg|1.3.5|https://downloads.xiph.org/releases/ogg/libogg-1.3.5.tar.xz|c4d91be36fc8e54deae7575241e03f4211eb102afb3fc0775fbbc1b740016705"
  "libvorbis|1.3.7|https://downloads.xiph.org/releases/vorbis/libvorbis-1.3.7.tar.xz|b33cc4934322bcbf6efcbacf49e3ca01aadbea4114ec9589d1b1e9d20f72954b"
  "opus|1.5.2|https://downloads.xiph.org/releases/opus/opus-1.5.2.tar.gz|65c1d2f78b9f2fb20082c38cbe47c951ad5839345876e46941612ee87f9a7ce1"
  "speex|1.2.1|https://downloads.xiph.org/releases/speex/speex-1.2.1.tar.gz|4b44d4f2b38a370a2d98a78329fefc56a0cf93d1c1be70029217baae6628feea"
  "opencore-amr|0.1.6|https://downloads.sourceforge.net/project/opencore-amr/opencore-amr/opencore-amr-0.1.6.tar.gz|483eb4061088e2b34b358e47540b5d495a96cd468e361050fae615b1809dc4a1"
  "vo-amrwbenc|0.1.3|https://downloads.sourceforge.net/project/opencore-amr/vo-amrwbenc/vo-amrwbenc-0.1.3.tar.gz|5652b391e0f0e296417b841b02987d3fd33e6c0af342c69542cbb016a71d9d4e"
  "gsm|1.0.22|https://www.quut.com/gsm/gsm-1.0.22.tar.gz|f0072e91f6bb85a878b2f6dbf4a0b7c850c4deb8049d554c65340b3bf69df0ac"
  "codec2|1.2.0|https://github.com/drowe67/codec2/archive/refs/tags/1.2.0.tar.gz|cbccae52b2c2ecc5d2757e407da567eb681241ff8dadce39d779a7219dbcf449"
  "liblc3|1.1.3|https://github.com/google/liblc3/archive/refs/tags/v1.1.3.tar.gz|276752ff54ce6a77d54ec133397b9d7e71f90caf3d9afa32d8b0e891b8ecb8af"
  "libilbc|3.0.4|https://github.com/TimothyGu/libilbc/releases/download/v3.0.4/libilbc-3.0.4.tar.gz|6820081a5fc58f86c119890f62cac53f957adb40d580761947a0871cea5e728f"
)

log() { printf '\n\033[1;36m==> %s\033[0m\n' "$*" >&2; }

field() { local IFS='|'; read -r -a f <<<"$1"; echo "${f[$2]:-}"; }
entry() { for s in "${SOURCES[@]}"; do [[ $(field "$s" 0) == "$1" ]] && { echo "$s"; return; }; done; echo "unknown source $1" >&2; exit 1; }
version() { field "$(entry "$1")" 1; }

# Downloads a source archive into the cache (once) and checks its SHA-256.
fetch() {
  local e; e=$(entry "$1")
  local version url sha file
  version=$(field "$e" 1); url=$(field "$e" 2); sha=$(field "$e" 3)
  file="$CACHE/$1-$version.tar.${url##*.tar.}"
  if [[ ! -s $file ]]; then
    log "Downloading $1 $version"
    curl -fL --retry 3 -o "$file.tmp" "$url"
    mv "$file.tmp" "$file"
  fi
  local actual; actual=$(sha256sum "$file" | cut -d' ' -f1)
  if [[ -n $sha && $sha != "$actual" ]]; then
    echo "SHA-256 mismatch for $file: expected $sha, got $actual" >&2; exit 1
  fi
  [[ -z $sha ]] && echo "NOTE: $1 $version is not pinned yet; sha256 $actual" >&2
  echo "$1|$version|$url|$actual" >> /work/sources.lock
  echo "$file"
}

# Unpacks a fresh copy of a source into $SRC/<name> and cds into it.
unpack() {
  local file; file=$(fetch "$1")
  rm -rf "${SRC:?}/$1"; mkdir -p "$SRC/$1"
  tar -xf "$file" -C "$SRC/$1" --strip-components=1
  cd "$SRC/$1"
}

done_marker() { [[ -f $PREFIX/.done-$1 ]]; }
mark_done() { touch "$PREFIX/.done-$1"; }

autotools_build() { # name, extra configure args...
  local name=$1; shift
  done_marker "$name" && return
  log "Building $name"
  unpack "$name"
  ./configure --host=$HOST --prefix=$PREFIX --enable-static --disable-shared "$@"
  make -j"$JOBS"
  make install
  mark_done "$name"
}

cmake_cross() { # source dir, build dir, extra args...
  local src=$1 build=$2; shift 2
  cmake -S "$src" -B "$build" -G Ninja \
    -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_SYSTEM_PROCESSOR=x86_64 \
    -DCMAKE_C_COMPILER=$HOST-gcc -DCMAKE_CXX_COMPILER=$HOST-g++ -DCMAKE_RC_COMPILER=$HOST-windres \
    -DCMAKE_FIND_ROOT_PATH="/usr/$HOST;$PREFIX" \
    -DCMAKE_FIND_ROOT_PATH_MODE_PROGRAM=NEVER -DCMAKE_FIND_ROOT_PATH_MODE_LIBRARY=ONLY -DCMAKE_FIND_ROOT_PATH_MODE_INCLUDE=ONLY \
    -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=$PREFIX -DBUILD_SHARED_LIBS=OFF "$@"
}

mkdir -p "$PREFIX/lib/pkgconfig" "$PREFIX/include" "$SRC" "$CACHE"
: > /work/sources.lock
export PKG_CONFIG_LIBDIR=$PREFIX/lib/pkgconfig
export PKG_CONFIG_PATH=
export CPPFLAGS="-I$PREFIX/include"
export LDFLAGS="-L$PREFIX/lib"
export CFLAGS="-O2"
export CXXFLAGS="-O2"

# Fetch and verify everything first, so the source list is complete even when libraries are already built.
for s in "${SOURCES[@]}"; do fetch "$(field "$s" 0)" > /dev/null; done

# ---------------- Dependencies ----------------

if ! done_marker zlib; then
  log "Building zlib"
  unpack zlib
  make -f win32/Makefile.gcc PREFIX=$HOST- libz.a -j"$JOBS"
  install -m644 libz.a "$PREFIX/lib/"
  install -m644 zlib.h zconf.h "$PREFIX/include/"
  mark_done zlib
fi

autotools_build lame --disable-frontend --disable-decoder --disable-gtktest
autotools_build libogg
autotools_build libvorbis --disable-docs --disable-examples --disable-oggtest
autotools_build opus --disable-doc --disable-extra-programs --disable-stack-protector
autotools_build speex --disable-binaries
autotools_build opencore-amr --disable-examples
autotools_build vo-amrwbenc

if ! done_marker gsm; then
  log "Building gsm"
  unpack gsm
  make -j"$JOBS" CC="$HOST-gcc" AR="$HOST-ar" RANLIB="$HOST-ranlib" WAV49=-DWAV49 lib/libgsm.a
  install -Dm644 lib/libgsm.a "$PREFIX/lib/libgsm.a"
  install -Dm644 inc/gsm.h "$PREFIX/include/gsm/gsm.h"
  mark_done gsm
fi

if ! done_marker codec2; then
  log "Building codec2"
  unpack codec2
  # codec2 generates its codebooks with a tool that must run on the build machine.
  cmake -S . -B build-native -G Ninja -DCMAKE_BUILD_TYPE=Release -DUNITTEST=OFF
  cmake --build build-native --target generate_codebook
  cmake_cross . build-win -DUNITTEST=OFF -DINSTALL_EXAMPLES=OFF \
    -DIMPORT_EXECUTABLES="$PWD/build-native/ImportExecutables.cmake"
  cmake --build build-win --target codec2
  install -Dm644 build-win/src/libcodec2.a "$PREFIX/lib/libcodec2.a"
  mkdir -p "$PREFIX/include/codec2"
  cp src/*.h "$PREFIX/include/codec2/"
  cp build-win/codec2/version.h "$PREFIX/include/codec2/" 2>/dev/null || find build-win -name version.h -exec cp {} "$PREFIX/include/codec2/" \;
  mark_done codec2
fi

# Speex and Codec 2 both export lpc_to_lsp/lsp_to_lpc. Both end up in avcodec.dll, so give Codec 2's
# copies (definitions and its internal calls) their own names.
if ! done_marker codec2-symbols; then
  log "Renaming clashing Codec 2 symbols"
  $HOST-objcopy \
    --redefine-sym lpc_to_lsp=codec2_lpc_to_lsp \
    --redefine-sym lsp_to_lpc=codec2_lsp_to_lpc \
    "$PREFIX/lib/libcodec2.a"
  mark_done codec2-symbols
fi

if ! done_marker liblc3; then
  log "Building liblc3"
  unpack liblc3
  cat > cross.txt <<EOF
[binaries]
c = '$HOST-gcc'
cpp = '$HOST-g++'
ar = '$HOST-ar'
strip = '$HOST-strip'
windres = '$HOST-windres'
pkg-config = 'pkg-config'
[host_machine]
system = 'windows'
cpu_family = 'x86_64'
cpu = 'x86_64'
endian = 'little'
EOF
  meson setup build --cross-file cross.txt --prefix "$PREFIX" --libdir lib --default-library static --buildtype release
  ninja -C build install
  mark_done liblc3
fi

if ! done_marker libilbc; then
  log "Building libilbc"
  unpack libilbc
  cmake_cross . build-win
  cmake --build build-win
  cmake --install build-win
  mark_done libilbc
fi

# ---------------- FFmpeg ----------------

# Every native audio decoder, plus the two decoders that need our libraries, plus
# the image decoders needed to read album art sizes when copying it.
DECODERS="eightsvx_exp eightsvx_fib aac aac_fixed aac_latm ac3 ac3_fixed acelp_kelvin adpcm_4xm adpcm_adx adpcm_afc
adpcm_agm adpcm_aica adpcm_argo adpcm_circus adpcm_ct adpcm_dtk adpcm_ea adpcm_ea_maxis_xa adpcm_ea_r1 adpcm_ea_r2
adpcm_ea_r3 adpcm_ea_xas adpcm_g722 adpcm_g726 adpcm_g726le adpcm_ima_acorn adpcm_ima_alp adpcm_ima_amv adpcm_ima_apc
adpcm_ima_apm adpcm_ima_cunning adpcm_ima_dat4 adpcm_ima_dk3 adpcm_ima_dk4 adpcm_ima_ea_eacs adpcm_ima_ea_sead
adpcm_ima_escape adpcm_ima_hvqm2 adpcm_ima_hvqm4 adpcm_ima_iss adpcm_ima_magix adpcm_ima_moflex adpcm_ima_mtf
adpcm_ima_oki adpcm_ima_pda adpcm_ima_qt adpcm_ima_rad adpcm_ima_smjpeg adpcm_ima_ssi adpcm_ima_wav adpcm_ima_ws
adpcm_ima_xbox adpcm_ms adpcm_mtaf adpcm_n64 adpcm_psx adpcm_psxc adpcm_sanyo adpcm_sbpro_2 adpcm_sbpro_3 adpcm_sbpro_4
adpcm_swf adpcm_thp adpcm_thp_le adpcm_vima adpcm_xa adpcm_xmd adpcm_yamaha adpcm_zork ahx alac amrnb amrwb anull apac
ape aptx aptx_hd atrac1 atrac3 atrac3al atrac3p atrac3pal atrac9 on2avc binkaudio_dct binkaudio_rdft bmv_audio
bonk cbd2_dpcm comfortnoise cook derf_dpcm dfpwm dolby_e dsd_lsbf dsd_lsbf_planar dsd_msbf dsd_msbf_planar
dsicinaudio dss_sp dst dca dvaudio eac3 evrc fastaudio flac ftr g723_1 g728 g729 gremlin_dpcm gsm gsm_ms hca hcom iac
ilbc imc interplay_dpcm interplay_acm mace3 mace6 metasound misc4 mlp mp1 mp1float mp2 mp2float mp3float mp3
mp3adufloat mp3adu mp3on4float mp3on4 als msnsiren mpc7 mpc8 nellymoser opus osq paf_audio pcm_alaw pcm_bluray
pcm_dvd pcm_f16le pcm_f24le pcm_f32be pcm_f32le pcm_f64be pcm_f64le pcm_lxf pcm_mulaw pcm_s16be pcm_s16be_planar
pcm_s16le pcm_s16le_planar pcm_s24be pcm_s24daud pcm_s24le pcm_s24le_planar pcm_s32be pcm_s32le pcm_s32le_planar
pcm_s64be pcm_s64le pcm_s8 pcm_s8_planar pcm_sga pcm_u16be pcm_u16le pcm_u24be pcm_u24le pcm_u32be pcm_u32le pcm_u8
pcm_vidc qcelp qdm2 qdmc qoa ra_144 ra_288 ralf rka roq_dpcm s302m sbc sdx2_dpcm shorten sipr siren smackaud
sol_dpcm sonic speex tak truehd truespeech tta twinvq vmdaudio vorbis wady_dpcm wavarc ffwavesynth wavpack ws_snd1
wmalossless wmapro wmav1 wmav2 wmavoice xan_dpcm xma1 xma2
libcodec2 liblc3
mjpeg png bmp"

# Exactly the encoders WinAudio's format catalog uses.
ENCODERS="libmp3lame aac flac alac wavpack tta libopus libvorbis wmav2 ac3 eac3 dca truehd mlp mp2
aptx aptx_hd sbc liblc3 libopencore_amrnb libvo_amrwbenc libspeex libgsm libilbc libcodec2 adpcm_g722 g723_1
adpcm_ima_wav adpcm_ms adpcm_adx ra_144 dfpwm
pcm_u8 pcm_s16le pcm_s24le pcm_s32le pcm_f32le pcm_f64le pcm_s16be pcm_s24be pcm_s32be pcm_mulaw pcm_alaw"

MUXERS="mp3 ipod mp4 flac wav w64 aiff caf au voc opus ogg spx webm matroska asf wv tta ac3 eac3 dts truehd mlp mp2
aptx aptx_hd sbc lc3 amr g722 g723_1 gsm ilbc codec2 adx rm dfpwm null"

FILTERS="aresample aformat anull loudnorm volume pan atrim asetnsamples aformat"

join() { tr -s ' \n' ',' <<<"$1" | sed 's/^,//; s/,$//'; }

log "Building FFmpeg $(version ffmpeg)"
unpack ffmpeg

# configure silently ignores names it doesn't know, which would quietly drop a format. Fail instead.
check_names() { # kind (decoders|encoders|muxers|filters), names
  local kind=$1 known bad=()
  known=$(./configure --list-$kind | tr -s ' \t' '\n')
  for n in $2; do grep -qx "$n" <<<"$known" || bad+=("$n"); done
  if ((${#bad[@]})); then echo "ERROR: unknown $kind: ${bad[*]}" >&2; exit 1; fi
}
check_names decoders "$DECODERS"
check_names encoders "$ENCODERS"
check_names muxers "$MUXERS"
check_names filters "$FILTERS"

./configure \
  --prefix=/work/ffmpeg-install \
  --target-os=mingw32 --arch=x86_64 --cross-prefix=$HOST- \
  --pkg-config=pkg-config --pkg-config-flags=--static \
  --extra-cflags="-I$PREFIX/include -O2" \
  --extra-cxxflags="-I$PREFIX/include -O2" \
  --extra-ldflags="-L$PREFIX/lib -static-libgcc -static-libstdc++" \
  --extra-libs="-Wl,-Bstatic -lstdc++ -lwinpthread -Wl,-Bdynamic" \
  --enable-shared --disable-static \
  --enable-version3 \
  --disable-debug --disable-doc --disable-ffplay --disable-avdevice \
  --disable-autodetect --disable-everything --disable-network \
  --enable-zlib \
  --enable-libmp3lame --enable-libopus --enable-libvorbis --enable-libspeex \
  --enable-libopencore-amrnb --enable-libvo-amrwbenc --enable-libgsm \
  --enable-libilbc --enable-libcodec2 --enable-liblc3 \
  --enable-protocol=file,pipe \
  --enable-demuxers --enable-parsers --enable-bsfs \
  --enable-decoder="$(join "$DECODERS")" \
  --enable-encoder="$(join "$ENCODERS")" \
  --enable-muxer="$(join "$MUXERS")" \
  --enable-filter="$(join "$FILTERS")" \
  | tee /work/ffmpeg-configure.txt

make -j"$JOBS"
rm -rf /work/ffmpeg-install
make install

# ---------------- Collect the result ----------------

log "Collecting output"
rm -rf "$OUT"; mkdir -p "$OUT/licenses"
cp /work/ffmpeg-install/bin/ffmpeg.exe /work/ffmpeg-install/bin/ffprobe.exe /work/ffmpeg-install/bin/*.dll "$OUT/"
$HOST-strip --strip-unneeded "$OUT"/*.exe "$OUT"/*.dll

cp COPYING.LGPLv3 "$OUT/licenses/FFmpeg-LGPLv3.txt"
cp LICENSE.md "$OUT/licenses/FFmpeg-LICENSE.md"
copy_license() { # name, file in the unpacked source
  local f="$SRC/$1/$2"
  if [[ -f $f ]]; then cp "$f" "$OUT/licenses/$1-${2//\//-}.txt"; else echo "WARNING: no license file $f" >&2; fi
}
copy_license zlib LICENSE
copy_license lame COPYING
copy_license libogg COPYING
copy_license libvorbis COPYING
copy_license opus COPYING
copy_license speex COPYING
copy_license opencore-amr LICENSE
copy_license vo-amrwbenc COPYING
copy_license gsm COPYRIGHT
copy_license codec2 COPYING
copy_license liblc3 LICENSE
copy_license libilbc COPYING
copy_license libilbc abseil-cpp/LICENSE

{
  echo "WinAudio FFmpeg build (Windows x64, LGPL v3)"
  echo "Built: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo
  echo "Sources (name | version | url | sha256):"
  sort -u /work/sources.lock
  echo
  ./ffbuild/version.sh . 2>/dev/null || true
  echo "Configuration:"
  grep -m1 '^FFMPEG_CONFIGURATION' config.h 2>/dev/null || sed -n 's/^#define FFMPEG_CONFIGURATION //p' config.h
  echo
  echo "Build scripts: build/ffmpeg in the WinAudio repository."
} > "$OUT/BUILDINFO.txt"

log "Checking DLL imports (should list only Windows system DLLs and FFmpeg's own)"
for f in "$OUT"/*.exe "$OUT"/*.dll; do
  $HOST-objdump -p "$f" | sed -n 's/^\s*DLL Name: //p'
done | sort -u | tee /work/imports.txt
if grep -iqE 'libwinpthread|libgcc|libstdc' /work/imports.txt; then
  echo "ERROR: the build depends on a MinGW runtime DLL that isn't part of Windows." >&2; exit 1
fi

# Keep the exact source archives next to the build: LGPL requires offering them with the binaries.
mkdir -p /out/sources
cut -d'|' -f1,2 /work/sources.lock | sort -u | while IFS='|' read -r n v; do cp "$CACHE/$n-$v".tar.* /out/sources/; done

du -sh "$OUT"
log "Done"
