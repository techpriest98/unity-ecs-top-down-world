param(
    [Parameter(Mandatory=$true)][string]$Source,
    [string]$Output = (Join-Path $PSScriptRoot '../../../Art/UI/Icons/resin_world.png')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$inputImage = [System.Drawing.Bitmap]::new($Source)
$result = [System.Drawing.Bitmap]::new(32,12,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
try {
    # Exact nearest-neighbour sampling; hard alpha avoids glow/soft pixels.
    for ($y=0;$y -lt 12;$y++) {
        for ($x=0;$x -lt 32;$x++) {
            $sx=[Math]::Min($inputImage.Width-1,[int][Math]::Floor(($x+.5)*$inputImage.Width/32))
            $sy=[Math]::Min($inputImage.Height-1,[int][Math]::Floor(($y+.5)*$inputImage.Height/12))
            $color=$inputImage.GetPixel($sx,$sy)
            $pixel=if($color.A -ge 200){[System.Drawing.Color]::FromArgb(255,$color.R,$color.G,$color.B)}else{[System.Drawing.Color]::Transparent}
            $result.SetPixel($x,$y,$pixel)
        }
    }
    $result.Save([System.IO.Path]::GetFullPath($Output),[System.Drawing.Imaging.ImageFormat]::Png)
} finally { $inputImage.Dispose(); $result.Dispose() }
