<#
Screenshots of turns being played out (docs/duel-playback.md), against the INSTALLED mod, hands-free.
Each scenario is a single copy against the bot with the playback at its normal speed. A run passes if the scenario passed
and at least one playback ran to its end.
Usage:  powershell -File tests\autoplay\run-playback.ps1 [-Scenarios win,loss,readout,ostycycle]
Needs the game closed. Logs and screenshots: tests\autoplay\out\playback\
#>
param(
  [string[]]$Scenarios = @('win','loss','readout','ostycycle'),
  [int]$TimeoutMinutes = 8,
  [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2'
)
$Scenarios = @($Scenarios | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$exe = Join-Path $GameDir 'SlayTheSpire2.exe'
$out = Join-Path $PSScriptRoot 'out\playback'; New-Item -ItemType Directory -Force $out | Out-Null
if (Get-Process SlayTheSpire2 -ErrorAction SilentlyContinue) { Write-Output 'FAIL: the game is already running; close it first.'; exit 2 }

$failed = 0
$env:STS2PVP_PLAYBACK = 'full'; $env:STS2PVP_SHOTS = $out
Remove-Item Env:STS2PVP_DUEL -ErrorAction SilentlyContinue
foreach ($s in $Scenarios) {
  $log = Join-Path $out "$s.log"; Remove-Item $log -ErrorAction SilentlyContinue
  $env:STS2PVP_AUTOPLAY = $s; $env:STS2PVP_LOGFILE = $log
  $p = Start-Process $exe -WorkingDirectory $GameDir -PassThru
  if (-not $p.WaitForExit($TimeoutMinutes * 60000)) { $p.Kill(); Write-Output "FAIL $s : timed out after $TimeoutMinutes minutes"; $failed++; continue }
  $r = if (Test-Path $log) { (Select-String -Path $log -Pattern '\[autoplay\] RESULT' | Select-Object -Last 1).Line }
  $played = if (Test-Path $log) { @(Select-String -Path $log -Pattern 'playback done').Count } else { 0 }
  if ($r -match 'pass=true' -and $played -gt 0) { Write-Output "PASS $s : $played turns played out" } else { Write-Output "FAIL $s : $played turns played out: $r"; $failed++ }
}
Remove-Item Env:STS2PVP_AUTOPLAY, Env:STS2PVP_LOGFILE, Env:STS2PVP_PLAYBACK, Env:STS2PVP_SHOTS -ErrorAction SilentlyContinue
Write-Output "screenshots: $out"
if ($failed -gt 0) { exit 1 }
