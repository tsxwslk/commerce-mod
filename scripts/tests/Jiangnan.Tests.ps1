# Run with pwsh. Check the content pack independently of a game installation.
$ErrorActionPreference = 'Stop'
$pack = Join-Path $PSScriptRoot '../../src/CommerceMod.ContentPack'
$root = Get-Content -LiteralPath "$pack/content.json" -Raw | ConvertFrom-Json -AsHashtable
if (!($root.Changes | Where-Object FromFile -eq 'assets/Jiangnan.json')) { throw 'Jiangnan data not included' }
$data = (Get-Content -LiteralPath "$pack/assets/Jiangnan.json" -Raw | ConvertFrom-Json -AsHashtable).Changes
function Get-JiangnanEntries([string]$target, [int]$expected) {
    $entries = ($data | Where-Object Target -eq "Data/$target").Entries
    if ($entries.Count -ne $expected) { throw "Expected $expected entries for $target" }
    return $entries
}
$objects = Get-JiangnanEntries Objects 46
$crops = Get-JiangnanEntries Crops 7
$trees = Get-JiangnanEntries FruitTrees 4
$recipes = Get-JiangnanEntries CookingRecipes 15
$craft = Get-JiangnanEntries CraftingRecipes 1
$shops = Get-JiangnanEntries Shops 13
$mill = Get-JiangnanEntries Buildings 2
$prefix = 'tsxwslk.CommerceMod_JN'
$translations = foreach ($locale in 'default','zh') {
    Get-Content -LiteralPath "$pack/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
}
$dimensions = @{}
foreach ($load in $data | Where-Object Action -eq 'Load') {
    $png = [IO.File]::ReadAllBytes((Join-Path $pack $load.FromFile))
    $dimensions[$load.Target] = @(foreach ($offset in 16,20) {
        [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png, $offset))
    })
}
function Test-JiangnanSprite($item, $x, $y) {
    $w, $h = $dimensions[$item.Texture]
    if ($x -gt $w -or $y -gt $h) { throw "Out of bounds on $($item.Texture) at $x,$y" }
}
$used = @{}
foreach ($item in $objects.Values) {
    $slot = $item.SpriteIndex
    if ($used[$slot] -or $slot -lt 0 -or $item.Price -le 0) { throw "Check $($item.Name) sprite and price" }
    $used[$slot] = $true
    Test-JiangnanSprite $item ((1 + $slot % 8) * 16) ((1 + [Math]::Floor($slot / 8)) * 16)
}
foreach ($key in [regex]::Matches(($data | ConvertTo-Json -Depth 20), '\{\{i18n:([^}]+)\}\}')) {
    foreach ($language in $translations) {
        if (!$language[$key.Groups[1].Value]) { throw "Missing translation $key" }
    }
}
$shopPatch = $root.Changes | Where-Object { $_.Target -eq 'Data/Shops' -and $_.TargetField[0] -eq 'SeedShop' } | Select-Object -First 1
$seasonalCrops = ($root.Changes | Where-Object Target -eq 'Data/Crops').Entries
if ($shopPatch.Entries.Count -ne 51) { throw 'Expected 48 flower seeds and 3 spring seeds' }
foreach ($id in $shopPatch.Entries.Keys) {
    $season = $seasonalCrops[$id].Seasons[0]
    $gate = if ($id -like 'tsxwslk.CommerceMod_Garden*') { 'GardenUnlocked' } else { 'SpringSeedsUnlocked' }
    if ($shopPatch.Entries[$id].Condition -ne "SEASON $season, tsxwslk.CommerceMod_$gate") { throw "Check season and commission: $id" }
}
foreach ($id in $shops.Keys) {
    $row = $shops[$id]
    if (!$objects[$id] -or $row.ItemId -ne "(O)$id" -or $row.Condition -notmatch 'CommerceMod_JiangnanUnlocked' -or $row.Price -le 0) { throw "Bad shop entry $id" }
}
foreach ($id in $crops.Keys) {
    $crop = $crops[$id]
    $soy = $id -eq "${prefix}SoybeanSeeds"
    if ($soy -and ($crop.HarvestItemId -ne "${prefix}Soybean" -or ($crop.Seasons -join ',') -ne 'Spring,Summer' -or
        ($crop.DaysInPhase | Measure-Object -Sum).Sum -ne 7 -or $crop.SpriteIndex -ne 7 -or $shops[$id].Price -ne 35 -or
        $crop.HarvestMinStack -ne 2 -or $crop.HarvestMaxStack -ne 3)) { throw 'Invalid soybean crop' }
    if ($crop.IsPaddyCrop -eq $soy -or !$objects[$crop.HarvestItemId] -or !$shops[$id] -or $shops[$id].Condition -ne "tsxwslk.CommerceMod_JiangnanUnlocked, tsxwslk.CommerceMod_JiangnanSeed $($id.Substring($prefix.Length))") { throw "Bad crop $id" }
    Test-JiangnanSprite $crop 256 ((1 + [Math]::Floor($crop.SpriteIndex / 2)) * 32)
}
Test-JiangnanSprite $crops["${prefix}WildRiceSeeds"] 128 128 # alternate water bamboo row
foreach ($id in $trees.Keys) {
    $tree = $trees[$id]
    if (!$shops[$id] -or !$objects[$tree.Fruit[0].ItemId.Substring(3)]) { throw "Broken sapling $id" }
    Test-JiangnanSprite $tree 432 ((1 + $tree.TextureSpriteRow) * 80)
}
foreach ($rule in $mill.Values) {
    $inputTag = $rule.RequiredTags[0]
    if (!($objects.Values | Where-Object { $_.ContextTags -contains $inputTag }) -or !$objects[$rule.ProducedItems[0].ItemId.Substring(3)]) { throw "Invalid conversion $inputTag" }
}
$ingredients = @{}
foreach ($recipe in $recipes.GetEnumerator()) {
    $fields = $recipe.Value.Split('/')
    $parts = $fields[0].Split(' ')
    if ($fields[2] -ne $recipe.Key -or $objects[$fields[2]].Category -ne -7 -or $parts.Count % 2) { throw "Bad recipe $($recipe.Key)" }
    for ($i=0; $i -lt $parts.Count; $i+=2) {
        $material = $parts[$i]
        if (($material.StartsWith($prefix) -and !$objects[$material]) -or [int]$parts[$i+1] -lt 1) { throw "Bad ingredient $material" }
        $ingredients[$material] = $true
    }
}
foreach ($id in 'WaterChestnut','WildRice','RiceStem','Watershield','GorgonNut','Arrowhead','WaterCelery','Malan','Mugwort','Caltrop','Toon','Loquat','Bayberry','Osmanthus') {
    if (!$objects[$prefix+$id] -or ($id -ne 'WaterChestnut' -and !$ingredients[$prefix+$id])) { throw "Unused or missing $id" }
}
if ($recipes["${prefix}MalanTofu"] -ne "${prefix}Malan 1 ${prefix}Tofu 1 247 1/1 10/${prefix}MalanTofu/" -or
    $translations[1]['jiangnan.MalanTofu'] -ne '香干马兰头' -or !$shops["${prefix}Tofu"] -or !$craft["${prefix}Culture"]) { throw 'Missing tofu salad or culture' }
Write-Output 'PASS: 15 products, 15 dishes, 6 paddy crops, soybeans, 4 trees, 13 shop entries, mills, sprites and translations.'
