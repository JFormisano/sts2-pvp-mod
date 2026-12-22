<#
Screenshots every character as the opponent, against the INSTALLED mod. Look at the pictures: nothing checks them.
Ironclad against Ironclad is the two-players-with-the-same-character case; Necrobinder shows Osty.
Usage:  powershell -File tests\autoplay\run-opponents.ps1
Pictures go to tests\autoplay\out\opponents\<character>\.
#>
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2')
$out = Join-Path $PSScriptRoot 'out\opponents'
foreach ($c in 'IRONCLAD','SILENT','DEFECT','NECROBINDER','REGENT') {
  $dir = Join-Path $out $c; New-Item -ItemType Directory -Force $dir | Out-Null
  $env:STS2PVP_OPPONENT_CHARACTER = $c; $env:STS2PVP_SHOTS = $dir
  & (Join-Path $PSScriptRoot 'run-autoplay.ps1') -Scenarios opponent -GameDir $GameDir
}
Remove-Item Env:STS2PVP_OPPONENT_CHARACTER, Env:STS2PVP_SHOTS -ErrorAction SilentlyContinue
