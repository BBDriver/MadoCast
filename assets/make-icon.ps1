# MadoCast のアイコン（外部設計 3 章 案 3「窓枠の M」）を作る。
# 形はこのスクリプトの数値が正本。SVG（原図）と .ico（16 / 24 / 32 / 48 / 256 px）を同じ数値から書き出す。
#   使い方: powershell -ExecutionPolicy Bypass -File assets\make-icon.ps1
# Windows PowerShell 5.1 と WPF（Windows 同梱）だけで動く。

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$accent = '#2F5BD3'   # 藍（外部設計 3 章のアクセントカラー）
$tile = '#E6ECFA'     # タイルの地（藍を薄くした色）
$tileEdge = '#B4C4EE' # 明るい背景でもタイルの縁が分かるように

# ------------------------------------------------------------ 形（大: 32 px 以上。256 の座標で書く）
# タイル → 窓枠 → M。M は書体に頼らず多角形で持つ（どの PC でも同じ形になる）
$large = @{
    Size  = 256
    Tile  = @{ X = 8; Y = 8; W = 240; H = 240; R = 52; Stroke = 4 }
    Frame = @{ X = 50; Y = 50; W = 156; H = 156; R = 22; Stroke = 16 }
    M     = '84,172 84,84 110,84 128,118 146,84 172,84 172,172 150,172 150,124 134,152 122,152 106,124 106,172'
}

# ------------------------------------------------------------ 形（小: 16・24 px。16 の座標で書く）
# 外部設計 3 章: 16 px では窓枠の線を太くし、M との間を 1 px 以上空ける。
# 小さいサイズはタイルを省き、窓枠そのものを外形にする（入れ子が 3 重だと潰れるため）
$small = @{
    Size  = 16
    Frame = @{ X = 1; Y = 1; W = 14; H = 14; R = 3; Stroke = 2 }   # 線は 1〜3 px の位置。内側は 3 から
    M     = '4,12 4,4 6,4 8,7 10,4 12,4 12,12 10,12 10,8 8,10.5 6,8 6,12'  # 4 から（窓枠との間 1 px）
}

function New-Brush($hex) {
    $b = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($hex))
    $b.Freeze(); $b
}

function New-Polygon($points) {
    $pts = $points.Split(' ') | ForEach-Object { $xy = $_.Split(','); New-Object System.Windows.Point ([double]$xy[0]), ([double]$xy[1]) }
    $fig = New-Object System.Windows.Media.PathFigure
    $fig.StartPoint = $pts[0]
    $fig.IsClosed = $true
    $seg = New-Object System.Windows.Media.PolyLineSegment
    foreach ($p in $pts[1..($pts.Count - 1)]) { $seg.Points.Add($p) }
    $fig.Segments.Add($seg)
    $geo = New-Object System.Windows.Media.PathGeometry
    $geo.Figures.Add($fig)
    $geo
}

# 線は図形の内側に収める（SVG と同じく線の中心を枠に置くので、半分ずらした矩形を渡す）
function Draw-RoundRect($dc, $r, $fill, $stroke) {
    $pen = if ($stroke) { New-Object System.Windows.Media.Pen ((New-Brush $stroke)), $r.Stroke } else { $null }
    $rect = New-Object System.Windows.Rect $r.X, $r.Y, $r.W, $r.H
    $dc.DrawRoundedRectangle($(if ($fill) { New-Brush $fill } else { $null }), $pen, $rect, $r.R, $r.R)
}

function Render-Png($shape, [int]$px) {
    $scale = $px / $shape.Size
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform $scale, $scale))
    if ($shape.Tile) { Draw-RoundRect $dc $shape.Tile $tile $tileEdge }
    $frameFill = if ($shape.Tile) { $null } else { $tile }
    Draw-RoundRect $dc $shape.Frame $frameFill $accent
    $dc.DrawGeometry((New-Brush $accent), $null, (New-Polygon $shape.M))
    $dc.Pop()
    $dc.Close()

    $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $px, $px, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object System.IO.MemoryStream
    $enc.Save($ms)
    , $ms.ToArray()
}

function Write-Svg($shape, $path) {
    $s = $shape.Size
    $lines = @("<svg xmlns=""http://www.w3.org/2000/svg"" width=""$s"" height=""$s"" viewBox=""0 0 $s $s"">",
               "  <!-- MadoCast アイコン 案 3「窓枠の M」。assets/make-icon.ps1 が書き出す（手で直さない） -->")
    if ($shape.Tile) {
        $t = $shape.Tile
        $lines += "  <rect x=""$($t.X)"" y=""$($t.Y)"" width=""$($t.W)"" height=""$($t.H)"" rx=""$($t.R)"" fill=""$tile"" stroke=""$tileEdge"" stroke-width=""$($t.Stroke)""/>"
    }
    $f = $shape.Frame
    $frameFill = if ($shape.Tile) { 'none' } else { $tile }
    $lines += "  <rect x=""$($f.X)"" y=""$($f.Y)"" width=""$($f.W)"" height=""$($f.H)"" rx=""$($f.R)"" fill=""$frameFill"" stroke=""$accent"" stroke-width=""$($f.Stroke)""/>"
    $lines += "  <polygon points=""$($shape.M)"" fill=""$accent""/>"
    $lines += '</svg>'
    [System.IO.File]::WriteAllText($path, ($lines -join "`n") + "`n", (New-Object System.Text.UTF8Encoding $false))
}

