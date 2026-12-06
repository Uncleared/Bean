param([switch]$Long, [switch]$Audio, [switch]$Motion)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
& (Join-Path $root 'build.ps1')
$out = Join-Path $root ('test-output/' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($out)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = (Get-ChildItem (Join-Path $root 'src') -Filter '*.cs').FullName
& $compiler /nologo /target:exe /platform:x64 /optimize+ /unsafe+ /codepage:65001 /main:Bean.Smoke "/resource:$root/src/Tick.wav,Bean.Tick.wav" "/win32manifest:$root/Bean.manifest" "/win32icon:$root/dist/Bean.ico" "/out:$out/Smoke.exe" /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources (Get-Item -LiteralPath (Join-Path $root 'tests/Smoke.cs')).FullName
if ($LASTEXITCODE) { throw 'Smoke harness compilation failed.' }
if ($Motion) {
    & "$out/Smoke.exe" $out motion
    if ($LASTEXITCODE) { throw 'Scene-cut encode failed.' }
    $filter = "[0:v]select='eq(n,40)',setpts=PTS-STARTPTS[cut];[1:v]format=yuv420p[ref];[cut][ref]ssim"
    $report = & ffmpeg -hide_banner -i "$out/motion-cut.mp4" -i "$out/motion-cut-reference.png" -filter_complex $filter -frames:v 1 -f null - 2>&1 | Out-String
    if ($LASTEXITCODE -or $report -notmatch 'All:([0-9.]+)') { throw "Scene-cut comparison failed. $report" }
    $score = [double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture)
    if ($score -lt 0.97) { throw "First frame after the scene cut lost detail (SSIM $score)." }
    Write-Output "Scene-cut frame SSIM $score"
}
if ($Audio) {
    & "$out/Smoke.exe" $out audio
    if ($LASTEXITCODE) { throw 'Playback capture failed.' }
    python (Join-Path $PSScriptRoot 'check-audio.py') $out
    if ($LASTEXITCODE) { throw 'Audio verification failed.' }
}
& "$out/Smoke.exe" $out quick
if ($LASTEXITCODE) { throw 'Quick capture smoke test failed.' }
if ($Long) { & "$out/Smoke.exe" $out long } else { & "$out/Smoke.exe" $out }
if ($LASTEXITCODE) { throw 'Recorder smoke test failed.' }
