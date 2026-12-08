<#
.SYNOPSIS
Packs a built Kiln mod into Dist\Install, ready to add through the Kiln Launcher.

.DESCRIPTION
Dot-source this file from a mod's build script, then call New-InstallZip with the mod's built folder (the one holding kiln.mod.json).

It writes <Mod Name> <version>.zip into the output folder, holding one <mod id>\ folder with every file of the built folder (mod-icon.png
included), the layout `kiln pack` makes and the launcher's import takes. <Mod Name> is the manifest's name up to " - " (Grimoire's
"Grimoire - Spells and Arrows Slots" gives "Grimoire"). That mod's older zips in Dist\Install are deleted, so only the latest stays.

The output folder is -OutDir when given, else Dist\Install beside the My Mods folder when a Dist folder is there (the
author's workspace), else Dist\Install inside My Mods (a clone of the published source).

Nothing is written to the game folder: the player adds the zip through the launcher, which keeps it in Kiln's Library.
#>

function New-InstallZip {
    param(
        # The built mod folder, holding kiln.mod.json.
        [Parameter(Mandatory)][string]$ModFolder,
        # Where the zip goes; see the description for the default.
        [string]$OutDir
    )

    $ErrorActionPreference = 'Stop'
    $ModFolder = (Resolve-Path $ModFolder).Path
    $manifest = Get-Content (Join-Path $ModFolder 'kiln.mod.json') -Raw | ConvertFrom-Json
    $modName = ($manifest.name -split ' - ')[0].Trim()
    if ($OutDir) {
        $installRoot = $OutDir
    } else {
        $myModsRoot = Split-Path $PSScriptRoot -Parent
        $workspaceDist = Join-Path (Split-Path $myModsRoot -Parent) 'Dist'
        $installRoot = if (Test-Path $workspaceDist) { Join-Path $workspaceDist 'Install' } else { Join-Path $myModsRoot 'Dist\Install' }
    }
    $installRoot = (New-Item -ItemType Directory -Force $installRoot).FullName
    $zipPath = Join-Path $installRoot "$modName $($manifest.version).zip"

    $namePattern = '^' + [regex]::Escape($modName) + ' \d'
    $previousZips = Get-ChildItem -LiteralPath $installRoot -Filter '*.zip' | Where-Object { $_.Name -match $namePattern -and $_.FullName -ne $zipPath }

    # Entries are written one by one with '/' separators: Windows PowerShell's Compress-Archive writes '\', which other tools misread.
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $files = Get-ChildItem -LiteralPath $ModFolder -Recurse -File
    $tempPath = Join-Path $installRoot ([IO.Path]::GetRandomFileName())
    $archive = [IO.Compression.ZipFile]::Open($tempPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        try {
            foreach ($file in $files) {
                $relative = $file.FullName.Substring($ModFolder.Length).TrimStart('\', '/').Replace('\', '/')
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, "$($manifest.id)/$relative", [IO.Compression.CompressionLevel]::Optimal)
            }
        } finally {
            $archive.Dispose()
        }

        if ([IO.File]::Exists($zipPath)) {
            [IO.File]::Replace($tempPath, $zipPath, [System.Management.Automation.Language.NullString]::Value)
        } else {
            [IO.File]::Move($tempPath, $zipPath)
        }
    } finally {
        [IO.File]::Delete($tempPath)
    }

    foreach ($previous in $previousZips) {
        [IO.File]::Delete($previous.FullName)
        Write-Host "Removed the older $($previous.Name)"
    }
    Write-Host "Packed $zipPath (add it through the Kiln Launcher)"
}
