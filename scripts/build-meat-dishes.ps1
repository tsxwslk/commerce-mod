# Original 16 x 16 pixel tiles in Data/Objects sprite order. Run with pwsh on Windows.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$colors = @{
    '#'='422337'; b='713039'; c='A34829'; d='D56A26'; o='F59B37'; y='FFD166'; i='FFF0AF'; w='FFFEEC'
    r='B71942'; p='F33A43'; h='FF9080'; f='F5B181'; m='B66755'; n='843E4B'; l='BEEC52'; g='5EAA36'; k='246044'
    s='643E55'; t='927388'; u='C3BCD5'; v='E4F0FF'; a='407AA1'; e='77C2D8'; j='304364'; x='6F4A8A'; z='C591CE'
}
$sheet = [Drawing.Bitmap]::new(80,16)
function Tile([int]$index, [string[]]$rows) {
    if ($rows.Count -ne 16) { throw "Invalid tile $index" }
    for ($y=0; $y -lt 16; $y++) {
        if ($rows[$y].Length -ne 16) { throw "Invalid row $index/$y" }
        for ($x=0; $x -lt 16; $x++) {
            $ch = [string]$rows[$y][$x]
            if ($ch -eq '.') { continue }
            if (!$colors[$ch]) { throw "Unknown color $ch" }
            $sheet.SetPixel($index*16+$x,$y,[Drawing.ColorTranslator]::FromHtml('#'+$colors[$ch]))
        }
    }
}
# Parsnip duck: golden drumstick and parsnip wedges in a blue bowl.
Tile 0 @(
'................'
'..........##....'
'.........#ww##..'
'......###.ivi#..'
'....##yoo#i##...'
'..##wyooddc###..'
'.#vidoodccbyiw#.'
'#wyioccbboywiiv#'
'#vowiiygklkdoye#'
'#ewyoddclgcyive#'
'.#evwwiiiiwwea#.'
'.#aeveeeeeeaaj#.'
'..#aaejjaejaj#..'
'...##aaeeaj##...'
'.....######.....'
'................'
)
# Tomato rabbit: red casserole, fresh tomato, pale pieces of braised rabbit.
Tile 1 @(
'................'
'.....##..#......'
'....#gl#kg#.....'
'...#rpgkgp#.#...'
'..#phprrpc#fi#..'
'.#ihrprcbfiiom#.'
'.#winbciyfmcpb#.'
'##ofmpyfmcrhpr##'
'#y#crppcbppy#yo#'
'#d#iyooddyyic#c#'
'.#coppppprrrb##.'
'..#phhprrrrcb#..'
'..#rprrrrccb#...'
'...##cbbbb##....'
'.....#####......'
'................'
)
# Mutton: two bone-in chops and orange yam cubes in a green clay pot.
Tile 2 @(
'................'
'...##....##.....'
'..#wi#..#wi#....'
'..#vi#..#vi#....'
'...#fm##bif##...'
'..#hfmbfofmnb#..'
'.#ifnnbfmmbyyo#.'
'#lgbyyobbbcyodk#'
'#klgodcyyogdckg#'
'.#kgldgodcllgk#.'
'.#ilgggllgggkk#.'
'.#glkgkkkkkkkj#.'
'..#kgllggggkj#..'
'...##kkkkkj##...'
'.....######.....'
'................'
)
# Roast goose: crisp glazed skin, whole cranberries and a white platter.
Tile 3 @(
'................'
'............##..'
'......####.#wi#.'
'....##iyoo#vi#..'
'...#oyyooddb#...'
'..#oyoodcdcc#...'
'..#dddcoyodcb##.'
'.#idccdyodcbbvw#'
'#wgcbcoccbbgrpv#'
'#glg#bbbbkgphrr#'
'#wphrrikglrrpru#'
'.#rrpwivwwvrwu#.'
'..#uvwwwwwvut#..'
'...##uuvuut##...'
'.....######.....'
'................'
)
# Winter root venison: dark gravy and cream root slices in a violet crock.
Tile 4 @(
'................'
'...........##...'
'.....###..#lg#..'
'...##fhb##kgk#..'
'..#imnmniiknb#..'
'.#winnbyiwbffn#.'
'.#yibffbyomnnn#.'
'##bnmhmbbniwiy##'
'#z#bnnniybyio#x#'
'#x#tzibbbbyzt#s#'
'.#xwvzzzzzzxts#.'
'.#xzzxxssxxxxs#.'
'..#xzsxzzxsxs#..'
'...##xssssx##...'
'.....######.....'
'................'
)
$sheet.Save((Join-Path $PSScriptRoot '../src/CommerceMod.ContentPack/assets/MeatDishes.png'),[Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
