$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class Px {
  static byte[] Get(Bitmap b, out BitmapData d) {
    d = b.LockBits(new Rectangle(0,0,b.Width,b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
    byte[] a = new byte[d.Stride*b.Height]; Marshal.Copy(d.Scan0, a, 0, a.Length); return a; }
  static void Put(Bitmap b, BitmapData d, byte[] a) { Marshal.Copy(a, 0, d.Scan0, a.Length); b.UnlockBits(d); }
  public static Bitmap Argb(Image i) { var b = new Bitmap(i.Width, i.Height, PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(b)) g.DrawImage(i, 0, 0, i.Width, i.Height); return b; }
  public static void DarkToWhite(Bitmap b, int thr) { BitmapData d; var a = Get(b, out d);
    for (int i=0;i<a.Length;i+=4) if (a[i+3]>0 && a[i]<thr && a[i+1]<thr && a[i+2]<thr) { a[i]=255;a[i+1]=255;a[i+2]=255; }
    Put(b,d,a); }
  public static void Tint(Bitmap b, Color c) { BitmapData d; var a = Get(b, out d);
    for (int i=0;i<a.Length;i+=4) { a[i]=c.B;a[i+1]=c.G;a[i+2]=c.R; }
    Put(b,d,a); }
  public static Bitmap Trim(Bitmap b) { BitmapData d; var a = Get(b, out d); int s=d.Stride;
    int x0=b.Width,y0=b.Height,x1=-1,y1=-1;
    for (int y=0;y<b.Height;y++) for (int x=0;x<b.Width;x++) if (a[y*s+x*4+3]>8) { if(x<x0)x0=x; if(x>x1)x1=x; if(y<y0)y0=y; if(y>y1)y1=y; }
    b.UnlockBits(d);
    return b.Clone(new Rectangle(x0,y0,x1-x0+1,y1-y0+1), PixelFormat.Format32bppArgb); }
}
"@

$src = 'C:\Users\krish\mabuild\src'
$out = 'C:\Users\krish\mabuild\out'

function HQ($g) {
    $g.SmoothingMode = 'HighQuality'; $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'; $g.TextRenderingHint = 'AntiAliasGridFit'
}
function Load($name) { $i = [System.Drawing.Image]::FromFile((Join-Path $src $name)); $b = [Px]::Argb($i); $i.Dispose(); $b }
function Hex($h) { [System.Drawing.ColorTranslator]::FromHtml($h) }
function Mix($c1, $c2, $t) { [System.Drawing.Color]::FromArgb([int]($c1.R + ($c2.R - $c1.R) * $t), [int]($c1.G + ($c2.G - $c1.G) * $t), [int]($c1.B + ($c2.B - $c1.B) * $t)) }
function RoundRect($x, $y, $rw, $rh, $r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $rw - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $rw - 2 * $r, $y + $rh - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $rh - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $p.CloseFigure(); $p
}
function Fit($img, $maxW, $maxH) { [Math]::Min($maxW / $img.Width, $maxH / $img.Height) }
function DrawFit($g, $img, $cx, $cy, $maxW, $maxH) {
    $s = Fit $img $maxW $maxH; $dw = $img.Width * $s; $dh = $img.Height * $s
    $g.DrawImage($img, [single]($cx - $dw / 2), [single]($cy - $dh / 2), [single]$dw, [single]$dh)
}
function Resized($img, $newW) {
    $newH = [int][Math]::Round($img.Height * $newW / $img.Width)
    $b = New-Object System.Drawing.Bitmap $newW, $newH, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($b); HQ $g; $g.DrawImage($img, 0, 0, $newW, $newH); $g.Dispose(); $b
}
# dark gradient tinted with the brand colour + soft glow behind the logo
function Backdrop($canvasW, $canvasH, $brand, $glowCy) {
    $b = New-Object System.Drawing.Bitmap $canvasW, $canvasH, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($b); HQ $g
    $black = Hex '#06070A'
    $top = Mix $black $brand 0.20; $bot = Mix $black $brand 0.03
    $rect = New-Object System.Drawing.Rectangle 0, 0, $canvasW, $canvasH
    $lg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $top, $bot, ([single]70)
    $g.FillRectangle($lg, $rect)
    $ew = $canvasW * 1.1; $eh = $canvasH * 0.9
    $ep = New-Object System.Drawing.Drawing2D.GraphicsPath
    $ep.AddEllipse([single]($canvasW / 2 - $ew / 2), [single]($glowCy - $eh / 2), [single]$ew, [single]$eh)
    $pg = New-Object System.Drawing.Drawing2D.PathGradientBrush $ep
    $pg.CenterColor = [System.Drawing.Color]::FromArgb(45, $brand)
    $pg.SurroundColors = @([System.Drawing.Color]::FromArgb(0, $brand))
    $g.FillPath($pg, $ep)
    # vignette at the bottom
    $vr = New-Object System.Drawing.Rectangle 0, ([int]($canvasH * 0.55)), $canvasW, ([int]($canvasH * 0.45) + 1)
    $vg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $vr, ([System.Drawing.Color]::FromArgb(0, 0, 0, 0)), ([System.Drawing.Color]::FromArgb(150, 0, 0, 0)), ([single]90)
    $g.FillRectangle($vg, $vr)
    $g.Dispose(); $b, $g
}
function Family {
    foreach ($n in 'Bahnschrift SemiBold', 'Bahnschrift', 'Segoe UI Semibold', 'Segoe UI') { try { return New-Object System.Drawing.FontFamily $n } catch {} }
}
# glyph (1024 square) + wordmark parts -> trimmed transparent logo
function Designed($glyph, $parts) {
    $can = New-Object System.Drawing.Bitmap 6000, 1000, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($can); HQ $g
    $g.DrawImage($glyph, 0, 200, 600, 600)
    $fam = Family; $em = 440; $x = 700; $paths = @()
    foreach ($pt in $parts) {
        $x += $pt[2] * $em
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $p.FillMode = 'Winding'
        $p.AddString($pt[0], $fam, 0, [single]$em, (New-Object System.Drawing.PointF $x, 0), [System.Drawing.StringFormat]::GenericTypographic)
        $bd = $p.GetBounds(); $x = $bd.Right; $paths += , @($p, $pt[1])
    }
    $top = 1e9; $bottom = -1e9
    foreach ($pp in $paths) { $bd = $pp[0].GetBounds(); $top = [Math]::Min($top, $bd.Top); $bottom = [Math]::Max($bottom, $bd.Bottom) }
    $m = New-Object System.Drawing.Drawing2D.Matrix; $m.Translate(0, [single](500 - ($top + $bottom) / 2))
    foreach ($pp in $paths) { $pp[0].Transform($m); $g.FillPath((New-Object System.Drawing.SolidBrush $pp[1]), $pp[0]) }
    $g.Dispose(); $t = [Px]::Trim($can); $can.Dispose(); $t
}
function GlyphCanvas { $b = New-Object System.Drawing.Bitmap 1024, 1024, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb); $g = [System.Drawing.Graphics]::FromImage($b); HQ $g; $b, $g }
function BrandBrush($brand, $x, $y, $bw, $bh) {
    New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.RectangleF $x, $y, $bw, $bh), (Mix $brand ([System.Drawing.Color]::White) 0.25), (Mix $brand ([System.Drawing.Color]::Black) 0.2), ([single]90)
}
$white = [System.Drawing.Color]::White
function Tri($g, $pts) { $g.FillPolygon((New-Object System.Drawing.SolidBrush $white), [System.Drawing.PointF[]]($pts | % { New-Object System.Drawing.PointF $_[0], $_[1] })) }

