# Shared by the Windows launcher and its preparation checks. Dot-sourcing does not launch the game.
function Read-PlaytestJson {
    param([string]$Path)

    $json = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
    # SMAPI manifests allow JSON comments and trailing commas, but Windows PowerShell 5.1 does not.
    # Match complete quoted strings first so URLs and comment-like text inside strings stay intact.
    $json = [regex]::Replace($json, '"(?:\\.|[^"\\])*"|/\*[\s\S]*?\*/|//[^\r\n]*',
        [System.Text.RegularExpressions.MatchEvaluator]{
            param($match)
            if ($match.Value.StartsWith('"')) { return $match.Value }
            return [regex]::Replace($match.Value, '[^\r\n]', ' ')
        })
    $json = [regex]::Replace($json, '"(?:\\.|[^"\\])*"|,\s*(?=[}\]])',
        [System.Text.RegularExpressions.MatchEvaluator]{
            param($match)
            if ($match.Value.StartsWith('"')) { return $match.Value }
            return $match.Value.Substring(1)
        })
    $json | ConvertFrom-Json -ErrorAction Stop
}

function Read-PlaytestMod {
    param([string]$ManifestPath)

    $manifest = Read-PlaytestJson -Path $ManifestPath
    if (-not $manifest.UniqueID) { throw "Missing UniqueID: $ManifestPath" }
    [pscustomobject]@{
        Id = [string]$manifest.UniqueID
        Name = [string]$manifest.Name
        Version = [version](([string]$manifest.Version -split '-', 2)[0])
        Directory = Split-Path -Parent ([IO.Path]::GetFullPath($ManifestPath))
        Manifest = $manifest
    }
}

