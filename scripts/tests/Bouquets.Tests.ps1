# Run with pwsh from any directory. Verify the fixed-output assumptions used by BouquetQueue.
$ErrorActionPreference = 'Stop'
$pack = Join-Path $PSScriptRoot '../../src/CommerceMod.ContentPack'
$changes = (Get-Content -LiteralPath "$pack/content.json" -Raw | ConvertFrom-Json -AsHashtable).Changes
$items = ($changes | Where-Object Target -eq 'Data/Objects').Entries
$bench = ($changes | Where-Object Target -eq 'Data/Machines').Entries['(BC)tsxwslk.CommerceMod_BouquetWorkbench']
$translations = foreach ($locale in 'default', 'zh') {
    Get-Content -LiteralPath "$pack/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
}
$prices = @{ '591'=30; '597'=50; '376'=100; '593'=90; '421'=80; '595'=290; '418'=60; '771'=1 }
$used = @{}
$icons = @{}
$outputs = @{}
foreach ($season in 'Spring', 'Summer', 'Fall', 'Winter') {
    $rules = @($bench.OutputRules | Where-Object { $_.Id -match "^${season}Bouquet(_|$)" })
    if ($rules.Count -ne 9) { throw "Unexpected recipe count in $season" }
    foreach ($rule in $rules) {
        if ($rule.OutputItem.Count -ne 1 -or $rule.MinutesUntilReady -ne 60) { throw "Unexpected timing or output for $($rule.Id)" }
        $id = $rule.OutputItem[0].ItemId.Substring(3)
        $item = $items[$id]
        $slot = "$($item.Texture):$($item.SpriteIndex)"
        if (!$item -or $icons[$slot] -or $outputs[$id]) { throw "Missing or duplicate bouquet $id" }
        $icons[$slot] = $outputs[$id] = $true
        foreach ($field in $item.DisplayName, $item.Description) {
            $key = $field -replace '^\{\{i18n:|\}\}$', ''
            foreach ($text in $translations) {
                if (!$text[$key]) { throw "Missing translation $key" }
            }
        }
        $cost = 0
        $ingredients = @{}
        foreach ($part in @($rule.Triggers) + @($bench.AdditionalConsumedItems)) {
            $material = ($part.RequiredItemId ?? $part.ItemId).Substring(3)
            $price = $items[$material].Price ?? $prices[$material]
            if (!$price -or $ingredients[$material] -or $part.RequiredCount -lt 1) { throw "Invalid ingredient $material for $id" }
            $cost += $price * $part.RequiredCount
            $used[$material] = $ingredients[$material] = $true
        }
        if ($item.Price -le $cost) { throw "Bouquet $id does not cover ingredients" }
    }
}
$flowers = @($items.Keys | Where-Object { $_ -match '^tsxwslk\.CommerceMod_Garden' -and $_ -notmatch 'Seeds$' })
if ($flowers.Count -ne 48) { throw 'Unexpected number of flowers' }
foreach ($flower in $flowers) {
    if (!$used[$flower]) { throw "No bouquet uses $flower" }
}
Write-Output 'Verified 36 bouquets, 48 flowers, timers, prices, unique sprite slots and both translations.'
