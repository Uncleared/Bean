param([switch]$Long, [switch]$Audio)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
& (Join-Path $root 'build.ps1')
$out = Join-Path $root ('test-output/' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($out)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = (Get-ChildItem (Join-Path $root 'src') -Filter '*.cs').FullName
& $compiler /nologo /target:exe /platform:x64 /optimize+ /unsafe+ /codepage:65001 /main:Bean.Smoke "/win32manifest:$root/Bean.manifest" "/win32icon:$root/dist/Bean.ico" "/out:$out/Smoke.exe" /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources (Get-Item -LiteralPath (Join-Path $root 'tests/Smoke.cs')).FullName
if ($LASTEXITCODE) { throw 'Smoke harness compilation failed.' }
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
