# Original tabletop sprites. Each 18 x 12 frame includes the serving and its cork mat.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$sheet = [Drawing.Bitmap]::new(162,12)
$colors = @{
    '#'='48273B'; 'v'='532455'; 'p'='853573'; 'r'='BB3658'; 'q'='FA6680';
    'w'='FFF9DE'; 's'='B2C5CB'; 'b'='64758E'; 'm'='80BDB3'; 'u'='38657B';
    'c'='944027'; 'o'='DA7027'; 'a'='FAAB29'; 'g'='FFDB62'; 'y'='FFF5A9';
    't'='B87346'; 'l'='EAA968'; 'h'='FFDC9B'; 'd'='763941';
    'k'='532C25'; 'f'='793D2B'; 'e'='C38250'; 'n'='45673B'; 'z'='8EB944'; 'i'='D8EB78'
}
function Paint([int]$frame, [int]$x, [int]$y, [string[]]$rows) {
    foreach ($row in $rows) {
        if ($x + $row.Length -gt 18) { throw $row }
        for ($i = 0; $i -lt $row.Length; $i++) {
            $key = [string]$row[$i]
            if ($key -eq '.') { continue }
            if (!$colors[$key]) { throw $key }
            $sheet.SetPixel($frame * 18 + $x + $i, $y, [Drawing.ColorTranslator]::FromHtml('#' + $colors[$key]))
        }
        $y++
    }
}
foreach ($frame in 0..8) {
    Paint $frame 0 8 @('..tttttttttttttt..','.lhhhhhhhhhhhhhhl.','.tllllllllllllllt.','..dddddddddddddd..')
}
# Wine with a stemmed glass.
Paint 0 2 0 @('..###..','..#g#..','..#v#..','..#p#..','.#spv#.','#wpprv#','#plhhp#','#phrrv#','#plhhv#','#vppvv#','.#####.')
Paint 0 10 3 @('bssssb','sw..ws','sqqrrb','srrrvb','.bvvb.','..ws..','..ws..','.bwwb.')
# Honey mead jug and goblet.
Paint 1 1 0 @('...###...','..#ogo#..','...#g#...','.##gag##.','#wygac#o#','#wgaao#.#','#yaghgc#.','#gaohoc#.','#aaoooc#.','.#oocc#..','..####...')
Paint 1 11 4 @('bssssb','swggas','sygaob','.boob.','..ws..','..ws..','.bwwb.')
# Amber beer and pale ale, served in different mugs.
Paint 2 3 1 @('..###.##....','.#www#ww#...','#wwwwwww###.','#swwyyws#ws#','#ogaoocc#.#b','#oyaogoc#.#b','#ogaooocwws#','#coooocc###.','#sbbbbbs#...','.#######....')
Paint 3 3 0 @('....###.....','..##www##...','.#wwwwwww#..','#wwwywwyws#.','#swwswwsss##','#wygyywga#ws','#wgagyaga#.b','#sgyagggo#wb','#sgggaggo##.','#sbbbbbbs#..','.########...')
# Porcelain coffee mug and a smaller espresso cup with a saucer.
Paint 4 2 0 @('....w..s.....','...s..w......','....w..s.....','..bwwwwwb....','.swfekkkws...','.wwkkkkkwwsb.','.swwwwwwsb.wb','.swwwwwssb.sw','..swwwssbbsb.','..bssssbb....','...bbbbb.....')
Paint 5 2 2 @('.....w.s......','....s.w.......','...bwwwwb.....','..swfkkkwsbb..','..swkkkfsb.wb.','..bwwwwssbsb..','.bwswwssbbswb.','bswsbbbbsswwsb','.bssssssssssb.','...bbbbbbbb...')
# Green tea in a celadon bowl with a sprig on the rim.
Paint 6 3 1 @('.........nn.','..nn....nizn','..nzn..nzzn.','..bwnnnwnb..','.swizzznnws.','.swnnnnnnws.','.mwwwwwwssm.','..mwwwwssu..','...ummmmu...','....uuuu....')
# Tall juice glasses with striped straws and contrasting fruit garnishes.
Paint 7 4 0 @('......qr..','.....w....','..aa.q....','.gyga....b','bayyagwwws','swaggggabs','.swyagaoo.','.swagaaob.','.swaaaocb.','.swoooccb.','..bssssb..')
Paint 8 4 0 @('.....mm...','....w.....','....m..zn.','....w.nin.','bwwwwwnrrb','swqqqrrqrp','.swrrrppb.','.swqrprpb.','.swrrprvb.','.srppvvvb.','..bssssb..')
$sheet.Save((Join-Path $PSScriptRoot '../src/CommerceMod.ContentPack/assets/BarDrinks.png'),[Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
