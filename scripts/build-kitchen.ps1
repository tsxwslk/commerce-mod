# Five native 16 x 32 tiles: idle / cooking / refrigerator / closed overlay / open overlay.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$sheet = [Drawing.Bitmap]::new(80,32)
$palette = @{
    '#'='382D40'; 'v'='53445A'; 'd'='436079'; 't'='347B82'; 'a'='61ABB0'; 'l'='A9DFD5';
    's'='8FA3AE'; 'b'='BCD1D2'; 'w'='FFF4D5'; 'h'='E2EAE0'; 'c'='A95537'; 'o'='EC8840';
    'g'='FFCC65'; 'y'='FFF3AA'; 'r'='BC4641'; 'f'='669346'; 'p'='ADD367'; 'x'='67404A'
}
function Tile([int]$index,[int]$top,[string[]]$rows) {
    foreach ($row in $rows) {
        if ($row.Length -gt 16) { throw $row }
        for ($i=0; $i -lt $row.Length; $i++) {
            $ch = [string]$row[$i]
            if ($ch -ne '.') {
                if (!$palette[$ch]) { throw $ch }
                $sheet.SetPixel(16*$index+$i,$top,[Drawing.ColorTranslator]::FromHtml('#'+$palette[$ch]))
            }
        }
        $top++
    }
}
$stove = @(
    '.##############.',
    '#whhhhhhhhhhhhb#',
    '#bsdddsdddsddds#',
    '#ssvvvsvvvsvvvd#',
    '#dddddddddddddd#',
    '#whhhhhhhhhhhhb#',
    '#b#####bb#####s#',
    '##vdsdv##vdsdv##',
    '#b#####bb#####s#',
    '#hbbbbbbbbbbbbs#',
    '################',
    '#wbgxbgxbgxbgxs#',
    '#bsccsccsccsccd#',
    '#dddddddddddddd#',
    '#abwwwwwwwwwwsa#',
    '#ta##########at#',
    '#ta#vddvvvvd#at#',
    '#ta#ddvvvvdd#at#',
    '#ta#vvvvvddv#at#',
    '#ta##########at#',
    '#ttaaaaaaaaaatt#',
    '.##############.',
    '.#v#........#v#.',
    '.###........###.'
)
Tile 0 8 $stove
Tile 1 8 $stove
Tile 1 1 @(
    '...........h....',
    '......h...h.....',
    '.....h.....h....',
    '......h.........',
    '.......##.......',
    '.....##gg##.....',
    '....#wwhhhbs#...',
    '...#hhhhbbbbd#..',
    '...##########...',
    '.###oogggoooc##.',
    '.#v#gooooocc#v#.',
    '.###ogoooocc###.',
    '...#oooooccc#...',
    '...#cccccccx#...',
    '....########....',
    '...ogyyggyygo...',
    '....rooooor.....'
)
Tile 1 24 @('....xrrxrxxr....','....roorooro....','....ogyggggo....')
Tile 2 1 @(
    '..############..',
    '.#wwwwwwwwwwwh#.',
    '.#whhhhhhhhhhbs#',
    '#whhhhhhhhhhbbd#',
    '#bbbbbbbbbbbbsd#',
    '################',
    '#whaaaaaaaaaats#',
    '#wb#vvv#tyyytts#',
    '#wb#pff#taaatts#',
    '#hbbbbbbbbbbbbs#',
    '#b############s#',
    '#b#whhhhbwhhhsd#',
    '#b#whhhhbwhhhsd#',
    '#b#whhhhbwhhhsd#',
    '#b#whbbbbsbbbdd#',
    '#b#whhv#b#vhhbs#',
    '#b#whhg#b#ghhbs#',
    '#b#whhg#b#ghhbs#',
    '#b#whhg#b#ghhbs#',
    '#b#whhc#b#chhbs#',
    '#b#whhvvbvvhhbs#',
    '#b#whhhhbwhhhsd#',
    '#b#whhhhbwhhhsd#',
    '#b#whhhhbwhhhsd#',
    '#b#hbbbbbsbbbdd#',
    '#s############d#',
    '#taaaaaaaaaaaat#',
    '#tdvdvdvdvdvdvt#',
    '.##############.',
    '.#v#........#v#.',
    '.###........###.'
)
# Chest.draw composites the current lid over the whole closed cabinet.
Tile 4 12 @(
    '..#dllllllllld#.',
    '..#dlppplllwld#.',
    '..#dfpfpllwggd#.',
    '..#dfffrrowood#.',
    '..#hwwwwwwwwwb#.',
    '..#ddddddddddd#.',
    '..#dlllllbllld#.',
    '..#dlyllhwhhld#.',
    '..#dywyywwwwld#.',
    '..#hwwwwwwwwwb#.',
    '..#ddddddddddd#.',
    '..#dllpfllrpfd#.',
    '..#drrfoorfprd#.',
    '..#saaaaaaaaas#.'
)
$sheet.Save((Join-Path $PSScriptRoot '../src/CommerceMod.ContentPack/assets/Kitchen.png'),[Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()

# Wide range: fixed cabinet with four animated steam, fryer, burner and oven frames.
$sheet = [Drawing.Bitmap]::new(240,32)
$palette['m']='9B5434'; $palette['u']='D98D48'; $palette['i']='F6BE66'; $palette['k']='66343A'
function Paint([int]$x,[int]$y,[string[]]$rows) {
    foreach ($row in $rows) {
        if ($x -lt 0 -or $x+$row.Length -gt 48 -or $y -ge 32) {throw "Invalid range row: $x $y $row"}
        for ($i=0; $i -lt $row.Length; $i++) {
            $ch=[string]$row[$i]
            if ($ch -eq '.') {continue}
            if (!$palette[$ch]) {throw $ch}
            $sheet.SetPixel($frame*48+$x+$i,$y,[Drawing.ColorTranslator]::FromHtml('#'+$palette[$ch]))
        }
        $y++
    }
}
for ($frame=0;$frame -lt 5;$frame++) {
    Paint 0 6 @(
        ('.#'+('w'*44)+'#.'),
        ('.#'+('b'*44)+'#.'),
        ('.#'+('d'*44)+'#.'),
        ('.#'+('svvv'*11)+'#.'),
        ('.#'+('d'*44)+'#.'),
        ('#w'+('h'*44)+'b#'),
        ('#h'+('b'*44)+'s#'),
        ('#b'+('s'*44)+'d#'),
        ('#b'+('d'*44)+'d#'),
        ('#h'+('s'*44)+'s#'),
        ('#w'+('h'*44)+'b#'),
        ('#'+('d'*46)+'#'),
        ('#b'+('h'*44)+'s#'),
        ('#s'+('b'*44)+'d#'),
        ('#'+('d'*46)+'#'),
        ('#l'+('a'*44)+'t#'),
        ('#a'+('t'*44)+'d#'),
        ('#a'+('t'*44)+'d#'),
        ('#a'+('t'*44)+'d#'),
        ('#a'+('t'*44)+'d#'),
        ('#a'+('t'*44)+'d#'),
        ('#a'+('t'*44)+'d#'),
        ('#t'+('d'*45)+'#'),
        ('#'*48),
        '..#vd#........#vd#............#vd#........#vd#..',
        '..####........####............####........####..'
    )
    Paint 1 5 @(('#'*46))
    foreach ($x in 2,36) {
        Paint $x 21 @('lbbbbbbbsd','a#whhhhs#d','at######td','attttttttd','dddddddddd','lbbbbbbbsd','at######td','attttttttd')
    }
    Paint 13 21 @('d#wwwwwwwwwwwwwwwwww#d','d#bssssssssssssssssb#d','d####################d','d#vssddvvvssddvvvvvv#d','d#sddvvvvddvvvvvvvvv#d','d#dvvvvvvvvvvvvvvvvv#d','d####################d','dttttttttttttttttttttd')
    foreach ($x in 3,9,15,30,36,42) {Paint $x 18 @('xgx','xrc','ddd')}
    Paint 20 18 @('#vvvvvv#','#daddad#','dddddddd')
    foreach ($x in 2,13,24,36) {Paint $x 14 @('##########','.vddddddv.')}
    # Two-tier bamboo steamer, wire basket, enamel stockpot and skillet.
    Paint 1 4 @('....kkk....','..kkigikk..','.kiiyiiuuk.','kiyyyigiium','kmiuiuiuumk','kiiiiiiuumk','kummummummk','kgiuiuiiumk','kiiiiiiuumk','kummummummk','.kkkkkkkkk.')
    Paint 13 8 @('.......##..','.......#d#.','..#######d#','.#bsdssb##.','#sdsdsdsd#.','#dsdsdsds#.','.########..')
    Paint 22 6 @('.....###.....','...##hbs##...','..#whhhbbs#..','.###########.','##wgggooooc##','#v#oorrrrr#v#','###orrrrrc###','..#rrrrccx#..','...#######...')
    Paint 35 9 @('..........##','.........#d#','..######vd#.','.#vsdddv##..','#vddvvvdv#..','.########...')
    if ($frame -gt 0) {
        $n=$frame-1
        foreach ($x in 2,13,24,36) {
            $flame=if (($x+$n)%2) {'oygogygo'} else {'gogyygog'}
            Paint ($x+1) 15 @($flame)
        }
        Paint 14 24 @('#xrrccccrrxrrccccrrx#','#crooogoooccoogooorc#','#xrrrccrrrrrrccrrrrx#')
        Paint 20 19 @('#ggoogg#')
        Paint 14 10 @('..g..y..','.yigggyi','ogogigio')
        Paint 37 11 @('..hh..','.hwgwh','..wwh.')
        foreach ($x in 4,9,26,31) {
            $phase=($n+$x)%4
            Paint ($x+($phase%2)) (3-$phase) @('.w','hw','h.')
        }
        Paint (16+$n) (8-$n%3) @('y..g')
        Paint (38+$n) (8-$n) @('h.','.h')
        Paint (16+$n*4) 25 @('gyg')
    }
}
$sheet.Save((Join-Path $PSScriptRoot '../src/CommerceMod.ContentPack/assets/Range.png'),[Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