# .ico は PNG をそのまま入れる形式（Windows Vista 以降で読める）
function Write-Ico($images, $path) {
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $ms
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($img in $images) {
        $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
        $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$img.Png.Length); $w.Write([uint32]$offset)
        $offset += $img.Png.Length
    }
    foreach ($img in $images) { $w.Write($img.Png) }
    $w.Flush()
    [System.IO.File]::WriteAllBytes($path, $ms.ToArray())
}

Write-Svg $large (Join-Path $here 'icon.svg')
Write-Svg $small (Join-Path $here 'icon-small.svg')

$images = foreach ($px in 16, 24, 32, 48, 256) {
    $shape = if ($px -le 24) { $small } else { $large }
    [pscustomobject]@{ Size = $px; Png = (Render-Png $shape $px) }
}
Write-Ico $images (Join-Path $here 'MadoCast.ico')

# 確認用の見本（コミットしない）
$preview = Join-Path $here 'preview'
New-Item -ItemType Directory -Force $preview | Out-Null
foreach ($img in $images) { [System.IO.File]::WriteAllBytes((Join-Path $preview "icon-$($img.Size).png"), $img.Png) }

# ------------------------------------------------------------ インストーラーの画像（内部設計 10 章「見た目」）
# 左のバナー: 藍の地にアイコンと名前。右上の小さい画像: 白地にアイコン。
# Inno Setup の大きさ（100% 164x314・55x55）と、高 DPI 用の 2 倍を 24 ビットの BMP で書き出す

function Write-Bmp($visual, [int]$w, [int]$h, $path) {
    $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $w, $h, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $bgr = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap $bmp, ([System.Windows.Media.PixelFormats]::Bgr24), $null, 0
    $enc = New-Object System.Windows.Media.Imaging.BmpBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bgr))
    $fs = [System.IO.File]::Create($path)
    try { $enc.Save($fs) } finally { $fs.Dispose() }
}

function Draw-Icon($dc, [double]$x, [double]$y, [double]$px) {
    $dc.PushTransform((New-Object System.Windows.Media.TranslateTransform $x, $y))
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform ($px / $large.Size), ($px / $large.Size)))
    Draw-RoundRect $dc $large.Tile $tile $tileEdge
    Draw-RoundRect $dc $large.Frame $null $accent
    $dc.DrawGeometry((New-Brush $accent), $null, (New-Polygon $large.M))
    $dc.Pop(); $dc.Pop()
}

function Write-Banner([double]$k, $path) {
    $w = [int](164 * $k); $h = [int](314 * $k)
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.DrawRectangle((New-Brush $accent), $null, (New-Object System.Windows.Rect 0, 0, $w, $h))
    $icon = 96 * $k
    Draw-Icon $dc (($w - $icon) / 2) (78 * $k) $icon
    $face = New-Object System.Windows.Media.Typeface 'Segoe UI Semibold'
    $text = New-Object System.Windows.Media.FormattedText 'MadoCast', ([Globalization.CultureInfo]::InvariantCulture), ([System.Windows.FlowDirection]::LeftToRight), $face, (24 * $k), (New-Brush '#FFFFFF')
    $dc.DrawText($text, (New-Object System.Windows.Point (($w - $text.Width) / 2), (194 * $k)))
    $dc.Close()
    Write-Bmp $visual $w $h $path
}

function Write-Small([double]$k, $path) {
    $s = [int](55 * $k)
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.DrawRectangle((New-Brush '#FFFFFF'), $null, (New-Object System.Windows.Rect 0, 0, $s, $s))
    Draw-Icon $dc (3 * $k) (3 * $k) (49 * $k)
    $dc.Close()
    Write-Bmp $visual $s $s $path
}

$installer = Join-Path $here 'installer'
New-Item -ItemType Directory -Force $installer | Out-Null
Write-Banner 1 (Join-Path $installer 'wizard-100.bmp')
Write-Banner 2 (Join-Path $installer 'wizard-200.bmp')
Write-Small 1 (Join-Path $installer 'wizard-small-100.bmp')
Write-Small 2 (Join-Path $installer 'wizard-small-200.bmp')

Write-Host "assets\icon.svg, assets\icon-small.svg, assets\MadoCast.ico, assets\installer\*.bmp を書き出しました"
