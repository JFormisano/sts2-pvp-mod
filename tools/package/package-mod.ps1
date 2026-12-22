<#
Zips a built mod for a friend: Sts2Pvp\Sts2Pvp.dll and Sts2Pvp\Sts2Pvp.json, to unzip into the game's mods folder.
Writes dist\Sts2Pvp-<build id>.zip and puts the install steps beside it. Nothing is built, installed or sent.
Usage (after a build):  powershell -File tools\package\package-mod.ps1 [-Dll path\to\Sts2Pvp.dll]
With no -Dll it takes the newer of bin\Release and bin\Debug. The build id it prints is the one the PVP Match screen shows.
#>
param([string]$Dll = '', [string]$OutDir = '')
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (-not $OutDir) { $OutDir = Join-Path $repo 'dist' }
if (-not $Dll) {
  $Dll = 'Release', 'Debug' | ForEach-Object { Join-Path $repo "bin/$_/net9.0/Sts2Pvp.dll" } | Where-Object { Test-Path $_ } |
    Sort-Object { (Get-Item $_).LastWriteTimeUtc } -Descending | Select-Object -First 1
}
if (-not $Dll -or -not (Test-Path $Dll)) { throw 'No built Sts2Pvp.dll found. Build the mod first, or pass -Dll.' }
$Dll = (Resolve-Path $Dll).Path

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
  Copy-Item (Join-Path $repo 'docs/install.md') (Join-Path $OutDir 'INSTALL.txt') -Force
} finally {
  Remove-Item -Recurse -Force $stage
}
Write-Output "Build $id"
Write-Output "Zip:   $zip"
Write-Output "Steps: $(Join-Path $OutDir 'INSTALL.txt')"
