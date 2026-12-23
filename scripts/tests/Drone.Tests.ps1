# Validate the hangar's content contract without a game installation.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../src'
$pack = Join-Path $src 'CommerceMod.ContentPack'
$changes = (Get-Content "$pack/content.json" -Raw | ConvertFrom-Json -AsHashtable).Changes
$id = 'tsxwslk.CommerceMod_DroneHangar'
$hangar = ($changes | Where-Object Target -eq 'Data/Buildings').Entries[$id]
if ($hangar.Builder -cne 'Robin' -or $hangar.DefaultAction -cne $id -or
    $hangar.BuildCondition -cne 'tsxwslk.CommerceMod_CanBuildDroneHangar' -or
    $hangar.BuildCost -ne 500000 -or $hangar.BuildDays -ne 3 -or $hangar.Size.X -ne 4 -or $hangar.Size.Y -ne 3) {
    throw 'Drone blueprint, placement condition or interaction changed.'
}
$materials = @{ '(O)709'=100; '(O)337'=10; '(O)787'=5 }
foreach ($entry in $hangar.BuildMaterials) {
    if ($materials[$entry.ItemId] -ne $entry.Amount) { throw "Unexpected cost: $($entry.ItemId)" }
    $materials.Remove($entry.ItemId)
}
if ($materials.Count) { throw 'Missing drone building materials.' }
if ($hangar.Chests.Count -ne 1 -or $hangar.Chests[0].Id -cne 'Gems' -or $hangar.Chests[0].Type -cne 'Load') {
    throw 'The reserve must not be a general-access remote chest.'
}
function Assert-Sheet($target, $width, $height) {
    $sheet = $changes | Where-Object Target -ceq $target
    $png = [IO.File]::ReadAllBytes((Join-Path $pack $sheet.FromFile))
    if ($sheet.Action -ne 'Load' -or [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,16)) -ne $width -or
        [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($png,20)) -ne $height) { throw "Invalid sprite: $target" }
}
Assert-Sheet $hangar.Texture 64 80
Assert-Sheet 'Mods/tsxwslk.CommerceMod/CompanionDrone' (4 * 24) 16
foreach ($locale in 'default','zh') {
    $names = Get-Content "$pack/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    $ui = Get-Content "$src/CommerceMod/i18n/$locale.json" -Raw | ConvertFrom-Json -AsHashtable
    if (!$names['drone-name'] -or !$names['drone-description']) { throw "Missing hangar text in $locale" }
    foreach ($key in 'title','launch','recall','mine','wood','guard','status','low','charge','store','permit','permit-confirm','hint',
        'overview','farm','battery','species','woodAreas','woodTypes','woodFarm','woodIsland','twig','bigStump','log',
        'mineAreas','mineFarm','mineIsland','rocks','boulder','ores','strategy0','strategy1','strategy2',
        'tool-help','scythe','crates','weeds','pasture','blueGrass','caveGrass','water','hoe','hoe-help','harvest','fruit','bees','laser','shield','emp','magnet','hold','overnight',
        'guardRange','woodRange','mineRange','waterRange','harvestRange','magnetRange','preview','reserve-only') {
        if (!$ui["drone.$key"]) { throw "Missing drone.$key in $locale" }
    }
    if ($ui['drone.power'] -notmatch '\{\{value\}\} / 10000$') { throw "Stale energy capacity in $locale" }
    foreach ($stat in 'hits','wood','rocks','soil','water','crops','mow') {
        if (!$ui['drone.today'].Contains("{{$stat}}")) { throw "Missing daily counter $stat in $locale" }
    }
    if ($locale -eq 'default') { $english = $ui; continue }
    foreach ($key in $english.Keys -like 'drone.*') {
        if (!$ui[$key]) { throw "Missing $key in $locale" }
        foreach ($token in [regex]::Matches($english[$key], '{{\w+}}')) {
            if (!$ui[$key].Contains($token.Value)) { throw "Missing $token in $locale $key" }
        }
    }
}
Write-Output 'PASS: drone hangar, materials, dedicated gem reserve, sprite sheets and menu translations.'
