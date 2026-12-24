# Content checks for the two kitchen appliances; no game installation required.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../src'
$pack = Join-Path $src 'CommerceMod.ContentPack'
$changes = (Get-Content "$pack/content.json" -Raw | ConvertFrom-Json -AsHashtable).Changes
$shop = ($changes | Where-Object { $_.Target -eq 'Data/Shops' -and $_.TargetField[0] -eq 'Carpenter' }).Entries
$items = ($changes | Where-Object Target -eq 'Data/BigCraftables').Entries
$texture = 'Mods/tsxwslk.CommerceMod/Kitchen'
$png = [IO.File]::ReadAllBytes((Join-Path $pack ($changes | Where-Object Target -eq $texture).FromFile))
if ([Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,16)) -ne 80 -or
    [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,20)) -ne 32) { throw 'Expected five 16x32 kitchen frames' }
$range = $changes | Where-Object Target -eq 'Mods/tsxwslk.CommerceMod/Range'
$wide = [IO.File]::ReadAllBytes((Join-Path $pack $range.FromFile))
if ([Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($wide,16)) -ne 5 * 48 -or
    [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($wide,20)) -ne 32) { throw 'Expected idle and four active 48x32 range frames' }
$uiKeys = @('location','space','host','occupied','full','changed','stock','available','empty','batch','blocked','idle','running','hint','missing','capacity')
foreach ($locale in 'default','zh') {
    $names = Get-Content "$pack/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    $ui = Get-Content "$src/CommerceMod/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    foreach ($key in $uiKeys) {
        if (!$ui["kitchen.$key"]) { throw "Missing kitchen.$key in $locale" }
    }
    foreach ($token in 'name','times','servings','minutes','price') {
        if (!$ui['kitchen.batch'].Contains("{{$token}}")) { throw "Missing kitchen.batch token: $token in $locale" }
    }
    foreach ($device in 'Stove','Fridge') {
        $id = "tsxwslk.CommerceMod_Commercial$device"
        $item = $items[$id]
        $slot = if ($device -eq 'Stove') { 0 } else { 2 }
        if ($item.Texture -ne $texture -or $item.SpriteIndex -ne $slot -or $item.CanBePlacedOutdoors -ne $false -or
            $shop[$id].ItemId -ne "(BC)$id" -or $shop[$id].Condition -ne 'tsxwslk.CommerceMod_RestaurantUnlocked' -or
            $shop[$id].Price -le 0) { throw "Invalid kitchen equipment or shop entry: $device" }
        foreach ($field in $item.DisplayName,$item.Description) {
            if ($field -notmatch '^\{\{i18n:(.+)\}\}$' -or !$names[$Matches[1]]) { throw "Missing $device text: $locale / $field" }
        }
    }
}
Write-Output 'PASS: commercial stove, fridge, kitchen frames, Robin shop unlock and translations.'
