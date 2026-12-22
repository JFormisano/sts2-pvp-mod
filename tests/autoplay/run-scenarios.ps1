<#
Runs the real-deck scenarios (docs/autoplay.md, "Real decks") against the INSTALLED mod, hands-free, and prints one PASS/FAIL line per run.
Each scenario runs twice:
  single  one copy of the game against the Strike+Defend bot: the scenario checks the duel's numbers against the ones worked out by hand
  net     two copies on this PC (host and join, 127.0.0.1) playing the same script: both must finish without a fault, show what the duel says,
          and resolve every turn to the same hash
Usage:  powershell -File tests\autoplay\run-scenarios.ps1 [-Scenarios deck-ironclad,potions] [-SkipSingle] [-SkipNet] [-Tiebreaker]
Needs the game closed (the script starts its own copies and closes only those). Refuses to start if the profile has a saved run: autoplay never touches one.
Logs: tests\autoplay\out\<scenario>-single.log, <scenario>-host.log and <scenario>-join.log ([duel] and [autoplay] lines).
-Tiebreaker also plays one match where both players draw the act 3 duel and the host (it holds Vajra: +1 Strength, so its three Strikes hit for 21 against 18) must win the tiebreaker. Deck size does not matter: the tiebreaker hand is limited by energy.
#>
param(
  [string[]]$Scenarios = @('deck-ironclad','deck-silent','deck-defect','deck-necro','deck-regent','potions','ambergris','calc-necro','calc-ironclad','nested','outside-abacus','outside-ethereal','lizard','stonecalendar','beltbuckle','poisononce','doomonce','dealt-necro','dealt-ironclad','buckle-last-potion','osty-fresh','earlier-damage','beat-into-shape','puzzle-self','puzzle-enemy','ostytank','kusarigama-bodyslam'),
  [switch]$SkipSingle,
  [switch]$SkipNet,
  [switch]$Tiebreaker,
  [int]$TimeoutMinutes = 12,
  [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2'
)
$Scenarios = @($Scenarios | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$exe = Join-Path $GameDir 'SlayTheSpire2.exe'
$out = Join-Path $PSScriptRoot 'out'; New-Item -ItemType Directory -Force $out | Out-Null
if (Get-Process SlayTheSpire2 -ErrorAction SilentlyContinue) { Write-Output 'FAIL: the game is already running; close it first (this script starts its own copies).'; exit 2 }

function Get-Result($path) { if (Test-Path $path) { (Select-String -Path $path -Pattern '\[autoplay\] RESULT' | Select-Object -Last 1).Line } }
function Get-Hashes($path) { if (Test-Path $path) { @(Select-String -Path $path -Pattern 'RESOLVED.*hash=(\S+)' | ForEach-Object { $_.Matches[0].Groups[1].Value }) } else { @() } }
function Stop-Mine($procs) { foreach ($p in $procs) { if ($p -and -not $p.HasExited) { $p.Kill() } } }

$failed = 0
foreach ($s in $Scenarios) {
  $env:STS2PVP_AUTOPLAY = $s
  if (-not $SkipSingle) {
    Remove-Item Env:STS2PVP_DUEL -ErrorAction SilentlyContinue
    $log = Join-Path $out "$s-single.log"; Remove-Item $log -ErrorAction SilentlyContinue
    $env:STS2PVP_LOGFILE = $log
    $p = Start-Process $exe -WorkingDirectory $GameDir -PassThru
    if (-not $p.WaitForExit($TimeoutMinutes * 60000)) { Stop-Mine @($p); Write-Output "FAIL $s (single): timed out after $TimeoutMinutes minutes"; $failed++ }
    else {
      $r = Get-Result $log
      if ($r -match 'pass=true') { Write-Output "PASS $s (single): $r" } else { Write-Output "FAIL $s (single): $r"; $failed++ }
    }
  }
  # ostytank attacks the player while Osty is alive and checks the numbers against the bot; against another copy they do not apply
  if (-not $SkipNet -and $s -ne 'ostytank') {
    $hostLog = Join-Path $out "$s-host.log"; $joinLog = Join-Path $out "$s-join.log"
    Remove-Item $hostLog, $joinLog -ErrorAction SilentlyContinue
    $env:STS2PVP_LOGFILE = $hostLog; $env:STS2PVP_DUEL = 'host'
    $h = Start-Process $exe -WorkingDirectory $GameDir -PassThru
    Start-Sleep -Seconds 20
    $env:STS2PVP_LOGFILE = $joinLog; $env:STS2PVP_DUEL = 'join:127.0.0.1'
    $c = Start-Process $exe -WorkingDirectory $GameDir -PassThru
    $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
    foreach ($p in $h, $c) {
      $left = [int][Math]::Max(1000, ($deadline - (Get-Date)).TotalMilliseconds)
      if (-not $p.WaitForExit($left)) { Stop-Mine @($h, $c) }
    }
    $rh = Get-Result $hostLog; $rj = Get-Result $joinLog
    $hh = Get-Hashes $hostLog; $hj = Get-Hashes $joinLog
    $same = ($hh.Count -gt 0) -and (($hh -join ',') -eq ($hj -join ','))
    $ok = ($rh -match 'pass=true') -and ($rj -match 'pass=true') -and $same
    if ($ok) { Write-Output "PASS $s (net): $($hh.Count) turns, hashes match" }
    else { Write-Output "FAIL $s (net): host: $rh"; Write-Output "                    join: $rj"; Write-Output "                    turns host $($hh.Count) / join $($hj.Count), hashes match: $same"; $failed++ }
  }
}
Remove-Item Env:STS2PVP_AUTOPLAY, Env:STS2PVP_DUEL, Env:STS2PVP_LOGFILE -ErrorAction SilentlyContinue

if ($Tiebreaker) {
  # Both draw the act 3 duel (they only end turns), so the tiebreaker decides; the host holds Vajra.
  $m = Join-Path $PSScriptRoot 'run-match.ps1'
  $res = & powershell -File $m -HostMode draw -ClientMode draw -HostRelic VAJRA
  $res | ForEach-Object { Write-Output $_ }
  $win = $res | Where-Object { $_ -match 'RESULT mode=draw Verdict=Win' } | Select-Object -First 1
  if ($win -and ($res | Where-Object { $_ -match 'RESULT mode=draw Verdict=Loss' })) { Write-Output 'PASS tiebreaker: one side won, the other lost' } else { Write-Output 'FAIL tiebreaker: expected exactly one Win and one Loss'; $failed++ }
}
if ($failed -gt 0) { Write-Output "$failed run(s) failed"; exit 1 } else { Write-Output 'all runs passed' }