function Write-Set($safe, $brand, $logoHi, $glyph) {
    $dir = Join-Path $out $safe; New-Item -ItemType Directory -Force $dir | Out-Null
    $png = [System.Drawing.Imaging.ImageFormat]::Png
    # Logo.png ~1200 wide, transparent
    $lg = Resized $logoHi 1200; $lg.Save((Join-Path $dir 'Logo.png'), $png); $lg.Dispose()
    # icon.png 256
    $ic = New-Object System.Drawing.Bitmap 256, 256, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($ic); HQ $g; DrawFit $g $glyph 128 128 236 236; $g.Dispose()
    $ic.Save((Join-Path $dir 'icon.png'), $png); $ic.Dispose()
    # cover.png 600x900
    $r = Backdrop 600 900 $brand 450; $cv = $r[0]
    $g = [System.Drawing.Graphics]::FromImage($cv); HQ $g; DrawFit $g $logoHi 300 450 480 300; $g.Dispose()
    $cv.Save((Join-Path $dir 'cover.png'), $png); $cv.Dispose()
    # background.png 3840x2160, logo ~25% of height
    $r = Backdrop 3840 2160 $brand 1080; $bg = $r[0]
    $g = [System.Drawing.Graphics]::FromImage($bg); HQ $g; DrawFit $g $logoHi 1920 1080 1900 540; $g.Dispose()
    $bg.Save((Join-Path $dir 'background.png'), $png); $bg.Dispose()
    Set-Content (Join-Path $dir 'art.txt') '1' -NoNewline
    "done $safe"
}

