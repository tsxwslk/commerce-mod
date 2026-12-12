# Run with both powershell.exe (5.1) and pwsh to check launcher compatibility.
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'PlaytestMods.ps1')
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('CommerceMod-PlaytestMods-' + [guid]::NewGuid().ToString('N'))
$sourceRoot = Join-Path $testRoot 'Installed'
$targetRoot = Join-Path $testRoot 'Prepared'
$statePath = Join-Path $testRoot 'extra-mods.json'

function Assert-Check {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}

function New-FixtureManifest {
    param([string]$Folder, [string]$Json)
    $path = Join-Path $sourceRoot $Folder
    $null = New-Item -ItemType Directory -Path $path -Force
    [IO.File]::WriteAllText((Join-Path $path 'manifest.json'), $Json)
}

try {
    New-FixtureManifest 'ConsoleCommands' '{"UniqueID":"SMAPI.ConsoleCommands","Name":"Console Commands","Version":"4.5.2"}'
    New-FixtureManifest 'ContentPatcher' '{"UniqueID":"Pathoschild.ContentPatcher","Name":"Content Patcher","Version":"2.9.1"}'
    New-FixtureManifest 'Versioned-1.16.0\GenericModConfigMenu' @'
{
    /* Generated manifest header */
    "UniqueID": "spacechase0.GenericModConfigMenu",
    "Name": "Generic Mod Config Menu", // a comment after a property
    "Version": "1.16.0",
    "Description": "https://example.com/a // literal /* text */ and \"quotes\"",
    "UpdateKeys": ["Nexus:5098",],
}
'@
    New-FixtureManifest 'Versioned-Pack\[CP] Cornucopia Crops' @'
{
    "UniqueID":"Cornucopia.MoreCrops",
    "Name":"Cornucopia - More Crops",
    "Version":"1.6.3",
    "ContentPackFor":{"UniqueID":"Pathoschild.ContentPatcher"},
    "Dependencies":[
        {"UniqueID":"spacechase0.GenericModConfigMenu","MinimumVersion":"1.14.1"},
        {"UniqueID":"Missing.OptionalMod","IsRequired":false},
    ],
}
'@
    $plan = @(Resolve-PlaytestMods -ModsPath $sourceRoot -ExtraMods 'Generic Mod Config Menu','Cornucopia' -SkipEasyValley)
    Assert-Check ($plan.Count -eq 4) 'Could not resolve commented nested manifests and required dependencies.'
    $byId = @(Resolve-PlaytestMods -ModsPath $sourceRoot -ExtraMods 'Cornucopia.MoreCrops' -SkipEasyValley)
    Assert-Check (($plan.Id -join '|') -eq ($byId.Id -join '|')) 'Required dependency resolution differs from explicit selection.'
    $manifest = Read-PlaytestMod (Join-Path $sourceRoot 'Versioned-1.16.0\GenericModConfigMenu\manifest.json')
    Assert-Check ($manifest.Manifest.Description -eq 'https://example.com/a // literal /* text */ and "quotes"') 'Comment stripping changed string contents.'
    Sync-PlaytestMods -Plan $plan -ModsPath $targetRoot -StatePath $statePath
    $config = Join-Path $targetRoot 'GenericModConfigMenu\config.json'
    [IO.File]::WriteAllText($config, '{"keep":true}')
    Sync-PlaytestMods -Plan $plan -ModsPath $targetRoot -StatePath $statePath
    Assert-Check ([IO.File]::ReadAllText($config) -eq '{"keep":true}') 'Rerunning preparation overwrote the test config.'
    Sync-PlaytestMods -Plan @() -ModsPath $targetRoot -StatePath $statePath
    Assert-Check (-not (Test-Path -LiteralPath $config)) 'Deselected extra mod was not removed.'
    Assert-Check ([IO.File]::ReadAllText($statePath).Trim() -eq '[]') 'Empty managed state is not a JSON array.'
    Sync-PlaytestMods -Plan $plan -ModsPath $targetRoot -StatePath $statePath
    Assert-Check (Test-Path -LiteralPath (Join-Path $targetRoot '[CP] Cornucopia Crops\manifest.json')) 'Bracketed mod path was not copied.'
    Write-Host "PASS: PowerShell $($PSVersionTable.PSVersion) JSON comments, trailing commas, strings, nested mods, dependencies, config retention, and state round trips."
} finally {
    $resolved = [IO.Path]::GetFullPath($testRoot)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (-not $resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean a fixture outside the temporary folder: $resolved"
    }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
