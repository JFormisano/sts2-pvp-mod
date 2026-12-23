<#
Screenshots of the "Opponent played last turn" tablet: two copies of the game on this PC (127.0.0.1) play the "playedlist" scenario.
Usage:  powershell -File tests\autoplay\run-playedlist.ps1
Needs the mod installed and the game closed; it starts its own copies and closes only those.
Screenshots: tests\autoplay\out\playedlist-shots\host and \join. Logs: tests\autoplay\out\playedlist-host.log and -join.log.
#>
param([int]$TimeoutMinutes = 8, [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2')
$exe = Join-Path $GameDir 'SlayTheSpire2.exe'
$out = Join-Path $PSScriptRoot 'out'
if (Get-Process SlayTheSpire2 -ErrorAction SilentlyContinue) { Write-Output 'FAIL: the game is already running; close it first.'; exit 2 }
$env:STS2PVP_AUTOPLAY = 'playedlist'
$copies = foreach ($side in 'host', 'join') {
  $shots = Join-Path $out "playedlist-shots\$side"; New-Item -ItemType Directory -Force $shots | Out-Null
  $log = Join-Path $out "playedlist-$side.log"; Remove-Item $log -ErrorAction SilentlyContinue
  $env:STS2PVP_SHOTS = $shots; $env:STS2PVP_LOGFILE = $log
  $env:STS2PVP_DUEL = if ($side -eq 'host') { 'host' } else { 'join:127.0.0.1' }
  Start-Process $exe -WorkingDirectory $GameDir -PassThru
  if ($side -eq 'host') { Start-Sleep -Seconds 20 }
}
foreach ($p in $copies) { if (-not $p.WaitForExit($TimeoutMinutes * 60000)) { $p.Kill() } }
Remove-Item Env:STS2PVP_AUTOPLAY, Env:STS2PVP_DUEL, Env:STS2PVP_LOGFILE, Env:STS2PVP_SHOTS -ErrorAction SilentlyContinue
$failed = 0
foreach ($side in 'host', 'join') {
  $log = Join-Path $out "playedlist-$side.log"
  $r = if (Test-Path $log) { (Select-String -Path $log -Pattern '\[autoplay\] RESULT' | Select-Object -Last 1).Line }
  if ($r -match 'pass=true') { Write-Output "PASS ${side}: $r" } else { Write-Output "FAIL ${side}: $r"; $failed++ }
}
Write-Output "Screenshots in $(Join-Path $out 'playedlist-shots')"
exit $failed
