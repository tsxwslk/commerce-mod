# Original 1x pixel sprites. The game scales the hangar by 4 and the companion by 3.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '../src/CommerceMod.ContentPack/assets'
$palette = @{
    k='302334'; d='59333B'; b='894238'; t='B85B32'; o='E5833C'; a='FFAF50'; y='FFDC79'; w='FFF4C9'
    n='19263F'; p='283757'; u='365280'; c='4475A1'; f='63A4BF'; s='AEDCE1'; l='FFFFFF'; v='22D3E6'; g='99FFF1'; r='F65042'
}
foreach($key in @($palette.Keys)) { $palette[$key]=[Drawing.ColorTranslator]::FromHtml('#'+$palette[$key]) }
function Box($x,$y,$width,$height,$ink) {
    for($i=$x;$i -lt $x+$width;$i++) { for($j=$y;$j -lt $y+$height;$j++) { $bmp.SetPixel($i,$j,$palette[$ink]) } }
}
function Pixels($x,$y,$rows) {
    foreach($row in $rows) {
        for($i=0;$i -lt $row.Length;$i++) { if($row[$i] -ne '.') { Box ($x+$i) $y 1 1 ([string]$row[$i]) } }
        $y++
    }
}
function Save($name) { $bmp.Save((Join-Path $out "$name.png"),[Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose() }
$bmp=[Drawing.Bitmap]::new(64,80)
# Stone foundation and recessed plank walls
Box 3 38 58 41 k; Box 4 41 56 36 d
foreach($x in 5,12,19,26,33,40,47,54) {
    Box $x 44 5 25 b; Box $x 51 5 16 t; Box $x 54 1 12 o
    Box ($x+3) (54+$x%6) 1 6 b
}
Box 6 45 52 6 k; Box 6 51 52 2 d
foreach($x in 3,13,23,33,43,53) {
    Box $x 71 9 7 k; Box ($x+1) 72 8 5 u; Box ($x+1) 72 8 2 f; Box ($x+2) 72 4 1 s
}
# Landing deck, ochre caution stripes, pale circular landing marker
Box 7 65 39 14 k; Box 8 66 37 11 p; Box 10 68 33 6 u; Box 9 75 35 1 c
foreach($x in 10,15,20,25,30,35,40) {Box $x 77 3 1 a; Box ($x+1) 76 3 1 y}
Pixels 15 66 @('.....ffffffffffff.....','...fs............sf...','.fs.....w....w.....sf.','s.......wwwwww.......s','.fs.....w....w.....sf.','...fs............sf...','.....ffffffffffff.....')
# Timber columns, bolts, footings
foreach($x in 3,41,56) {
    Box $x 43 5 31 k;Box ($x+1) 49 3 21 t;Box ($x+1) 52 1 16 a;Box ($x+3) 50 1 19 b
    foreach($y in 50,66) {Box $x $y 5 4 k;Box ($x+1) ($y+1) 3 2 u;Box ($x+2) ($y+1) 1 1 s}
    Box $x 70 5 3 p;Box $x 70 5 1 f
}
# Power cabinet with a cut crystal behind glass
Box 45 48 13 24 k; Box 46 49 11 21 u; Box 46 50 1 19 f; Box 47 51 9 15 n
Pixels 47 52 @('....s....','...sgf...','..sggvc..','.slggvvc.','slgggvvvc','.sgvvvvc.','..fvvvc..','...fvc...','....c....','.........','.gggggvv.','.........','.gggggvv.')
Box 48 67 7 2 p; Box 49 67 5 1 s
# Copper flashing and layered blue sheet-metal roof
for($i=0;$i -lt 27;$i++) {
    $x=[math]::Floor((26-$i)*0.46);$y=16+$i
    Box $x $y (64-2*$x) 1 k;Box ($x+2) $y (60-2*$x) 1 u
    foreach($j in 0..5) {
        $r=[math]::Round(32+($j-2.5)*(6.5+$i*0.126));Box $r $y 2 1 p; Box ($r-1) $y 1 1 f
    }
    if($i%8 -eq 6) {Box ($x+2) $y (60-2*$x) 1 p}
    if($i%8 -eq 7) {Box ($x+2) $y (60-2*$x) 1 c}
    Box ($x+1) $y 2 1 o; Box (61-$x) $y 2 1 b
}
Box 10 14 44 4 k;Box 11 15 42 2 t;Box 12 15 40 1 a
Box 0 42 64 6 k;Box 1 43 62 3 b;Box 1 43 62 1 a;Box 3 46 58 1 d
foreach($x in 3,10,38,44,54,59) {Box $x 44 2 1 y}
# Antenna, status beacon and winged gem sign
Box 47 5 3 10 k; Box 48 5 1 9 f; Box 44 12 9 4 k; Box 45 13 7 2 c
Pixels 45 1 @('..kkk..','.kyrrok','kwwrrrk','kyrrrbk','.kbbbk.','..kkk..')
Pixels 13 36 @('..........kkkkkkkk..........','.........koyyyyyyok.........','kkkkkkkkkoywwwwwwyokkkkkkkkk','kwwwwwwwkoonnnnnnookwwwwwwwk','.kaaaaaakoonggggnookaaaaaak.','..kkkkkkkoonlvvvnookkkkkkk..','...kyyyyktonfvvcnotkyyyyk...','....kkkkkktonvvnotkkkkkk....','..........ktonnotk..........','...........ktootk...........','............kkkk............')
Save 'DroneHangar'
# Four rotor positions; the first doubles as the parked frame and inventory icon.
$bmp=[Drawing.Bitmap]::new(96,16)
foreach($i in 0..3) {
    $x=24*$i
    foreach($offset in 0,15) {
        $rotors=@('kffffffsk','..kfsfk..','kssfffffk','...ksk...')
        Pixels ($x+$offset) 1 @($rotors[$i],'....k....','..kkkkk..','.kyyyook.','.kootbbk.','..knnnk..','...kvk...')
    }
    Pixels ($x+4) 4 @('.....kkkkkk.....','...kkwwwwwwkk...','kkkyaaaayyyookkk','kukoottttooobkuk','.kkknnnnnnnnkkk.','..knuggnnggunk..','..knuvvnnvvunk..','...kpuccccupk...','....kkfggfkk....','...kp.kkkk.pk...','..kkk......kkk..')
}
Save 'CompanionDrone'
