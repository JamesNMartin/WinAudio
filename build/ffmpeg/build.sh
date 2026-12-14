#!/usr/bin/env bash
set -euo pipefail

HOST=x86_64-w64-mingw32
PREFIX=/work/deps
CACHE=/cache
SRC=/work/src
OUT=/out/win-x64
JOBS=$(nproc)

SOURCES=(
  "ffmpeg|8.1.2|https://ffmpeg.org/releases/ffmpeg-8.1.2.tar.xz|464beb5e7bf0c311e68b45ae2f04e9cc2af88851abb4082231742a74d97b524c|https://deb.debian.org/debian/pool/main/f/ffmpeg/ffmpeg_8.1.2.orig.tar.xz"
  "zlib|1.3.1|https://zlib.net/fossils/zlib-1.3.1.tar.gz|9a93b2b7dfdac77ceba5a558a580e74667dd6fede4585b91eefb60f03b72df23|https://github.com/madler/zlib/releases/download/v1.3.1/zlib-1.3.1.tar.gz"
  "lame|3.100|https://downloads.sourceforge.net/project/lame/lame/3.100/lame-3.100.tar.gz|ddfe36cab873794038ae2c1210557ad34857a4b6bdc515785d1da9e175b1da1e|https://deb.debian.org/debian/pool/main/l/lame/lame_3.100.orig.tar.gz"
  "libogg|1.3.5|https://downloads.xiph.org/releases/ogg/libogg-1.3.5.tar.xz|c4d91be36fc8e54deae7575241e03f4211eb102afb3fc0775fbbc1b740016705|https://github.com/xiph/ogg/releases/download/v1.3.5/libogg-1.3.5.tar.xz"
  "libvorbis|1.3.7|https://downloads.xiph.org/releases/vorbis/libvorbis-1.3.7.tar.xz|b33cc4934322bcbf6efcbacf49e3ca01aadbea4114ec9589d1b1e9d20f72954b|https://github.com/xiph/vorbis/releases/download/v1.3.7/libvorbis-1.3.7.tar.xz"
  "opus|1.5.2|https://downloads.xiph.org/releases/opus/opus-1.5.2.tar.gz|65c1d2f78b9f2fb20082c38cbe47c951ad5839345876e46941612ee87f9a7ce1|https://github.com/xiph/opus/releases/download/v1.5.2/opus-1.5.2.tar.gz"
  "speex|1.2.1|https://downloads.xiph.org/releases/speex/speex-1.2.1.tar.gz|4b44d4f2b38a370a2d98a78329fefc56a0cf93d1c1be70029217baae6628feea|https://deb.debian.org/debian/pool/main/s/speex/speex_1.2.1.orig.tar.gz"
  "opencore-amr|0.1.6|https://downloads.sourceforge.net/project/opencore-amr/opencore-amr/opencore-amr-0.1.6.tar.gz|483eb4061088e2b34b358e47540b5d495a96cd468e361050fae615b1809dc4a1|https://deb.debian.org/debian/pool/main/o/opencore-amr/opencore-amr_0.1.6.orig.tar.gz"
  "vo-amrwbenc|0.1.3|https://downloads.sourceforge.net/project/opencore-amr/vo-amrwbenc/vo-amrwbenc-0.1.3.tar.gz|5652b391e0f0e296417b841b02987d3fd33e6c0af342c69542cbb016a71d9d4e|https://deb.debian.org/debian/pool/main/v/vo-amrwbenc/vo-amrwbenc_0.1.3.orig.tar.gz"
  "gsm|1.0.22|https://www.quut.com/gsm/gsm-1.0.22.tar.gz|f0072e91f6bb85a878b2f6dbf4a0b7c850c4deb8049d554c65340b3bf69df0ac|https://deb.debian.org/debian/pool/main/libg/libgsm/libgsm_1.0.22.orig.tar.gz"
  "codec2|1.2.0|https://github.com/drowe67/codec2/archive/refs/tags/1.2.0.tar.gz|cbccae52b2c2ecc5d2757e407da567eb681241ff8dadce39d779a7219dbcf449|https://codeload.github.com/drowe67/codec2/tar.gz/refs/tags/1.2.0"
  "liblc3|1.1.3|https://github.com/google/liblc3/archive/refs/tags/v1.1.3.tar.gz|276752ff54ce6a77d54ec133397b9d7e71f90caf3d9afa32d8b0e891b8ecb8af|https://codeload.github.com/google/liblc3/tar.gz/refs/tags/v1.1.3"
  "libilbc|3.0.4|https://github.com/TimothyGu/libilbc/releases/download/v3.0.4/libilbc-3.0.4.tar.gz|6820081a5fc58f86c119890f62cac53f957adb40d580761947a0871cea5e728f"
  "x264|0.165-b35605a|https://github.com/mirror/x264/archive/b35605ace3ddf7c1a5d67a2eb553f034aef41d55.tar.gz|cd71a7515b0e9a012e1ac9b1f8415bebcaf6fc97d4db32286642ac4c0fbe24f9"
  "x265|4.1|https://download.videolan.org/pub/videolan/x265/x265_4.1.tar.gz|a31699c6a89806b74b0151e5e6a7df65de4b49050482fe5ebf8a4379d7af8f29|https://bitbucket.org/multicoreware/x265_git/downloads/x265_4.1.tar.gz"
  "svtav1|4.3.0|https://gitlab.com/AOMediaCodec/SVT-AV1/-/archive/v4.3.0/SVT-AV1-v4.3.0.tar.gz|95ce8fc2381ba707e65ac8b9b2e165915bfbe9cd4d2f7b0f58d64ce31bd98f6d"
  "libvpx|1.17.0|https://github.com/webmproject/libvpx/archive/refs/tags/v1.17.0.tar.gz|1020f184046187baa2985dbde38e0691f49c44088bca7a1842b0236c6081dc0a"
  "dav1d|1.5.5|https://downloads.videolan.org/pub/videolan/dav1d/1.5.5/dav1d-1.5.5.tar.xz|ca96b1d0ba3f01f55de7231d775892b64994ba061aaeeaaa4f662a390b3abf9e"
  "nv-codec-headers|13.1.15.0|https://github.com/FFmpeg/nv-codec-headers/releases/download/n13.1.15.0/nv-codec-headers-13.1.15.0.tar.gz|52532ceade3d5c1af62624986f13cf01b63c910576b08c0c278756c5e4b41ad0"
  "amf|1.5.3|https://github.com/GPUOpen-LibrariesAndSDKs/AMF/releases/download/v1.5.3/AMF-headers-v1.5.3.tar.gz|0f521ad98041f8001147cded4a660127f18b1c27a801a5cd691bda1fa48381be"
  "libvpl|2.17.0|https://github.com/intel/libvpl/archive/refs/tags/v2.17.0.tar.gz|4de3e2faf1e8307fb282e4a43f443191810f6a6b0a484fffa7995ba1c814c6ec"
  "freetype|2.14.3|https://download.savannah.gnu.org/releases/freetype/freetype-2.14.3.tar.xz|36bc4f1cc413335368ee656c42afca65c5a3987e8768cc28cf11ba775e785a5f|https://downloads.sourceforge.net/project/freetype/freetype2/2.14.3/freetype-2.14.3.tar.xz"
  "fribidi|1.0.18|https://github.com/fribidi/fribidi/releases/download/v1.0.18/fribidi-1.0.18.tar.xz|1de5e8073d035388b71d0b2d452b1da1f8caeea8a7702997b401fe1b6250727f"
  "harfbuzz|15.2.0|https://github.com/harfbuzz/harfbuzz/releases/download/15.2.0/harfbuzz-15.2.0.tar.xz|e2ec49090744383cdbe7df808c1cedaafba06a97be8dc4211fe546ba585f12cb"
  "libass|0.17.5|https://github.com/libass/libass/releases/download/0.17.5/libass-0.17.5.tar.xz|2dca25c0e0c837ddf00b52011b3f82cac1e4ddd3ad018227806b0c2288864acc"
  "zimg|3.0.6|https://github.com/sekrit-twc/zimg/archive/refs/tags/release-3.0.6.tar.gz|be89390f13a5c9b2388ce0f44a5e89364a20c1c57ce46d382b1fcc3967057577"
)

