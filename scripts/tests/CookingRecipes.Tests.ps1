# Run with pwsh; no game installation required.
$ErrorActionPreference = 'Stop'
$pack = Join-Path $PSScriptRoot '../../src/CommerceMod.ContentPack'
$changes = (Get-Content "$pack/content.json" -Raw | ConvertFrom-Json -AsHashtable).Changes
$jiangnan = (Get-Content "$pack/assets/Jiangnan.json" -Raw | ConvertFrom-Json -AsHashtable).Changes
$recipes = @{}
$objects = @{}
foreach ($change in ($changes + $jiangnan)) {
    if ($change.Target -eq 'Data/CookingRecipes') { $recipes += $change.Entries }
    if ($change.Target -eq 'Data/Objects' -and !$change.TargetField) { $objects += $change.Entries }
}
$prefix = 'tsxwslk.CommerceMod_'
$platter = $prefix + 'MeatTastingPlatter'
if ($recipes.Count -ne 30 -or $recipes[$platter] -ne "${prefix}MeatTrialPack 1 176 1 184 1/1 10/$platter/") {
    throw 'Expected 29 permanent recipes plus one temporary tasting platter'
}
$shop = ($changes | Where-Object { $_.Target -eq 'Data/Shops' -and $_.TargetField[0] -eq 'AnimalShop' -and $_.Entries[$prefix+'MeatTrialPack'] }).Entries
$translations = foreach ($locale in 'default','zh') {
    Get-Content "$pack/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    $ui = Get-Content "$PSScriptRoot/../../src/CommerceMod/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($ui['restaurant.dish-price'] -notlike '*{{percent}}*{{price}}*') { throw "Missing price tokens: $locale" }
}
$slots = @{}
foreach ($atlas in 'MeatSupply','MeatCuts','MeatDishes') {
    $texture = "Mods/tsxwslk.CommerceMod/$atlas"
    $asset = ($changes | Where-Object Target -eq $texture).FromFile
    $png = [IO.File]::ReadAllBytes((Join-Path $pack $asset))
    $width = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,16))
    $height = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,20))
    foreach ($item in $objects.Values | Where-Object Texture -eq $texture) {
        $slot = $item.SpriteIndex
        if ($slot -lt 0 -or $slot -ge [Math]::Floor($width/16)*[Math]::Floor($height/16) -or $slots["$texture/$slot"]) {
            throw "Invalid or repeated sprite: $texture/$slot"
        }
        $slots["$texture/$slot"] = $true
        foreach ($token in $item.DisplayName, $item.Description) {
            if ($token -notmatch '^\{\{i18n:([^}]+)\}\}$') { throw "Invalid translation token: $token" }
            foreach ($lang in $translations) {
                if (!$lang[$Matches[1]]) { throw "Missing translation: $token" }
            }
        }
    }
}
# Dish, cut, garnish, menu base price, atlas, sprite slot.
$menu = @(
    @('ChickenRoast', 'ChickenMeat', 247, 460, 'MeatSupply', 5),
    @('BeefStew', 'Beef', 192, 620, 'MeatSupply', 6),
    @('PorkChop', 'Pork', 247, 540, 'MeatSupply', 7),
    @('ParsnipDuck', 'DuckMeat', 24, 480, 'MeatDishes', 0),
    @('TomatoRabbit', 'RabbitMeat', 256, 540, 'MeatDishes', 1),
    @('YamMutton', 'Mutton', 280, 750, 'MeatDishes', 2),
    @('CranberryGoose', 'GooseMeat', 282, 700, 'MeatDishes', 3),
    @('WinterRootVenison', 'Venison', 412, 820, 'MeatDishes', 4)
)
if ($shop["${prefix}MeatTrialPack"].AvailableStock -ne 3) { throw 'Trial packs should stay limited' }
foreach ($row in $menu) {
    $dish, $cut, $side, $price, $atlas, $slot = $row
    $meat = $prefix + $cut
    $id = $prefix + $dish
    $item = $objects[$id]
    if ($shop[$meat].ContainsKey('AvailableStock')) { throw "Expected unlimited meat: $cut" }
    if ($shop[$meat].ItemId -ne "(O)$meat" -or $shop[$meat].Condition -ne "${prefix}MeatSupplyUnlocked" -or $objects[$meat].Category -ne -14) { throw "Invalid meat: $cut" }
    if ($recipes[$id] -ne "$meat 1 $side 1/1 10/$id/") { throw "Invalid recipe: $dish" }
    if ($item.Type -ne 'Cooking' -or $item.Category -ne -7 -or $item.Price -ne $price -or
        $item.Texture -ne "Mods/tsxwslk.CommerceMod/$atlas" -or $item.SpriteIndex -ne $slot) { throw "Invalid dish: $dish" }
}
Write-Output 'PASS: 29 permanent dishes, temporary platter, 8 meat recipes, Marnie supplies, sprites and translations.'
