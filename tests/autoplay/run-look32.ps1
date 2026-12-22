<#
A look at the duel start (PR #32): a two-copy match where the host's run is hurt (30 of 80 HP, below half) and holds Red Skull, and the client is a Necrobinder (Osty).
Plays the act 1 duel and the start of the next normal fight, then stops both copies and prints what the logs say. Screenshots go to tests\autoplay\out\look32\host and \client (taken 0.6 s and 2.5 s after the duel opens: the Battle Start banner).
Expected:
  host   `[duel] at start: you 80/80 (was 3x), opponent 66/66 HP, Osty 1` (the run was kept at 30 HP; Burning Blood heals 6 after the boss, so about 36)  (full HP shown from the banner on; the Necrobinder starts with 66 HP and her Osty in front)
  client `[duel] at start: you 66/66 ..., opponent 80/80 HP, Osty none`
  host   `test: duel turn 1: my HP 80/80, Strength 0` : Red Skull must NOT give Strength at full HP in the duel
  host   `run restored: HP` equal to `run before the duel: HP` : the run HP is back
  host   no `icons on me:` line in the duel mentions STRENGTH_POWER under `game [...]` or says `left over` (PR 32: the game's Red Skull stays out of the duel room)
  host   `test: fight: my HP 36/80, Strength 3` in the next normal fight after the duel: Red Skull still works there
  (Red Skull giving Strength 3 in a duel once duel HP is half or less, and counting in damage, is the existing scenario `redskull`: run-scenarios.ps1 -Scenarios redskull.)
Needs the game closed. Takes about 10 minutes. Look at the pictures by eye too.
#>
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2')
$m = Join-Path $PSScriptRoot 'run-match.ps1'
$out = Join-Path $PSScriptRoot 'out'; $shots = Join-Path $out 'look32'
if (Get-Process SlayTheSpire2 -ErrorAction SilentlyContinue) { Write-Output 'FAIL: the game is already running; close it first.'; exit 2 }
& powershell -NoProfile -File $m -HostMode win -ClientMode lose -HostCharacter IRONCLAD -ClientCharacter NECROBINDER -HostRelic RED_SKULL -HostRunHp 30 -StopWhenLog 'test: fight' -StopWhenCount 2 -Shots $shots -GameDir $GameDir | Out-Null
$h = Join-Path $out 'match-host.log'; $c = Join-Path $out 'match-client.log'
Copy-Item $h (Join-Path $out 'look32-host.log') -Force; Copy-Item $c (Join-Path $out 'look32-client.log') -Force
function Lines($f, $p) { if (Test-Path $f) { @(Select-String -Path $f -Pattern $p | ForEach-Object Line) } else { @() } }
$failed = 0
function Check($what, $ok) { if ($ok) { Write-Output "PASS $what" } else { Write-Output "FAIL $what"; $script:failed++ } }
Write-Output '--- host'; Lines $h 'at start|duel turn 1|boss defeated|run before the duel|run restored|duel result'
Write-Output '--- client'; Lines $c 'at start|duel turn 1|duel result'
Check 'host: full HP shown at the start of the duel, run was hurt, Osty in front' ((Lines $h 'at start: you 80/80 \(was [1-3]\d\), opponent 66/66 HP, Osty 1').Count -ge 1)
Check 'client: own 66 HP and the host at 80 HP shown, no Osty on the other side' ((Lines $c 'at start: you 66/66 .*opponent 80/80 HP, Osty none').Count -ge 1)
Check 'host: Red Skull gave no Strength at full HP in the duel' ((Lines $h 'test: duel turn 1: my HP 80/80, Strength 0').Count -ge 1)
$before = (Lines $h 'run before the duel: (HP \d+/\d+)' | Select-Object -First 1) -replace '.*(HP \d+/\d+).*','$1'
$after = (Lines $h 'run restored: (HP \d+/\d+)' | Select-Object -First 1) -replace '.*(HP \d+/\d+).*','$1'
Check "host: run HP back after the duel ($before before, $after after)" ($before -and ($before -eq $after))
$iconLines = Lines $h 'icons on me:'
Write-Output '--- host icon lines'; $iconLines
Check 'host: the duel logged its icons' ($iconLines.Count -ge 1)
Check 'host: no Strength under the game icons at full HP' (@($iconLines | Where-Object { ($_ -replace '.*game \[(.*?)\], duel.*','$1') -match 'STRENGTH_POWER' }).Count -eq 0)
Check 'host: no left-over icon' (@($iconLines | Where-Object { $_ -match 'left over' }).Count -eq 0)
$fights = @(Lines $h 'test: fight:')
Write-Output '--- host fights'; $fights
Check 'host: Red Skull still gives Strength 3 in the normal fight after the duel (run HP at half or less)' ($fights.Count -ge 2 -and $fights[-1] -match 'Strength 3')
Write-Output "Pictures: $shots (host, client): look for the Battle Start banner shots named *-duel-early and *-duel"
if ($failed -gt 0) { Write-Output "$failed check(s) failed"; exit 1 } else { Write-Output 'all look checks passed (pictures still need an eye)' }