log() { printf '\n\033[1;36m==> %s\033[0m\n' "$*" >&2; }

field() { local IFS='|'; read -r -a f <<<"$1"; echo "${f[$2]:-}"; }
entry() { for s in "${SOURCES[@]}"; do [[ $(field "$s" 0) == "$1" ]] && { echo "$s"; return; }; done; echo "unknown source $1" >&2; exit 1; }
version() { field "$(entry "$1")" 1; }

fetch() {
  local e; e=$(entry "$1")
  local version url sha mirrors file u
  version=$(field "$e" 1); url=$(field "$e" 2); sha=$(field "$e" 3); mirrors=$(field "$e" 4)
  file="$CACHE/$1-$version.tar.${url##*.tar.}"
  if [[ -s $file && -n $sha && $(sha256sum "$file" | cut -d' ' -f1) != "$sha" ]]; then rm -f "$file"; fi
  if [[ ! -s $file ]]; then
    for u in $url $mirrors; do
      log "Downloading $1 $version from $u"
      if curl -fsSL --retry 3 -o "$file.tmp" "$u" && [[ -z $sha || $(sha256sum "$file.tmp" | cut -d' ' -f1) == "$sha" ]]; then
        mv "$file.tmp" "$file"; break
      fi
      echo "Download from $u failed or didn't match SHA-256 $sha" >&2
      rm -f "$file.tmp"
    done
    [[ -s $file ]] || { echo "Could not download $1 $version from any source" >&2; exit 1; }
  fi
  local actual; actual=$(sha256sum "$file" | cut -d' ' -f1)
  [[ -z $sha ]] && echo "NOTE: $1 $version is not pinned yet; sha256 $actual" >&2
  echo "$1|$version|$url|$actual" >> /work/sources.lock
  echo "$file"
}

