# Original 36 x 12 place setting, rendered at the furniture's native 4x scale.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$colors = @{
    '#'='4B3947'; '+'='897681'; 'w'='FFFAE3'; 's'='BBC8CC'; 'b'='508AA7'; 'a'='95DDEC'; 't'='35718F'
}
$sheet = [Drawing.Bitmap]::new(36,12)
function Draw([int]$x, [int]$y, [string[]]$rows) {
    foreach ($row in $rows) {
        for ($i=0; $i -lt $row.Length; $i++) {
            $ch = [string]$row[$i]
            if ($ch -ne '.') { $sheet.SetPixel($x+$i,$y,[Drawing.ColorTranslator]::FromHtml('#'+$colors[$ch])) }
        }
        $y++
    }
}
Draw 6 2 @('w.w','w.s','ws+','.w+','.s+','.s+','.w+','.+.')
Draw 27 2 @('.w+','ws+','ws+','ss+','.w+','.s+','.w+','.+.')
Draw 31 0 @('.###.','#www#','#wab#','#waa#','#sab#','#bbt#','.###.')
foreach ($y in 9..11) {
    $inset = if ($y -eq 10) { 0 } else { 2 }
    for ($x=10+$inset; $x -lt 26-$inset; $x++) {
        $sheet.SetPixel($x,$y,[Drawing.Color]::FromArgb(100,58,22,32))
    }
}
$sheet.Save((Join-Path $PSScriptRoot '../src/CommerceMod.ContentPack/assets/PlaceSetting.png'),[Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
