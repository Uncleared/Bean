$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot 'dist'
[void][IO.Directory]::CreateDirectory($out)
# Build a multi-resolution bean icon from the same silhouette at each size.
$images = @()
foreach ($size in 16,24,32,48,64,128,256) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size / 64.0, $size / 64.0)
    $body = [Drawing.Drawing2D.GraphicsPath]::new()
    $body.AddBezier(54,8, 68,19, 55,48, 36,56)
    $body.AddBezier(36,56, 17,65, 0,55, 5,40)
    $body.AddBezier(5,40, 9,28, 21,36, 28,25)
    $body.AddBezier(28,25, 34,15, 39,0, 54,8)
    $body.CloseFigure()
    $fill = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#C5ED9B'))
    $dark = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#202B25'))
    $pen = [Drawing.Pen]::new($dark, 2.5)
    $g.FillPath($fill,$body)
    $g.DrawPath($pen,$body)
    $g.FillEllipse($dark,34,28,4,6)
    $g.FillEllipse($dark,45,25,4,6)
    $g.DrawArc($pen,38,30,8,7,20,132)
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $images += ,$stream.ToArray()
    $pen.Dispose(); $fill.Dispose(); $dark.Dispose(); $body.Dispose()
    $g.Dispose(); $bitmap.Dispose(); $stream.Dispose()
}
$iconPath = Join-Path $out 'Bean.ico'
$icon = [IO.BinaryWriter]::new([IO.File]::Create($iconPath))
try {
    $icon.Write([uint16]0); $icon.Write([uint16]1); $icon.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    $sizes = 16,24,32,48,64,128,0
    for ($i = 0; $i -lt $images.Count; $i++) {
        $icon.Write([byte]$sizes[$i]); $icon.Write([byte]$sizes[$i])
        $icon.Write([uint16]0); $icon.Write([uint16]1); $icon.Write([uint16]32)
        $icon.Write([int]$images[$i].Length); $icon.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) { $icon.Write([byte[]]$image) }
} finally { $icon.Dispose() }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs').FullName
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /unsafe+ /codepage:65001 "/resource:$PSScriptRoot/src/Tick.wav,Bean.Tick.wav" "/win32icon:$iconPath" "/win32manifest:$PSScriptRoot/Bean.manifest" "/out:$out/Bean.exe" /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources
if ($LASTEXITCODE) { throw 'Bean compilation failed.' }
Get-Item (Join-Path $out 'Bean.exe') | Select-Object FullName, Length
