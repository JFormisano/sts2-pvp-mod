<#
Runs the scripted, click-free duel scenarios against the INSTALLED mod and prints one PASS/FAIL line each.
Close Steam's copy of the game first (a normal launch is fine to leave closed; this starts its own).
Usage:  powershell -File tests\autoplay\run-autoplay.ps1 [-Scenarios win,loss,draw,sudden,timer,potion] [-Net]
Refuses (and reports FAIL) if the profile has a saved run: autoplay never touches one.
Logs are copied to tests\autoplay\out\<scenario>.log (the game overwrites godot.log on every launch).
#>
param(
  [string[]]$Scenarios = @('win','loss','draw','potion','sudden','timer'),  # add 'relic' on a build with relic triggers
  [switch]$Net,
  [string]$NetScenario = 'net',  # 'infused' compares the opponent's orb label
  [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2'
)
# `powershell -File x.ps1 -Scenarios win,relic` passes ONE string "win,relic"; split it so both ways work.
$Scenarios = @($Scenarios | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$exe = Join-Path $GameDir 'SlayTheSpire2.exe'
$log = Join-Path $env:APPDATA 'SlayTheSpire2\logs\godot.log'
$out = Join-Path $PSScriptRoot 'out'; New-Item -ItemType Directory -Force $out | Out-Null

function Get-Result($path) { (Select-String -Path $path -Pattern '\[autoplay\] RESULT' | Select-Object -Last 1).Line }

foreach ($s in $Scenarios) {
  $env:STS2PVP_AUTOPLAY = $s; Remove-Item Env:STS2PVP_DUEL -ErrorAction SilentlyContinue
  $p = Start-Process $exe -WorkingDirectory $GameDir -PassThru
  if (-not $p.WaitForExit(600000)) { $p.Kill(); Write-Output "FAIL $s : timed out after 10 minutes"; continue }
  Copy-Item $log (Join-Path $out "$s.log") -Force
  $r = Get-Result $log
  if ($r -match 'pass=true') { Write-Output "PASS $s : $r" } else { Write-Output "FAIL $s : $r" }
}

if ($Net) {
  # Two instances on this PC: host and client. Each starts its own unsaved run; hashes in both logs must match turn by turn.
  $env:STS2PVP_AUTOPLAY = $NetScenario
  $env:STS2PVP_LOGFILE = Join-Path $out "$NetScenario-host.log"; Remove-Item $env:STS2PVP_LOGFILE -ErrorAction SilentlyContinue
  $env:STS2PVP_DUEL = 'host';           $h = Start-Process $exe -WorkingDirectory $GameDir -PassThru
  Start-Sleep -Seconds 20
  $env:STS2PVP_LOGFILE = Join-Path $out "$NetScenario-join.log"; Remove-Item $env:STS2PVP_LOGFILE -ErrorAction SilentlyContinue
  $env:STS2PVP_DUEL = 'join:127.0.0.1'; $c = Start-Process $exe -WorkingDirectory $GameDir -PassThru
  $h.WaitForExit(900000) | Out-Null; $c.WaitForExit(60000) | Out-Null
  foreach ($side in 'host','join') { Write-Output "NET $side : $(Get-Result (Join-Path $out "$NetScenario-$side.log"))" }
  Remove-Item Env:STS2PVP_LOGFILE -ErrorAction SilentlyContinue
}
Remove-Item Env:STS2PVP_AUTOPLAY -ErrorAction SilentlyContinue; Remove-Item Env:STS2PVP_DUEL -ErrorAction SilentlyContinue