function Get-PlaytestModCatalog {
    param([string]$ModsPath)

    $root = (Resolve-Path -LiteralPath $ModsPath).Path.TrimEnd('\') + '\'
    foreach ($file in Get-ChildItem -LiteralPath $root -Filter manifest.json -File -Recurse) {
        # SMAPI ignores dot-prefixed folders, including disabled mod installations.
        $relative = $file.FullName.Substring($root.Length)
        if (@($relative -split '[\\/]' | Where-Object { $_.StartsWith('.') }).Count) { continue }
        try { Read-PlaytestMod $file.FullName } catch {
            Write-Verbose "Skipping invalid manifest '$($file.FullName)': $_"
            continue
        }
    }
}

function Resolve-PlaytestMods {
    param([string]$ModsPath, [string[]]$ExtraMods = @(), [switch]$SkipEasyValley)

    $catalog = @(Get-PlaytestModCatalog $ModsPath)
    $installed = @{}
    foreach ($mod in $catalog) {
        if (-not $installed.ContainsKey($mod.Id) -or $mod.Version -gt $installed[$mod.Id].Version) {
            $installed[$mod.Id] = $mod
        }
    }

    $queue = New-Object 'System.Collections.Generic.Queue[object]'
    foreach ($id in @('SMAPI.ConsoleCommands', 'Pathoschild.ContentPatcher')) {
        if (-not $installed.ContainsKey($id)) { throw "Required mod $id was not found in $ModsPath." }
        $queue.Enqueue($installed[$id])
    }
    if (-not $SkipEasyValley -and $installed.ContainsKey('season.EasyValley')) {
        $queue.Enqueue($installed['season.EasyValley'])
    }

    foreach ($selector in $ExtraMods) {
        if ([string]::IsNullOrWhiteSpace($selector)) { throw 'An extra mod selector is empty.' }
        $path = if ([IO.Path]::IsPathRooted($selector)) { $selector } else { Join-Path $ModsPath $selector }
        if (Test-Path -LiteralPath $path -PathType Container) {
            $files = @(Get-ChildItem -LiteralPath $path -Filter manifest.json -File -Recurse)
            if (-not $files.Count) { throw "No mod manifest.json found under: $path" }
            foreach ($file in $files) { $queue.Enqueue((Read-PlaytestMod $file.FullName)) }
            continue
        }
        $matches = @($installed.Values | Where-Object {
            $_.Id -eq $selector -or $_.Name -eq $selector -or (Split-Path -Leaf $_.Directory) -eq $selector
        })
        # Cornucopia is a family of content packs, not a single folder. Keep the common abbreviation too.
        if (-not $matches.Count -and $selector -in @('Cornucopia', 'Cornucopi')) {
            $matches = @($installed.Values | Where-Object { $_.Id.StartsWith('Cornucopia.', [StringComparison]::OrdinalIgnoreCase) })
        }
        if (-not $matches.Count) {
            throw "Mod '$selector' was not found. Use its manifest Name, UniqueID, or installed folder path under '$ModsPath'."
        }
        if ($matches.Count -gt 1 -and $selector -notin @('Cornucopia', 'Cornucopi')) {
            throw "Mod '$selector' is ambiguous. Specify a UniqueID: $($matches.Id -join ', ')"
        }
        foreach ($mod in $matches) { $queue.Enqueue($mod) }
    }

    $selected = @{}
    while ($queue.Count) {
        $mod = $queue.Dequeue()
        if ($mod.Id -in @('tsxwslk.CommerceMod', 'tsxwslk.CommerceMod.Maps')) { continue }
        if ($selected.ContainsKey($mod.Id)) {
            if ($selected[$mod.Id].Directory -ne $mod.Directory) {
                throw "Conflicting copies of $($mod.Id) selected. Specify a single installation."
            }
            continue
        }
        $selected[$mod.Id] = $mod
        $requirements = @($mod.Manifest.Dependencies | Where-Object { $_ -and $_.IsRequired -ne $false })
        if ($mod.Manifest.ContentPackFor) { $requirements += $mod.Manifest.ContentPackFor }
        foreach ($requirement in $requirements) {
            $id = $requirement.UniqueID
            if ($id -in @('tsxwslk.CommerceMod', 'tsxwslk.CommerceMod.Maps')) { continue }
            $dependency = if ($selected.ContainsKey($id)) { $selected[$id] } else { $installed[$id] }
            if (-not $dependency) { throw "$($mod.Id) requires missing mod $id. Install it in '$ModsPath' first." }
            if ($requirement.MinimumVersion -and $dependency.Version -lt [version](($requirement.MinimumVersion -split '-', 2)[0])) {
                throw "$($mod.Id) requires $id >= $($requirement.MinimumVersion), but version $($dependency.Version) is installed."
            }
            $queue.Enqueue($dependency)
        }
    }

    $folders = @{}
    foreach ($mod in $selected.Values | Sort-Object Id) {
        $folder = switch ($mod.Id) {
            'SMAPI.ConsoleCommands' { 'ConsoleCommands' }
            'Pathoschild.ContentPatcher' { 'ContentPatcher' }
            default { Split-Path -Leaf $mod.Directory }
        }
        if ($folder -in @('CommerceMod', 'CommerceModMaps') -or $folders.ContainsKey($folder)) {
            throw "Selected mods have conflicting destination folder '$folder'."
        }
        $folders[$folder] = $true
        [pscustomobject]@{ Id = $mod.Id; Name = $mod.Name; Directory = $mod.Directory; Folder = $folder }
    }
}

function Sync-PlaytestMods {
    param([object[]]$Plan, [string]$ModsPath, [string]$StatePath)

    $root = [IO.Path]::GetFullPath($ModsPath).TrimEnd('\') + '\'
    $previous = @()
    if (Test-Path -LiteralPath $StatePath -PathType Leaf) {
        # 5.1 emits a JSON array as a single pipeline object; newer PowerShell enumerates it.
        $storedFolders = Get-Content -LiteralPath $StatePath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($null -ne $storedFolders) { $previous = @($storedFolders) }
    }
    $extras = @($Plan | Where-Object { $_.Id -notin @('SMAPI.ConsoleCommands', 'Pathoschild.ContentPatcher') })
    $planFolders = @($Plan | ForEach-Object { $_.Folder })
    $extraFolders = @($extras | ForEach-Object { $_.Folder })
    # Validate the entire plan and all managed cleanup paths before changing files.
    foreach ($folder in @($previous) + $planFolders) {
        if ([string]::IsNullOrWhiteSpace($folder) -or $folder -in @('.', '..', 'CommerceMod', 'CommerceModMaps') -or
            $folder.IndexOfAny([char[]]'\/') -ge 0 -or [IO.Path]::IsPathRooted($folder)) {
            throw "Invalid managed mod folder: '$folder'"
        }
        $target = [IO.Path]::GetFullPath((Join-Path $root $folder))
        if (-not $target.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "Mod path is outside playtest: $target" }
        if ((Test-Path -LiteralPath $target) -and ((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Managed mod destination must not be a symbolic link or junction: $target"
        }
    }
    foreach ($mod in $Plan) {
        $source = [IO.Path]::GetFullPath($mod.Directory).TrimEnd('\') + '\'
        $destination = [IO.Path]::GetFullPath((Join-Path $root $mod.Folder)).TrimEnd('\') + '\'
        if ($source.StartsWith($destination, [StringComparison]::OrdinalIgnoreCase) -or
            $destination.StartsWith($source, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Mod source and destination overlap: $source"
        }
        if (Test-Path -LiteralPath (Join-Path $destination 'manifest.json')) {
            $existing = Read-PlaytestMod (Join-Path $destination 'manifest.json')
            if ($existing.Id -ne $mod.Id) { throw "Destination already contains a different mod: $destination" }
        }
    }

    $null = New-Item -ItemType Directory -Path $root -Force
    # Record new folders before copying, so an interrupted preparation can be cleaned on the next run.
    $managed = @(@($previous) + $extraFolders | Sort-Object -Unique)
    ConvertTo-Json -InputObject $managed -Compress | Set-Content -LiteralPath $StatePath -Encoding UTF8
    foreach ($folder in $previous) {
        if ($planFolders -contains $folder) { continue }
        $target = [IO.Path]::GetFullPath((Join-Path $root $folder))
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    }
    foreach ($mod in $Plan) {
        $destination = Join-Path $root $mod.Folder
        $null = New-Item -ItemType Directory -Path $destination -Force
        Get-ChildItem -LiteralPath $mod.Directory -Force |
            Where-Object { $_.Name -ne 'config.json' -or -not (Test-Path -LiteralPath (Join-Path $destination 'config.json')) } |
            Copy-Item -Destination $destination -Recurse -Force
        Write-Host "Playtest mod:   $($mod.Name) ($($mod.Id))"
    }
    ConvertTo-Json -InputObject $extraFolders -Compress | Set-Content -LiteralPath $StatePath -Encoding UTF8
}
