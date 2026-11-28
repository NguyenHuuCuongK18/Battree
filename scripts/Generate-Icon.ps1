$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('BattreeIconNative' -as [type])) {
    Add-Type 'public static class BattreeIconNative { [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool DestroyIcon(System.IntPtr h); }'
}
$target = Join-Path $PSScriptRoot '..\src\Battree\Assets'
New-Item -ItemType Directory -Force -Path $target | Out-Null
$bitmap = New-Object System.Drawing.Bitmap 64,64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = 'AntiAlias'
$graphics.Clear([System.Drawing.Color]::Transparent)
$brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(31,158,122))
$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(31,158,122)),4
$graphics.DrawRectangle($pen,8,19,43,27)
$graphics.FillRectangle($brush,54,27,4,11)
$graphics.FillRectangle($brush,14,25,7,15)
$graphics.FillRectangle($brush,25,25,7,15)
$graphics.FillRectangle($brush,36,25,7,15)
$handle = $bitmap.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($handle)
$stream = [System.IO.File]::Create((Join-Path $target 'Battree.ico'))
try { $icon.Save($stream) }
finally {
    $stream.Dispose(); $icon.Dispose(); [void][BattreeIconNative]::DestroyIcon($handle)
    $pen.Dispose(); $brush.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
}
