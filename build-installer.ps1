param([string]$WixBin)
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot 'dist'
$exe = Get-Item -LiteralPath (Join-Path $out 'Bean.exe')
$ver = $exe.VersionInfo
$appVersion = '{0}.{1}.{2}' -f $ver.FileMajorPart,$ver.FileMinorPart,$ver.FileBuildPart
if (!$WixBin) {
    $WixBin = Join-Path $out 'wix3141'
    if (!(Test-Path (Join-Path $WixBin 'light.exe'))) {
        $zip = Join-Path $out 'wix3141.zip'
        Invoke-WebRequest 'https://github.com/wixtoolset/wix3/releases/download/wix3141rtm/wix314-binaries.zip' -OutFile $zip
        if ((Get-FileHash $zip).Hash -ne '6AC824E1642D6F7277D0ED7EA09411A508F6116BA6FAE0AA5F2C7DAA2FF43D31') { throw 'WiX archive checksum mismatch.' }
        Expand-Archive -LiteralPath $zip -DestinationPath $WixBin -Force
    }
}
$hasher = [Security.Cryptography.SHA256]::Create()
try { $idBytes = $hasher.ComputeHash([Text.Encoding]::UTF8.GetBytes("Uncleared/Bean MSI $appVersion")) }
finally { $hasher.Dispose() }
$productId = [Guid]::new([byte[]]$idBytes[0..15]).ToString('D')
$object = Join-Path $out 'Bean.wixobj'
& (Join-Path $WixBin 'candle.exe') -nologo -arch x64 "-dAppVersion=$appVersion" "-dProductId=$productId" "-dDist=$out" -out $object (Join-Path $PSScriptRoot 'Bean.wxs')
if ($LASTEXITCODE) { throw 'MSI compilation failed.' }
& (Join-Path $WixBin 'light.exe') -nologo -out (Join-Path $out 'Bean-Setup.msi') $object
if ($LASTEXITCODE) { throw 'MSI linking failed.' }
Get-Item -LiteralPath (Join-Path $out 'Bean-Setup.msi') | Select-Object FullName,Length