# ---- Kodi (Wikimedia Commons, Kodi-side-by-side.svg; dark text recoloured white)
$k = Load 'kodi_wordmark.png'
$kg = [Px]::Trim($k.Clone((New-Object System.Drawing.Rectangle 0, 0, ([int]($k.Width * 0.31)), $k.Height), $k.PixelFormat))
[Px]::DarkToWhite($k, 110); $kl = [Px]::Trim($k)
Write-Set 'Kodi' (Hex '#17B2E7') $kl $kg

# ---- YouTube (Wikimedia Commons, 2024 white-text logo + full-colour icon)
Write-Set 'Youtube' (Hex '#FF0033') ([Px]::Trim((Load 'yt_wordmark.png'))) ([Px]::Trim((Load 'yt_icon.png')))

# ---- Stremio (Stremio/stremio-web GitHub assets)
Write-Set 'Stremio' (Hex '#7B5BF5') ([Px]::Trim((Load 'stremio_logo.png'))) ([Px]::Trim((Load 'stremio_icon_512x512.png')))

# ---- Streamed.pk (site favicon glyph, tinted) + designed wordmark
$c = Hex '#F43F5E'
$f = Load 'streamed_favicon.png'; [Px]::Tint($f, $c); $sg = [Px]::Trim($f)
$sl = Designed $sg @(@('STREAMED', $white, 0), @('.pk', $c, 0.04))
Write-Set 'Streamed.pk' $c $sl $sg

# ---- IPTV (designed: TV glyph)
$c = Hex '#22D3EE'
$r = GlyphCanvas; $gb = $r[0]; $g = $r[1]
$pen = New-Object System.Drawing.Pen $c, 56; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
$g.DrawLine($pen, 512, 250, 330, 80); $g.DrawLine($pen, 512, 250, 694, 80)
$g.FillPath((BrandBrush $c 64 250 896 640), (RoundRect 64 250 896 640 100))
Tri $g @(@(440, 430), @(440, 730), @(680, 580))
$g.Dispose(); $ig = [Px]::Trim($gb)
Write-Set 'IPTV' $c (Designed $ig @(, @('IPTV', $white, 0))) $ig

# ---- 67 Movies (designed: film-strip glyph)
$c = Hex '#F5A524'
$r = GlyphCanvas; $gb = $r[0]; $g = $r[1]
$g.FillPath((BrandBrush $c 64 170 896 684), (RoundRect 64 170 896 684 90))
$hole = New-Object System.Drawing.SolidBrush (Hex '#2A1B05')
for ($i = 0; $i -lt 9; $i++) { $hx = 118 + $i * 94; $g.FillPath($hole, (RoundRect $hx 210 50 56 12)); $g.FillPath($hole, (RoundRect $hx 758 50 56 12)) }
Tri $g @(@(430, 380), @(430, 644), @(650, 512))
$g.Dispose(); $mg = [Px]::Trim($gb)
Write-Set '67_Movies' $c (Designed $mg @(@('67', $c, 0), @('MOVIES', $white, 0.22))) $mg

# ---- StreamSports99 (designed: lightning-bolt glyph)
$c = Hex '#22C55E'
$r = GlyphCanvas; $gb = $r[0]; $g = $r[1]
$g.FillEllipse((BrandBrush $c 64 64 896 896), 64, 64, 896, 896)
Tri $g @(@(590, 170), @(310, 570), @(490, 570), @(430, 860), @(720, 440), @(540, 440), @(630, 170))
$g.Dispose(); $ssg = [Px]::Trim($gb)
Write-Set 'StreamSports99' $c (Designed $ssg @(@('STREAMSPORTS', $white, 0), @('99', $c, 0.04))) $ssg
