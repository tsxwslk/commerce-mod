# Content regression checks for old bar saves and the drink shop UI. No game install needed.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../src'
$pack = Join-Path $src 'CommerceMod.ContentPack'
$changes = (Get-Content "$pack/content.json" -Raw | ConvertFrom-Json -AsHashtable).Changes
$buildings = ($changes | Where-Object Target -eq 'Data/Buildings').Entries
$sheet = ($changes | Where-Object Target -eq 'Mods/tsxwslk.CommerceMod/BarDrinks').FromFile
$png = [IO.File]::ReadAllBytes((Join-Path $pack $sheet))
if ([Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,16)) -ne 9 * 18 -or
    [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,20)) -ne 12) { throw 'Expected nine 18x12 drink frames' }

$previous = $null
foreach ($suffix in 'Bar','LargeBar','DeluxeBar') {
    $id = "tsxwslk.CommerceMod_$suffix"
    $building = $buildings[$id]
    $condition = if ($previous) { "tsxwslk.CommerceMod_RestaurantCanUpgrade $previous" } else { 'tsxwslk.CommerceMod_RestaurantUnlocked' }
    if ($building.Builder -ne 'Robin' -or $building.BuildingToUpgrade -cne $previous -or $building.BuildCondition -cne $condition) {
        throw "Missing legacy blueprint or broken upgrade chain: $id"
    }
    $previous = $id
}
foreach ($locale in 'default','zh') {
    $names = Get-Content "$pack/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    $ui = Get-Content "$src/CommerceMod/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    foreach ($tier in 'bar','large-bar','deluxe-bar') {
        if (!$names["$tier-name"] -or !$names["$tier-description"]) { throw "Missing $tier text: $locale" }
    }
    foreach ($key in 'services.bar-menu','services.bar-drinks','services.bar-rename','services.branch-bar','bar.name-prompt',
        'bar.dining-open','bar.dining-closed','bar.prep-hint','bar.dishes-hint','bar.dishes-empty','bar.guest') {
        if (!$ui[$key]) { throw "Missing $key in $locale" }
    }
    foreach ($token in 'mode','opening','closing') {
        if (!$ui['bar.hours-summary'].Contains("{{$token}}")) { throw "Missing drink shop hours token: $token in $locale" }
    }
    if (!$ui['bar.guest'].Contains('{{number}}')) { throw "Missing drink shop buyer number in $locale" }
}
Write-Output 'PASS: legacy drink shop blueprints, upgrade chain, nine tabletop drinks and localized menus.'
