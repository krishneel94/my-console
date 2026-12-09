# Tile art for a tool in Playnite (files\playnite\ConsoleMedia\media\<name>): a rounded square in two colours with a
# Segoe Fluent / MDL2 glyph, like the Power, Bluetooth and Display tiles. Run on Windows:
#   powershell -File tools\make-tile-art.ps1 Drives EDA2 2bb3a3 1d7f8c
param([string]$Name, [string]$Glyph, [string]$Top, [string]$Bottom, [string]$Out = "$PSScriptRoot\..\files\playnite\ConsoleMedia\media")
Add-Type -AssemblyName System.Drawing
$dir = Join-Path $Out ($Name -replace ' ', '_'); New-Item -ItemType Directory $dir -Force | Out-Null
$c1 = [Drawing.ColorTranslator]::FromHtml("#$Top"); $c2 = [Drawing.ColorTranslator]::FromHtml("#$Bottom")
$bg = [Drawing.Color]::FromArgb(13, 14, 18); $ink = [Drawing.Color]::FromArgb(244, 245, 247)
$font = if ((New-Object Drawing.Text.InstalledFontCollection).Families.Name -contains 'Segoe Fluent Icons') { 'Segoe Fluent Icons' } else { 'Segoe MDL2 Assets' }
function New-Canvas($w, $h) {
    $b = New-Object Drawing.Bitmap $w, $h; $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear($bg); $b; $g
}
function Glow($g, $cx, $cy, $r) {   # a faint light behind the square
    $p = New-Object Drawing.Drawing2D.GraphicsPath; $p.AddEllipse($cx - $r, $cy - $r, 2 * $r, 2 * $r)
    $br = New-Object Drawing.Drawing2D.PathGradientBrush $p; $br.CenterColor = [Drawing.Color]::FromArgb(40, $c1); $br.SurroundColors = @([Drawing.Color]::FromArgb(0, $bg))
    $g.FillPath($br, $p)
}
function Square($g, $cx, $cy, $s) {
    $x = $cx - $s / 2; $y = $cy - $s / 2; $r = $s * 0.24
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $s - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $s - 2 * $r, $y + $s - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $s - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.Drawing2D.LinearGradientBrush ([Drawing.RectangleF]::new($x, $y, $s, $s)), $c1, $c2, 90), $p)
    $f = New-Object Drawing.Font $font, ($s * 0.5), ([Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString([string][char][Convert]::ToInt32($Glyph, 16), $f, (New-Object Drawing.SolidBrush $ink), ([Drawing.RectangleF]::new($x, $y, $s, $s)), $sf)
}
function Label($g, $text, $cx, $cy, $px) {
    $f = New-Object Drawing.Font 'Segoe UI Semibold', $px, ([Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString($text, $f, (New-Object Drawing.SolidBrush $ink), $cx, $cy, $sf)
}
$b, $g = New-Canvas 512 512; Square $g 256 256 440; $b.Save("$dir\icon.png")
$b, $g = New-Canvas 1200 1800; Glow $g 600 760 700; Square $g 600 760 560; Label $g $Name 600 1440 150; $b.Save("$dir\cover.png")
$b, $g = New-Canvas 3840 2160; Glow $g 2880 1080 1500; $b.Save("$dir\background.png")
$b = New-Object Drawing.Bitmap 1600, 480; $g = [Drawing.Graphics]::FromImage($b); $g.TextRenderingHint = 'AntiAliasGridFit'; Label $g $Name 800 240 190; $b.Save("$dir\Logo.png")
Set-Content "$dir\art.txt" '1' -NoNewline
"${dir}: icon, cover, background, Logo"
