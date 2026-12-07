<#
.SYNOPSIS
Builds Auto Doors, a Kiln mod, and packs it for the Kiln Launcher.

.DESCRIPTION
Auto Doors opens the doors of a base as a player, a survivor or the build camera comes near and closes them once everyone has left,
through the game's own toggle event (the mod's ECS program door_toggle, src\kiln.programs.json).

The script builds src\ against Kiln's assemblies in <game>\kiln\host and puts the mod folder in dist\auto-doors-kiln (kiln.mod.json,
kiln.programs.json, mod-icon.png, AutoDoorsKiln.dll and its pdb).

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

$buildRoot = Join-Path $projectRoot 'build\out'
dotnet build $sourceRoot -c Release -nologo -v q "-p:Version=$($manifest.version)" "-p:KilnHost=$kilnHost" "-p:OutDir=$buildRoot\"
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

if (Test-Path $modRoot) { Remove-Item $modRoot -Recurse -Force }
New-Item -ItemType Directory -Force $modRoot | Out-Null
Copy-Item $manifestPath $modRoot
foreach ($name in 'kiln.programs.json', 'mod-icon.png') {
    $path = Join-Path $sourceRoot $name
    if (Test-Path $path) { Copy-Item $path $modRoot }
}
foreach ($name in "$($manifest.entryAssembly)", [IO.Path]::ChangeExtension($manifest.entryAssembly, '.pdb')) {
    Copy-Item (Join-Path $buildRoot $name) $modRoot
}
Write-Host "Built $modRoot ($($manifest.name) $($manifest.version))"

if ($Install) {
    # Packed for the Kiln Launcher, which keeps it in Kiln's Library; nothing is copied into the game folder.
    . (Join-Path $PSScriptRoot '..\..\..\Scripts\InstallZip.ps1')
    New-InstallZip -ModFolder $modRoot
}
