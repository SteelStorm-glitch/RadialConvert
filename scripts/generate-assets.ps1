param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\src\RadialConvert.Package\Assets")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

if (-not (Test-Path $OutDir)) {
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
}

function New-RadialLogoBitmap {
    param([int]$Size)
    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $cx = $Size / 2.0
    $cy = $Size / 2.0
    $outerR = $Size * 0.44
    $innerR = $Size * 0.21
    $hubR = $Size * 0.14

    # Dark rounded circular backing
    $bgRect = New-Object System.Drawing.RectangleF(($cx - $outerR), ($cy - $outerR), ($outerR * 2), ($outerR * 2))
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(245, 22, 26, 36))
    $g.FillEllipse($bgBrush, $bgRect)
    $bgBrush.Dispose()

    # Draw 4 radial ring arcs (one highlighted in bright accent blue)
    $ringR = ($outerR + $innerR) / 2.0
    $ringW = [Math]::Max(2.0, ($outerR - $innerR) * 0.80)
    $arcRect = New-Object System.Drawing.RectangleF(($cx - $ringR), ($cy - $ringR), ($ringR * 2), ($ringR * 2))

    $angles = @(-130, -40, 50, 140)
    for ($i = 0; $i -lt $angles.Count; $i++) {
        $color = if ($i -eq 1) {
            [System.Drawing.Color]::FromArgb(255, 79, 140, 255)
        } else {
            [System.Drawing.Color]::FromArgb(255, 58, 67, 88)
        }
        $pen = New-Object System.Drawing.Pen($color, $ringW)
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Flat
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Flat
        $g.DrawArc($pen, $arcRect, $angles[$i], 76)
        $pen.Dispose()
    }

    # Outer accent fan arc (top-right, inspired by user sketch)
    $fanR = $Size * 0.47
    $fanW = [Math]::Max(1.5, $Size * 0.065)
    $fanRect = New-Object System.Drawing.RectangleF(($cx - $fanR), ($cy - $fanR), ($fanR * 2), ($fanR * 2))
    $fanPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 132, 178, 255), $fanW)
    $g.DrawArc($fanPen, $fanRect, -55, 65)
    $fanPen.Dispose()

    # Center bright hub dot
    $hubRect = New-Object System.Drawing.RectangleF(($cx - $hubR), ($cy - $hubR), ($hubR * 2), ($hubR * 2))
    $hubBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 240, 244, 252))
    $g.FillEllipse($hubBrush, $hubRect)
    $hubBrush.Dispose()

    $g.Dispose()
    return $bmp
}

function Save-Png {
    param([int]$Size, [string]$Path)
    $bmp = New-RadialLogoBitmap -Size $Size
    $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

function Save-MultiSizeIco {
    param([string]$Path)
    $sizes = @(16, 32, 48, 256)
    $pngBlobs = @()
    foreach ($sz in $sizes) {
        $bmp = New-RadialLogoBitmap -Size $sz
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngBlobs += ,($ms.ToArray())
        $ms.Dispose()
        $bmp.Dispose()
    }

    $fs = [System.IO.File]::Create($Path)
    $bw = New-Object System.IO.BinaryWriter($fs)
    # ICONDIR
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$sizes.Count)

    $offset = 6 + (16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sz = $sizes[$i]
        $blob = $pngBlobs[$i]
        $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $bw.Write($dim)          # width
        $bw.Write($dim)          # height
        $bw.Write([byte]0)       # color count
        $bw.Write([byte]0)       # reserved
        $bw.Write([uint16]1)     # planes
        $bw.Write([uint16]32)    # bpp
        $bw.Write([uint32]$blob.Length)
        $bw.Write([uint32]$offset)
        $offset += $blob.Length
    }
    foreach ($blob in $pngBlobs) {
        $bw.Write($blob)
    }
    $bw.Flush()
    $bw.Dispose()
    $fs.Dispose()
}

Save-Png -Size 44  -Path (Join-Path $OutDir "Square44x44Logo.png")
Save-Png -Size 150 -Path (Join-Path $OutDir "Square150x150Logo.png")
Save-Png -Size 50  -Path (Join-Path $OutDir "StoreLogo.png")
Save-MultiSizeIco -Path (Join-Path $OutDir "app.ico")

Write-Output "Generated RadialConvert assets in $OutDir"
