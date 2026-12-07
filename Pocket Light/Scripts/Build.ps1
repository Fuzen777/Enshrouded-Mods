<#
.SYNOPSIS
Builds Pocket Light, a Kiln mod, and packs it for the Kiln Launcher.

.DESCRIPTION
Pocket Light puts a light on the player's character with nothing to equip: it plays the game's light-only effect on the character
through Kiln, and a key (K by default) switches it. Brightness, radius, color, position, flicker, far fade, an area light and Dusk to
Dawn are settings (kiln config pocket-light-client.json), applied while playing.

The script runs the light rule tests (tests\LightRulesTests), builds src\ against Kiln's assemblies in <game>\kiln\host, and puts the
mod folder in dist\pocket-light (kiln.mod.json, PocketLight.dll and its pdb, and blocks\area-light.json, the area light's effect).

With -Install it also packs that folder as Dist\Install\<Mod Name> <version>.zip (Scripts\InstallZip.ps1 of the Enshrouded
folder), to add through the Kiln Launcher; the mod's older zips there are deleted.
#>
[CmdletBinding()]
param(
    # Also pack the mod as a zip in Dist\Install, to add through the Kiln Launcher.
    [switch]$Install,
    [string]$GamePath = 'D:\SteamLibrary\steamapps\common\Enshrouded'
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path $PSScriptRoot -Parent
$sourceRoot = Join-Path $projectRoot 'src'
$manifestPath = Join-Path $sourceRoot 'kiln.mod.json'
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
$modRoot = Join-Path $projectRoot "dist\$($manifest.id)"
$kilnHost = Join-Path $GamePath 'kiln\host'
if (-not (Test-Path (Join-Path $kilnHost 'Kiln.Api.dll'))) { throw "Kiln's assemblies not found in $kilnHost." }

dotnet run -c Release --project (Join-Path $projectRoot 'tests\LightRulesTests')
if ($LASTEXITCODE -ne 0) { throw 'The light rule tests failed.' }

$buildRoot = Join-Path $projectRoot 'build'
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
# The mod's Kiln-built effects (the area light), read by Kiln at the game's start.
$blocksRoot = Join-Path $sourceRoot 'blocks'
if (Test-Path $blocksRoot) { Copy-Item $blocksRoot (Join-Path $modRoot 'blocks') -Recurse }
Write-Host "Built $modRoot ($($manifest.name) $($manifest.version))"

if ($Install) {
    # Packed for the Kiln Launcher, which keeps it in Kiln's Library; nothing is copied into the game folder.
    . (Join-Path $PSScriptRoot '..\..\..\Scripts\InstallZip.ps1')
    New-InstallZip -ModFolder $modRoot
}