unpack() {
  local file; file=$(fetch "$1")
  rm -rf "${SRC:?}/$1"; mkdir -p "$SRC/$1"
  tar -xf "$file" -C "$SRC/$1" --strip-components=1
  cd "$SRC/$1"
}

done_marker() { [[ -f $PREFIX/.done-$1 ]]; }
mark_done() { touch "$PREFIX/.done-$1"; }

autotools_build() {
  local name=$1; shift
  done_marker "$name" && return
  log "Building $name"
  unpack "$name"
  ./configure --host=$HOST --prefix=$PREFIX --enable-static --disable-shared "$@"
  make -j"$JOBS"
  make install
  mark_done "$name"
}

cmake_cross() {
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

for s in "${SOURCES[@]}"; do fetch "$(field "$s" 0)" > /dev/null; done

if ! done_marker zlib; then
  log "Building zlib"
  unpack zlib
  make -f win32/Makefile.gcc PREFIX=$HOST- libz.a -j"$JOBS"
  install -m644 libz.a "$PREFIX/lib/"
  install -m644 zlib.h zconf.h "$PREFIX/include/"
  mark_done zlib
fi
cat > "$PREFIX/lib/pkgconfig/zlib.pc" <<PC
prefix=$PREFIX
libdir=\${prefix}/lib
includedir=\${prefix}/include
Name: zlib
Description: zlib compression library
Version: $(version zlib)
Libs: -L\${libdir} -lz
Cflags: -I\${includedir}
PC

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

if ! done_marker codec2-symbols; then
  log "Renaming clashing Codec 2 symbols"
  $HOST-objcopy \
    --redefine-sym lpc_to_lsp=codec2_lpc_to_lsp \
    --redefine-sym lsp_to_lpc=codec2_lsp_to_lpc \
    "$PREFIX/lib/libcodec2.a"
  mark_done codec2-symbols
fi

cat > /work/cross.txt <<CROSS
[binaries]
c = '$HOST-gcc'
cpp = '$HOST-g++'
ar = '$HOST-ar'
strip = '$HOST-strip'
windres = '$HOST-windres'
pkg-config = 'pkg-config'
nasm = 'nasm'
[host_machine]
system = 'windows'
cpu_family = 'x86_64'
cpu = 'x86_64'
endian = 'little'
CROSS

meson_build() {
  local name=$1; shift
  done_marker "$name" && return
  log "Building $name"
  unpack "$name"
  meson setup build --cross-file /work/cross.txt --prefix "$PREFIX" --libdir lib --default-library static --buildtype release "$@"
  ninja -C build install
  mark_done "$name"
}

meson_build liblc3

if ! done_marker libilbc; then
  log "Building libilbc"
  unpack libilbc
  cmake_cross . build-win
  cmake --build build-win
  cmake --install build-win
  mark_done libilbc
fi

if ! done_marker nv-codec-headers; then
  log "Installing nv-codec-headers"
  unpack nv-codec-headers
  make PREFIX="$PREFIX" install
  mark_done nv-codec-headers
fi

if ! done_marker amf; then
  log "Installing AMF headers"
  unpack amf
  rm -rf "$PREFIX/include/AMF"
  cp -r AMF "$PREFIX/include/AMF"
  mark_done amf
fi

if ! done_marker x264; then
  log "Building x264"
  unpack x264
  ./configure --host=$HOST --cross-prefix=$HOST- --prefix=$PREFIX --enable-static --disable-cli --bit-depth=all --enable-strip
  make -j"$JOBS"
  make install
  mark_done x264
fi

if ! done_marker x265; then
  log "Building x265 (8, 10 and 12-bit)"
  unpack x265
  common=(-DENABLE_SHARED=OFF -DENABLE_CLI=OFF -DENABLE_ASSEMBLY=ON -DCMAKE_POLICY_VERSION_MINIMUM=3.5 -DGIT_ARCHETYPE=1)
  cmake_cross source build12 "${common[@]}" -DHIGH_BIT_DEPTH=ON -DMAIN12=ON -DEXPORT_C_API=OFF
  cmake --build build12
  cmake_cross source build10 "${common[@]}" -DHIGH_BIT_DEPTH=ON -DEXPORT_C_API=OFF
  cmake --build build10
  mkdir -p build8
  cp build10/libx265.a build8/libx265_main10.a
  cp build12/libx265.a build8/libx265_main12.a
  cmake_cross source build8 "${common[@]}" -DEXTRA_LIB="x265_main10.a;x265_main12.a" -DEXTRA_LINK_FLAGS=-L. \
    -DLINKED_10BIT=ON -DLINKED_12BIT=ON
  cmake --build build8
  (
    cd build8
    mv libx265.a libx265_main.a
    printf 'CREATE libx265.a\nADDLIB libx265_main.a\nADDLIB libx265_main10.a\nADDLIB libx265_main12.a\nSAVE\nEND\n' | $HOST-ar -M
  )
  cmake --install build8
  sed -i 's/^Libs.private:.*/Libs.private: -lstdc++/' "$PREFIX/lib/pkgconfig/x265.pc"
  mark_done x265
fi

if ! done_marker svtav1; then
  log "Building SVT-AV1"
  unpack svtav1
  cmake_cross . build -DBUILD_APPS=OFF -DBUILD_TESTING=OFF
  cmake --build build
  cmake --install build
  mark_done svtav1
fi

if ! done_marker libvpx; then
  log "Building libvpx"
  unpack libvpx
  CROSS=$HOST- ./configure --target=x86_64-win64-gcc --prefix=$PREFIX --as=nasm \
    --enable-static --disable-shared --enable-vp9-highbitdepth --enable-vp8 --enable-vp9 \
    --disable-examples --disable-tools --disable-docs --disable-unit-tests
  make -j"$JOBS"
  make install
  mark_done libvpx
fi

meson_build dav1d -Denable_tools=false -Denable_tests=false

if ! done_marker libvpl; then
  log "Building libvpl"
  unpack libvpl
  cmake_cross . build -DBUILD_TOOLS=OFF -DBUILD_EXAMPLES=OFF -DBUILD_TESTS=OFF -DINSTALL_EXAMPLES=OFF -DINSTALL_DEV=ON
  cmake --build build
  cmake --install build
  mark_done libvpl
fi

if ! done_marker freetype; then
  log "Building freetype"
  unpack freetype
  cmake_cross . build -DFT_DISABLE_BZIP2=ON -DFT_DISABLE_PNG=ON -DFT_DISABLE_HARFBUZZ=ON -DFT_DISABLE_BROTLI=ON -DFT_REQUIRE_ZLIB=ON
  cmake --build build
  cmake --install build
  mark_done freetype
fi

meson_build fribidi -Ddocs=false -Dbin=false -Dtests=false
meson_build harfbuzz -Dfreetype=enabled -Dglib=disabled -Dgobject=disabled -Dcairo=disabled -Dicu=disabled \
  -Dtests=disabled -Ddocs=disabled -Dutilities=disabled -Dintrospection=disabled
autotools_build libass --disable-fontconfig --disable-require-system-font-provider --enable-directwrite

if ! done_marker zimg; then
  log "Building zimg"
  unpack zimg
  ./autogen.sh
  ./configure --host=$HOST --prefix=$PREFIX --enable-static --disable-shared
  make -j"$JOBS"
  make install
  mark_done zimg
fi

log "Building FFmpeg $(version ffmpeg)"
unpack ffmpeg
for p in /src/patches/*.patch; do
  log "Applying $(basename "$p")"
  patch -p1 --forward < "$p"
done

./configure \
  --prefix=/work/ffmpeg-install \
  --target-os=mingw32 --arch=x86_64 --cross-prefix=$HOST- \
  --pkg-config=pkg-config --pkg-config-flags=--static \
  --extra-cflags="-I$PREFIX/include -O2" \
  --extra-cxxflags="-I$PREFIX/include -O2" \
  --extra-ldflags="-L$PREFIX/lib -static-libgcc -static-libstdc++" \
  --extra-libs="-Wl,-Bstatic -lstdc++ -lwinpthread -Wl,-Bdynamic" \
  --enable-shared --disable-static \
  --enable-gpl --enable-version3 \
  --disable-debug --disable-doc --disable-ffplay --disable-avdevice \
  --disable-autodetect --disable-network \
  --enable-w32threads \
  --enable-zlib \
  --enable-libmp3lame --enable-libopus --enable-libvorbis --enable-libspeex \
  --enable-libopencore-amrnb --enable-libopencore-amrwb --enable-libvo-amrwbenc --enable-libgsm \
  --enable-libilbc --enable-libcodec2 --enable-liblc3 \
  --enable-libx264 --enable-libx265 --enable-libsvtav1 --enable-libvpx --enable-libdav1d \
  --enable-libass --enable-libfreetype --enable-libfribidi --enable-libharfbuzz --enable-libzimg \
  --enable-ffnvcodec --enable-nvenc --enable-nvdec --enable-cuvid \
  --enable-amf --enable-libvpl \
  --enable-d3d11va --enable-dxva2 --enable-mediafoundation \
  | tee /work/ffmpeg-configure.txt

make -j"$JOBS"
rm -rf /work/ffmpeg-install
make install

log "Collecting output"
rm -rf "$OUT"; mkdir -p "$OUT/licenses"
cp /work/ffmpeg-install/bin/ffmpeg.exe /work/ffmpeg-install/bin/ffprobe.exe /work/ffmpeg-install/bin/*.dll "$OUT/"
$HOST-strip --strip-unneeded "$OUT"/*.exe "$OUT"/*.dll

cp COPYING.GPLv3 "$OUT/licenses/FFmpeg-GPLv3.txt"
cp COPYING.LGPLv3 "$OUT/licenses/FFmpeg-LGPLv3.txt"
cp LICENSE.md "$OUT/licenses/FFmpeg-LICENSE.md"
copy_license() {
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
copy_license x264 COPYING
copy_license x265 COPYING
copy_license svtav1 LICENSE.md
copy_license svtav1 PATENTS.md
copy_license libvpx LICENSE
copy_license libvpx PATENTS
copy_license dav1d COPYING
copy_license libvpl LICENSE
copy_license freetype LICENSE.TXT
copy_license freetype docs/FTL.TXT
copy_license fribidi COPYING
copy_license harfbuzz COPYING
copy_license libass COPYING
copy_license zimg COPYING
sed -n '1,/\*\//p' "$SRC/amf/AMF/core/Factory.h" > "$OUT/licenses/amf-LICENSE.txt"
sed -n '1,/\*\//p' "$SRC/nv-codec-headers/include/ffnvcodec/nvEncodeAPI.h" > "$OUT/licenses/nv-codec-headers-LICENSE.txt"

{
  echo "WinConvert FFmpeg build (Windows x64, GPL v3)"
  echo "Built: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo
  echo "Sources (name | version | url | sha256):"
  sort -u /work/sources.lock
  echo
  ./ffbuild/version.sh . 2>/dev/null || true
  echo "Configuration:"
  grep -m1 '^FFMPEG_CONFIGURATION' config.h 2>/dev/null || sed -n 's/^#define FFMPEG_CONFIGURATION //p' config.h
  echo
  echo "Build scripts: build/ffmpeg in the WinConvert repository."
} > "$OUT/BUILDINFO.txt"

log "Checking DLL imports (should list only Windows system DLLs and FFmpeg's own)"
for f in "$OUT"/*.exe "$OUT"/*.dll; do
  $HOST-objdump -p "$f" | sed -n 's/^\s*DLL Name: //p'
done | sort -u | tee /work/imports.txt
if grep -iqE 'libwinpthread|libgcc|libstdc' /work/imports.txt; then
  echo "ERROR: the build depends on a MinGW runtime DLL that isn't part of Windows." >&2; exit 1
fi

mkdir -p /out/sources
cut -d'|' -f1,2 /work/sources.lock | sort -u | while IFS='|' read -r n v; do cp "$CACHE/$n-$v".tar.* /out/sources/; done

du -sh "$OUT"
log "Done"
