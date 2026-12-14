param([switch]$Clean)
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$image = 'winconvert-ffmpeg-build'
$workVolume = 'winconvert-ffmpeg-work'

New-Item -ItemType Directory -Force "$root/.cache", "$root/out" | Out-Null
if ($Clean) { docker volume rm -f $workVolume | Out-Null }

docker build -t $image $root
if ($LASTEXITCODE) { throw 'docker build failed' }

docker run --rm `
  -v "${root}:/src:ro" `
  -v "${root}/.cache:/cache" `
  -v "${root}/out:/out" `
  -v "${workVolume}:/work" `
  $image bash /src/build.sh
if ($LASTEXITCODE) { throw 'FFmpeg build failed' }

Write-Host "FFmpeg build is in $root\out\win-x64"
