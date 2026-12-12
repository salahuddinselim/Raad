# Renders the logo in src\Raad\Logo.xaml to design\logo\ico\*.png, the app's logo-64.png and raad.ico.
# Run with Windows PowerShell (STA): powershell -NoProfile -File design\logo\render.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$here = $PSScriptRoot
$xaml = Get-Content (Join-Path $here '..\..\src\Raad\Logo.xaml') -Raw
$dict = [Windows.Markup.XamlReader]::Parse($xaml)

function Save-Png($image, [int]$size, [string]$path) {
    $visual = New-Object Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.DrawImage($image, (New-Object Windows.Rect 0, 0, $size, $size))
    $dc.Close()
    $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $fs = [IO.File]::Create($path); $enc.Save($fs); $fs.Close()
}

$ico = Join-Path $here 'ico'
New-Item -ItemType Directory -Force $ico | Out-Null
foreach ($s in 16, 20, 24, 32, 48, 64, 256) {
    $mark = if ($s -le 24) { $dict['LogoMarkSmall'] } else { $dict['LogoMark'] }
    Save-Png $mark $s (Join-Path $ico "$s.png")
}
Save-Png $dict['LogoMark'] 512 (Join-Path $here 'raad-bolt-512.png')
Copy-Item (Join-Path $ico '64.png') (Join-Path $here '..\..\src\Raad\Assets\logo-64.png') -Force

# Pack the PNGs into one .ico (PNG-compressed entries, Vista and later).
$sizes = 16, 20, 24, 32, 48, 64, 256
$data = $sizes | ForEach-Object { , [IO.File]::ReadAllBytes((Join-Path $ico "$_.png")) }
$ms = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $ms
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i] % 256
    $w.Write([byte]$s); $w.Write([byte]$s); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$data[$i].Length); $w.Write([uint32]$offset)
    $offset += $data[$i].Length
}
foreach ($d in $data) { $w.Write($d) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $here 'raad.ico'), $ms.ToArray())
Copy-Item (Join-Path $here 'raad.ico') (Join-Path $here '..\..\src\Raad\Assets\raad.ico') -Force
"Rendered $($sizes.Count) sizes and raad.ico"
