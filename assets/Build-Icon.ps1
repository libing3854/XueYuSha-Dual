$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source=[Drawing.Bitmap]::FromFile((Join-Path $PSScriptRoot 'XueYuSha.png'))
$sizes=16,20,24,28,32,40,48,64,96,128,256
$stream=[IO.MemoryStream]::new()
$out=[IO.BinaryWriter]::new($stream)
try {
    if ($source.Width -ne $source.Height) { throw 'Expected a square PNG' }
    $out.Write([uint16]0)
    $out.Write([uint16]1)
    $out.Write([uint16]$sizes.Count)
    $stream.Position=6+16*$sizes.Count
    for($i=0; $i -lt $sizes.Count; $i++) {
        $n=$sizes[$i]
        $offset=$stream.Position
        $bmp=[Drawing.Bitmap]::new($n,$n,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $g=[Drawing.Graphics]::FromImage($bmp)
            try {
                $g.CompositingMode=[Drawing.Drawing2D.CompositingMode]::SourceCopy
                $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                $g.DrawImage($source,[Drawing.Rectangle]::new(0,0,$n,$n))
            } finally { $g.Dispose() }
            if($n -le 64) {
                # 32-bit BGRA DIB plus DWORD-aligned transparency mask for classic WinForms.
                $maskStride=4*[int][Math]::Ceiling($n/32.0)
                $mask=[byte[]]::new($maskStride*$n)
                $out.Write([int]40)
                $out.Write([int]$n)
                $out.Write([int](2*$n))
                $out.Write([uint16]1)
                $out.Write([uint16]32)
                $out.Write([byte[]]::new(24))
                for($row=0; $row -lt $n; $row++) {
                    for($x=0; $x -lt $n; $x++) {
                        $pixel=$bmp.GetPixel($x,($n-1-$row))
                        $out.Write([int]$pixel.ToArgb())
                        if($pixel.A -eq 0) {
                            $idx=$row*$maskStride+($x -shr 3)
                            $mask[$idx]=$mask[$idx] -bor (128 -shr ($x -band 7))
                        }
                    }
                }
                $out.Write($mask)
            } else {
                $frame=[IO.MemoryStream]::new()
                try {
                    $bmp.Save($frame,[Drawing.Imaging.ImageFormat]::Png)
                    $out.Write($frame.ToArray())
                } finally { $frame.Dispose() }
            }
        } finally { $bmp.Dispose() }
        $end=$stream.Position
        $stream.Position=6+16*$i
        $out.Write([byte]($n -band 255))
        $out.Write([byte]($n -band 255))
        $out.Write([uint16]0)
        $out.Write([uint16]1)
        $out.Write([uint16]32)
        $out.Write([uint32]($end-$offset))
        $out.Write([uint32]$offset)
        $stream.Position=$end
    }
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'XueYuSha.ico'),$stream.ToArray())
} finally { $out.Dispose(); $stream.Dispose(); $source.Dispose() }
