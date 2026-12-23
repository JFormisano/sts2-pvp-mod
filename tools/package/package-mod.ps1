<#
Zips a built mod for a friend: Sts2Pvp\Sts2Pvp.dll and Sts2Pvp\Sts2Pvp.json, to unzip into the game's mods folder.
Writes dist\Sts2Pvp-<build id>.zip and puts the install steps beside it as plain text (send both files). Nothing is installed or sent.
Usage:  powershell -File tools\package\package-mod.ps1 [-Dll path\to\Sts2Pvp.dll]
With no -Dll it makes its own Release build, leaving the game's mods folder alone. PathMap keeps the folder it was built in,
and so the Windows user name, out of the DLL. A DLL that names a user folder is never zipped, -Dll or not.
The build id it prints is the one the PVP Match screen shows.
#>
param([string]$Dll = '', [string]$OutDir = '')
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (-not $OutDir) { $OutDir = Join-Path $repo 'dist' }
if (-not $Dll) {
  # The build copies the mod to ModsDir, which is the game's mods folder unless told otherwise.
  $scratch = Join-Path ([System.IO.Path]::GetTempPath()) "sts2pvp-build-$([guid]::NewGuid())"
  try {
    # --no-incremental: an earlier build without PathMap must not be reused.
    dotnet build (Join-Path $repo 'Sts2Pvp.csproj') -c Release --no-incremental "-p:ModsDir=$scratch/" "-p:PathMap=$repo\=/src/" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'The Release build failed. No zip was made.' }
  } finally {
    if (Test-Path $scratch) { Remove-Item -Recurse -Force $scratch }
  }
  $Dll = Join-Path $repo 'bin/Release/net9.0/Sts2Pvp.dll'
} elseif (-not (Test-Path $Dll)) { throw "No file at $Dll." }
$Dll = (Resolve-Path $Dll).Path

# Paths are stored as UTF-8 (the debug file's location) or UTF-16 (string literals, at either byte offset).
$bytes = [System.IO.File]::ReadAllBytes($Dll)
$texts = [System.Text.Encoding]::UTF8.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes),
  [System.Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)
if ($texts -match '[a-z]:[\\/]+Users[\\/]|/(Users|home)/\w') {
  throw "$Dll contains a user folder path. No zip was made. Run this script without -Dll so that it builds the mod itself."
}

# The same id as BuildInfo.Format in src/GameAdapter.Core: version, commit, fingerprint of the dll.
$parts = "$([System.Diagnostics.FileVersionInfo]::GetVersionInfo($Dll).ProductVersion)" -split '\+', 2
$commit = if ($parts.Count -eq 2 -and $parts[1].Length -ge 7) { $parts[1].Substring(0, 7) } else { 'nogit' }
$module = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($Dll)).ManifestModule.ModuleVersionId.ToString('N')
$id = "$($parts[0])-$commit.$($module.Substring(0, 6))"

$stage = Join-Path ([System.IO.Path]::GetTempPath()) "sts2pvp-package-$([guid]::NewGuid())"
New-Item -ItemType Directory -Force (Join-Path $stage 'Sts2Pvp'), $OutDir | Out-Null
try {
  Copy-Item $Dll (Join-Path $stage 'Sts2Pvp/Sts2Pvp.dll')
  Copy-Item (Join-Path $repo 'Sts2Pvp.json') (Join-Path $stage 'Sts2Pvp/Sts2Pvp.json')
  $zip = Join-Path $OutDir "Sts2Pvp-$id.zip"
  Compress-Archive -Path (Join-Path $stage 'Sts2Pvp') -DestinationPath $zip -Force
  # Plain text for Notepad: drop the Markdown heading, bold and code marks.
  $steps = Get-Content (Join-Path $repo 'docs/install.md') -Raw -Encoding UTF8
  $steps = $steps -replace '(?m)^#+ ', '' -replace '\*\*', '' -replace '`', ''
  Set-Content (Join-Path $OutDir 'INSTALL.txt') $steps -Encoding UTF8 -NoNewline
} finally {
  Remove-Item -Recurse -Force $stage
}
Write-Output "Build $id"
Write-Output "Zip:   $zip"
Write-Output "Steps: $(Join-Path $OutDir 'INSTALL.txt')"
Write-Output 'Send both files to your friend: the zip and INSTALL.txt.'
