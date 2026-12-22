<#
Plays two full matches hands-free to check the kill rewards of Feed (max HP), Hand of Greed (gold) and The Hunt (an extra card reward), docs/card-coverage.md.
The run's max HP is 8, so one 10 damage card kills in a duel (STS2PVP_MAXHP); each copy is told which card to play first on turn 1 of each duel (STS2PVP_DUELCARDS).
 Match 1  host wins every duel with Feed (act 1), The Hunt (act 2), Hand of Greed (act 3); the client only ends turns.
          Expected host log: one `kill reward: MaxHp 3`; `duel rewards done (elite True, The Hunt 0)` and `(elite True, The Hunt 1)`; NO `kill reward: Gold` (the act 3 duel ends the match, nothing is paid). Client: no kill reward.
 Match 2  both players kill each other in act 1 (both Hand of Greed: both paid); in act 2 the host's Hand of Greed kills the client (8 HP) but the client's Feed (10) does not kill the host: both play two Defends, so Feed's 10 damage goes into 10 block and Hand of Greed's 20 still kills: only the host is paid.
          Expected: host `kill reward: Gold 20` in act 1 and act 2; client `kill reward: Gold 20` once (act 1) and no MaxHp line; both copies resolve the same hashes.
The same seed runs both matches (the first run died to a random act 2 boss at 8 HP).
Usage:  powershell -File tests\autoplay\run-kills.ps1      (the game must be closed; takes about 30 minutes)
#>
param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2')
$m = Join-Path $PSScriptRoot 'run-match.ps1'
$out = Join-Path $PSScriptRoot 'out'
if (Get-Process SlayTheSpire2 -ErrorAction SilentlyContinue) { Write-Output 'FAIL: the game is already running; close it first.'; exit 2 }
function Lines($f, $pattern) { if (Test-Path $f) { @(Select-String -Path $f -Pattern $pattern | ForEach-Object Line) } else { @() } }
$failed = 0
function Check($what, $ok) { if ($ok) { Write-Output "PASS $what" } else { Write-Output "FAIL $what"; $script:failed++ } }

# Match 1: the host kills with one card per duel, the client only ends turns.
& powershell -NoProfile -File $m -HostMode win -ClientMode lose -HostDuelCards 'FEED|THE_HUNT|HAND_OF_GREED' -HostMaxHp 8 -ClientMaxHp 8 -Seed S8W1PNMQE88H -GameDir $GameDir | Out-Null
$h = Join-Path $out 'match-host.log'; $c = Join-Path $out 'match-client.log'
Copy-Item $h (Join-Path $out 'kills1-host.log') -Force; Copy-Item $c (Join-Path $out 'kills1-client.log') -Force
Check 'match 1: host paid MaxHp 3 once (act 1)' ((Lines $h 'kill reward: MaxHp 3').Count -eq 1)
Check 'match 1: host got no Hand of Greed gold (the act 3 duel ends the match)' ((Lines $h 'kill reward: Gold').Count -eq 0)
Check 'match 1: host reward screen after act 1 had no Hunt card' ((Lines $h 'duel rewards done \(elite True, The Hunt 0\)').Count -ge 1)
Check 'match 1: host reward screen after act 2 had The Hunt card' ((Lines $h 'duel rewards done \(elite True, The Hunt 1\)').Count -eq 1)
Check 'match 1: client was paid nothing' ((Lines $c 'kill reward').Count -eq 0)
Check 'match 1: match over, host Win / client Loss' (((Lines $h 'RESULT mode=win Verdict=Win') -ne $null) -and ((Lines $c 'RESULT mode=lose Verdict=Loss') -ne $null))

# Match 2: both die in act 1; in act 2 only the host kills.
& powershell -NoProfile -File $m -HostMode win -ClientMode win -HostDuelCards 'HAND_OF_GREED|HAND_OF_GREED|HAND_OF_GREED' -ClientDuelCards 'HAND_OF_GREED|FEED|FEED' -HostMaxHp 8 -ClientMaxHp 8 -Seed S8W1PNMQE88H -GameDir $GameDir | Out-Null
Copy-Item $h (Join-Path $out 'kills2-host.log') -Force; Copy-Item $c (Join-Path $out 'kills2-client.log') -Force
Check 'match 2: host paid gold 20 in act 1 (both died) and act 2 (only it killed)' ((Lines $h 'kill reward: Gold 20').Count -eq 2)
Check 'match 2: client paid gold 20 once (act 1) and no max HP' (((Lines $c 'kill reward: Gold 20').Count -eq 1) -and ((Lines $c 'kill reward: MaxHp').Count -eq 0))
$hh = @(Lines $h 'RESOLVED.*hash=(\S+)' | ForEach-Object { ($_ -split 'hash=')[1].Split(' ')[0] }); $hc = @(Lines $c 'RESOLVED.*hash=(\S+)' | ForEach-Object { ($_ -split 'hash=')[1].Split(' ')[0] })
Check "match 2: same duel hashes on both copies ($($hh.Count) turns)" (($hh.Count -gt 0) -and (($hh -join ',') -eq ($hc -join ',')))
if ($failed -gt 0) { Write-Output "$failed check(s) failed"; exit 1 } else { Write-Output 'all kill checks passed' }
