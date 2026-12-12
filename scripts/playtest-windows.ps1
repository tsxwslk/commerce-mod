param(
    [string]$GamePath = $env:STARDEW_GAME_PATH,
    [string[]]$ExtraMods = @(),
    [switch]$SkipEasyValley,
    [switch]$PrepareOnly
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

if (-not $GamePath) {
    $steamRoots = @(
        (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue).SteamPath
        (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -Name InstallPath -ErrorAction SilentlyContinue).InstallPath
        (Join-Path ${env:ProgramFiles(x86)} 'Steam')
    ) | Where-Object { $_ } | Select-Object -Unique

    $libraries = foreach ($root in $steamRoots) {
        $root
        $libraryFile = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $libraryFile -PathType Leaf) {
            $vdf = Get-Content -LiteralPath $libraryFile -Raw
            foreach ($match in [regex]::Matches($vdf, '"path"\s+"([^\"]+)"')) {
                $match.Groups[1].Value.Replace('\\', '\')
            }
        }
    }
    $GamePath = $libraries | ForEach-Object { Join-Path $_ 'steamapps\common\Stardew Valley' } |
        Where-Object { Test-Path -LiteralPath (Join-Path $_ 'StardewModdingAPI.exe') -PathType Leaf } |
        Select-Object -First 1
}

if (-not $GamePath -or -not (Test-Path -LiteralPath (Join-Path $GamePath 'StardewModdingAPI.exe') -PathType Leaf)) {
    throw 'StardewModdingAPI.exe was not found. Pass the game installation folder with -GamePath.'
}
$GamePath = (Resolve-Path -LiteralPath $GamePath).Path
$launcher = Join-Path $GamePath 'StardewModdingAPI.exe'

$playtest = Join-Path $repo 'bin\playtest-windows'
$mods = Join-Path $playtest 'Mods'
$appData = Join-Path $playtest 'config'
$gameData = Join-Path $appData 'StardewValley'
$null = New-Item -ItemType Directory -Path $playtest -Force

try {
    $launchLock = [IO.File]::Open((Join-Path $playtest 'playtest.lock'), 'OpenOrCreate', 'Write', 'None')
} catch [IO.IOException] {
    throw 'The Windows playtest is already running or its lock file is in use.'
}

try {
    $modProject = Join-Path $repo 'src\CommerceMod'
    $mapProject = Join-Path $repo 'src\CommerceMod.ContentPack'
    $hookProject = Join-Path $PSScriptRoot 'WindowsPlaytest\WindowsPlaytest.csproj'

    . (Join-Path $PSScriptRoot 'PlaytestMods.ps1')
    $gameMods = Join-Path $GamePath 'Mods'
    $plan = @(Resolve-PlaytestMods -ModsPath $gameMods -ExtraMods $ExtraMods -SkipEasyValley:$SkipEasyValley)

    & dotnet build (Join-Path $modProject 'CommerceMod.csproj') "-p:GamePath=$GamePath"
    if ($LASTEXITCODE -ne 0) { throw 'CommerceMod build failed.' }
    & dotnet build $hookProject "-p:GamePath=$GamePath"
    if ($LASTEXITCODE -ne 0) { throw 'Windows playtest isolation build failed.' }

    Sync-PlaytestMods -Plan $plan -ModsPath $mods -StatePath (Join-Path $playtest 'extra-mods.json')

    $code = Join-Path $mods 'CommerceMod'
    $maps = Join-Path $mods 'CommerceModMaps'
    $mapAssets = Join-Path $maps 'assets'
    $null = New-Item -ItemType Directory -Path $code, $mapAssets, $appData -Force
    Copy-Item -LiteralPath (Join-Path $modProject 'manifest.json'), (Join-Path $modProject 'bin\Debug\net6.0\CommerceMod.dll'), (Join-Path $modProject 'i18n') -Destination $code -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $mapProject 'manifest.json'), (Join-Path $mapProject 'content.json'), (Join-Path $mapProject 'i18n') -Destination $maps -Recurse -Force
    Get-ChildItem -LiteralPath (Join-Path $mapProject 'assets') -File | Where-Object Name -NotLike '.*' |
        Copy-Item -Destination $mapAssets -Force

    $hook = Join-Path $PSScriptRoot 'WindowsPlaytest\bin\Debug\net6.0\WindowsPlaytest.dll'
    Write-Host "Playtest mods:  $mods"
    Write-Host "Playtest saves: $(Join-Path $gameData 'Saves')"
    Write-Host "SMAPI log:      $(Join-Path $gameData 'ErrorLogs\SMAPI-latest.txt')"
    if ($PrepareOnly) {
        Write-Host 'Playtest files prepared; the game was not launched.'
        return
    }

    $launch = New-Object System.Diagnostics.ProcessStartInfo
    $launch.FileName = $launcher
    $launch.WorkingDirectory = $GamePath
    $launch.Arguments = '--use-current-shell --mods-path "' + $mods + '"'
    $launch.UseShellExecute = $false
    $launch.EnvironmentVariables['APPDATA'] = $appData
    $launch.EnvironmentVariables['COMMERCE_PLAYTEST_APPDATA'] = $appData
    $launch.EnvironmentVariables['DOTNET_STARTUP_HOOKS'] = $hook
    $process = [Diagnostics.Process]::Start($launch)
    try {
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "The playtest exited with code $($process.ExitCode)." }
    } finally {
        $process.Dispose()
    }
} finally {
    $launchLock.Dispose()
}
