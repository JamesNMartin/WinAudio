# Toolchain for cross-compiling WinAudio's FFmpeg build for Windows x64.
FROM ubuntu:24.04

RUN apt-get update \
 && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
      gcc-mingw-w64-x86-64 g++-mingw-w64-x86-64 binutils-mingw-w64-x86-64 mingw-w64-tools \
      gcc g++ libc6-dev make cmake ninja-build meson pkg-config nasm \
      autoconf automake libtool patch file \
      curl ca-certificates xz-utils bzip2 python3 \
 && rm -rf /var/lib/apt/lists/*

# The posix thread model is needed by C++ dependencies that use std::thread/std::mutex.
RUN update-alternatives --set x86_64-w64-mingw32-gcc /usr/bin/x86_64-w64-mingw32-gcc-posix \
 && update-alternatives --set x86_64-w64-mingw32-g++ /usr/bin/x86_64-w64-mingw32-g++-posix

# Link winpthread statically: without its import libraries the linker must use the static archive,
# so the built DLLs don't need libwinpthread-1.dll (which isn't part of Windows).
RUN rm -f /usr/x86_64-w64-mingw32/lib/libwinpthread.dll.a /usr/x86_64-w64-mingw32/lib/libpthread.dll.a

WORKDIR /work
