<#
.SYNOPSIS
    Generates crisp, transparent-background Microsoft Store MSIX visual assets
    from WiringSim's high-resolution application icon (WiringSim\Assets\app.ico).
#>
[CmdletBinding()]
param(
    [string]$SourceIconPath = "",
    [string]$OutputDir = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if ([string]::IsNullOrWhiteSpace($SourceIconPath)) {
    $SourceIconPath = Join-Path $scriptDir "..\WiringSim\Assets\app.ico"
}
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $scriptDir "Assets"
}

Add-Type -AssemblyName System.Drawing

$resolvedSource = (Resolve-Path $SourceIconPath).Path
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$resolvedOut = (Resolve-Path $OutputDir).Path

function Get-BestIconBitmap {
    param([string]$IcoPath)

    $bytes = [System.IO.File]::ReadAllBytes($IcoPath)
    if ($bytes.Length -lt 6) {
        throw "Invalid ICO file: $IcoPath"
    }

    $count = [BitConverter]::ToUInt16($bytes, 4)
    $bestIdx = -1
    $bestArea = -1
    $bestOffset = 0
    $bestSize = 0

    for ($i = 0; $i -lt $count; $i++) {
        $entryOffset = 6 + ($i * 16)
        $w = [int]$bytes[$entryOffset]
        if ($w -eq 0) { $w = 256 }
        $h = [int]$bytes[$entryOffset + 1]
        if ($h -eq 0) { $h = 256 }
        $imgSize = [BitConverter]::ToUInt32($bytes, $entryOffset + 8)
        $imgOffset = [BitConverter]::ToUInt32($bytes, $entryOffset + 12)
        $area = $w * $h

        if ($area -gt $bestArea) {
            $bestArea = $area
            $bestIdx = $i
            $bestOffset = [int]$imgOffset
            $bestSize = [int]$imgSize
        }
    }

    if ($bestIdx -ge 0 -and $bestSize -ge 8) {
        # Check PNG signature (89 50 4E 47)
        if ($bytes[$bestOffset] -eq 0x89 -and $bytes[$bestOffset + 1] -eq 0x50 -and
            $bytes[$bestOffset + 2] -eq 0x4E -and $bytes[$bestOffset + 3] -eq 0x47) {
            $ms = New-Object System.IO.MemoryStream($bytes, $bestOffset, $bestSize)
            try {
                $pngBmp = New-Object System.Drawing.Bitmap($ms)
                # Clone into detached 32bpp ARGB bitmap so MemoryStream can be disposed safely
                $clone = New-Object System.Drawing.Bitmap($pngBmp.Width, $pngBmp.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
                $g = [System.Drawing.Graphics]::FromImage($clone)
                try {
                    $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
                    $g.DrawImage($pngBmp, 0, 0, $pngBmp.Width, $pngBmp.Height)
                } finally {
                    $g.Dispose()
                    $pngBmp.Dispose()
                }
                return $clone
            } finally {
                $ms.Dispose()
            }
        }
    }

    $icon = New-Object System.Drawing.Icon($IcoPath, 256, 256)
    try {
        return $icon.ToBitmap()
    } finally {
        $icon.Dispose()
    }
}

function Save-CenteredPng {
    param(
        [System.Drawing.Bitmap]$Source,
        [int]$CanvasWidth,
        [int]$CanvasHeight,
        [int]$IconSize,
        [string]$DestinationPath
    )

    $dest = New-Object System.Drawing.Bitmap($CanvasWidth, $CanvasHeight, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($dest)
    $attrs = New-Object System.Drawing.Imaging.ImageAttributes
    try {
        $attrs.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

        $x = [int][Math]::Floor(($CanvasWidth - $IconSize) / 2.0)
        $y = [int][Math]::Floor(($CanvasHeight - $IconSize) / 2.0)
        $destRect = New-Object System.Drawing.Rectangle($x, $y, $IconSize, $IconSize)

        $g.DrawImage(
            $Source,
            $destRect,
            0, 0, $Source.Width, $Source.Height,
            [System.Drawing.GraphicsUnit]::Pixel,
            $attrs
        )

        $dest.Save($DestinationPath, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $attrs.Dispose()
        $g.Dispose()
        $dest.Dispose()
    }
}

$sourceBitmap = Get-BestIconBitmap -IcoPath $resolvedSource
try {
    Write-Host "Loaded source icon ($($sourceBitmap.Width)x$($sourceBitmap.Height)) from $resolvedSource"

    $specs = @(
        @{ Name = "StoreLogo.png";         W = 50;  H = 50;  Icon = 48  },
        @{ Name = "Square44x44Logo.png";   W = 44;  H = 44;  Icon = 42  },
        @{ Name = "Square150x150Logo.png"; W = 150; H = 150; Icon = 112 },
        @{ Name = "Wide310x150Logo.png";   W = 310; H = 150; Icon = 116 }
    )

    foreach ($spec in $specs) {
        $outPath = Join-Path $resolvedOut $spec.Name
        Save-CenteredPng -Source $sourceBitmap -CanvasWidth $spec.W -CanvasHeight $spec.H -IconSize $spec.Icon -DestinationPath $outPath
        $info = Get-Item $outPath
        Write-Host ("  Generated {0,-22} ({1}x{2}, {3:N0} bytes)" -f $spec.Name, $spec.W, $spec.H, $info.Length)
    }
} finally {
    $sourceBitmap.Dispose()
}
