<#
.SYNOPSIS
Builds Focus Gain, a Kiln mod, and installs it as a Kiln drop-in.

.DESCRIPTION
Focus Gain (src\focus-gain-kiln, id focus-gain) changes focus per hit, the felling axe spin and special costs through Kiln's game data
service while playing. Its settings are in the Kiln menu and in the kiln config focus-gain.json.

The script builds the mod against Kiln's assemblies in <game>\kiln\host and puts the mod folder in dist\kiln\focus-gain
(kiln.mod.json, FocusGain.dll and its pdb).

With -Install it copies that folder to <game>\kiln\mods\focus-gain, where Kiln loads it as a drop-in, and switches off the Shroudforge
version (mods\tool-focus) by setting "enabled": false in its extended.mod.json in place (the file is a Vortex hardlink), since both
together would multiply focus twice. The game must be closed.

The Shroudforge Lua version (1.0.5) stays in src\tool-focus for reference.
#>
[CmdletBinding()]
param(
    # Also copy the mod into the game's Kiln drop-in folder (game closed).
    [switch]$Install,
    [string]$GamePath = 'D:\SteamLibrary\steamapps\common\Enshrouded'
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path $PSScriptRoot -Parent
$sourceRoot = Join-Path $projectRoot 'src\focus-gain-kiln'
$manifestPath = Join-Path $sourceRoot 'kiln.mod.json'
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
$modRoot = Join-Path $projectRoot "dist\kiln\$($manifest.id)"
$kilnHost = Join-Path $GamePath 'kiln\host'
if (-not (Test-Path (Join-Path $kilnHost 'Kiln.Content.dll'))) { throw "Kiln's assemblies not found in $kilnHost." }

$buildRoot = Join-Path $projectRoot 'build\focus-gain-kiln'
dotnet build $sourceRoot -c Release -nologo -v q "-p:Version=$($manifest.version)" "-p:KilnHost=$kilnHost" "-p:OutDir=$buildRoot\"
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

if (Test-Path $modRoot) { Remove-Item $modRoot -Recurse -Force }
New-Item -ItemType Directory -Force $modRoot | Out-Null
Copy-Item $manifestPath $modRoot
$iconPath = Join-Path $sourceRoot 'mod-icon.png'
if (Test-Path $iconPath) { Copy-Item $iconPath $modRoot }
foreach ($name in "$($manifest.entryAssembly)", [IO.Path]::ChangeExtension($manifest.entryAssembly, '.pdb')) {
    Copy-Item (Join-Path $buildRoot $name) $modRoot
}
Write-Host "Built $modRoot ($($manifest.name) $($manifest.version))"

if ($Install) {
    if (Get-Process enshrouded -ErrorAction SilentlyContinue) { throw 'The game is running: close it first, Kiln has the mod loaded.' }
    $dropinRoot = Join-Path $GamePath "kiln\mods\$($manifest.id)"
    if (Test-Path $dropinRoot) { Remove-Item $dropinRoot -Recurse -Force }
    Copy-Item $modRoot $dropinRoot -Recurse
    Write-Host "Installed in $dropinRoot"

    # The Shroudforge version: switched off in place, so the Vortex hardlink holds.
    $oldManifest = Join-Path $GamePath 'mods\tool-focus\extended.mod.json'
    if (Test-Path $oldManifest) {
        $text = [IO.File]::ReadAllText($oldManifest)
        $switched = [Text.RegularExpressions.Regex]::Replace($text, '"enabled"\s*:\s*true', '"enabled": false', 1)
        if ($switched -ne $text) {
            $stream = [IO.File]::Open($oldManifest, [IO.FileMode]::Open, [IO.FileAccess]::Write)
            try {
                $stream.SetLength(0)
                $bytes = (New-Object Text.UTF8Encoding $false).GetBytes($switched)
                $stream.Write($bytes, 0, $bytes.Length)
            } finally { $stream.Dispose() }
            Write-Host "Switched off the Shroudforge version in $oldManifest (remove it in Vortex to tidy up)"
        } else {
            Write-Host "The Shroudforge version in $oldManifest is already switched off"
        }
    }
}
