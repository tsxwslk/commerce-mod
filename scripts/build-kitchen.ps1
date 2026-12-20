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
