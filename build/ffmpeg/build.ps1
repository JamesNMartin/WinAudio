<#
.SYNOPSIS
  Builds WinAudio's audio-only FFmpeg (Windows x64, LGPL v3) with Docker.
.DESCRIPTION
  Output goes to build/ffmpeg/out/win-x64 (bundled into the app by WinAudio.csproj) and the exact
  source archives used go to build/ffmpeg/out/sources (publish these alongside any release).
  Downloads are cached in build/ffmpeg/.cache. Use -Clean to rebuild every library from scratch.
#>
param([switch]$Clean)
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$image = 'winaudio-ffmpeg-build'
$workVolume = 'winaudio-ffmpeg-work'

New-Item -ItemType Directory -Force "$root/.cache", "$root/out" | Out-Null
if ($Clean) { docker volume rm -f $workVolume | Out-Null }

docker build -t $image $root
if ($LASTEXITCODE) { throw 'docker build failed' }

# Scratch space lives in a Docker volume: compiling on the Linux filesystem is much faster than on a Windows mount.
docker run --rm `
  -v "${root}:/src:ro" `
  -v "${root}/.cache:/cache" `
  -v "${root}/out:/out" `
  -v "${workVolume}:/work" `
  $image bash /src/build.sh
if ($LASTEXITCODE) { throw 'FFmpeg build failed' }

Write-Host "FFmpeg build is in $root\out\win-x64"
