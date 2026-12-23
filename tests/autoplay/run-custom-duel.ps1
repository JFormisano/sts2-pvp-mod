<#
The automated Custom Duel checks: two copies of the game on this PC, using the INSTALLED mod.
Usage:  powershell -File tests\autoplay\run-custom-duel.ps1 -Out <folder outside the repository> [-Only windraw,quit]
Pictures hold game art, so -Out must not be inside the repository. Each scenario leaves its logs and pictures in <Out>\<name>.
The script checks the logs; the pictures still have to be looked at (see "Look at" after each scenario).
Not covered, by hand: Back on the "What do you want to host?" screen, and picking a banner with a controller.
#>
param(
  [Parameter(Mandatory)][string]$Out,
  [string[]]$Only = @()
)
$runMatch = Join-Path $PSScriptRoot 'run-match.ps1'
$logs = Join-Path $PSScriptRoot 'out'
$script:failed = 0

function Test-Line($side, $pattern, [int]$count = -1) {
  $file = Join-Path $script:dir "match-$side.log"
  $n = if (Test-Path $file) { @(Select-String -Path $file -Pattern $pattern).Count } else { 0 }
  $ok = if ($count -lt 0) { $n -gt 0 } else { $n -eq $count }
  if (-not $ok) { $script:failed++ }
  $want = if ($count -lt 0) { 'at least 1' } else { "$count" }
  Write-Output ("{0}  {1}: '{2}' seen {3}, wanted {4}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $side, $pattern, $n, $want)
}

function Invoke-Scenario($name, $look, [hashtable]$options, [scriptblock]$checks) {
  if ($Only.Count -and $Only -notcontains $name) { return }
  Write-Output "`n######## $name"
  $script:dir = (New-Item -ItemType Directory -Force (Join-Path $Out $name)).FullName
  & $runMatch @options -Shots $script:dir -TimeoutMinutes 12
  Copy-Item (Join-Path $logs 'match-host.log'), (Join-Path $logs 'match-client.log') $script:dir -ErrorAction SilentlyContinue
  & $checks
  Write-Output "Look at ($script:dir): $look"
}

# Checks 1 to 4: the mode screen, the guest's lobby, the way into the duel, a win and a loss, Rematch and a second duel.
Invoke-Scenario 'winloss' `
  "host\*-mode.png (two banners); client\burst1-*-Lobby.jpg (Custom Duel tag); every burst*.jpg in order: lobby, black, duel, with no event, map or empty run screen" `
  @{ CustomDuel = $true; HostMode = 'win'; ClientMode = 'lose'; ReadyDelay = 4; Burst = $true; HostRematch = '10'; ClientRematch = '10' } `
  {
    Test-Line host 'duel result: act 1 Verdict=Win final=True' 2
    Test-Line client 'duel result: act 1 Verdict=Loss final=True' 2
    Test-Line host 'pressed Rematch: True' 1
    foreach ($side in 'host', 'client') { Test-Line $side 'floor entered' 0; Test-Line $side '\[match\] ERROR|automatch step failed' 0 }
  }

# Check 4: a draw, then the tiebreaker, which the host's Strength wins.
Invoke-Scenario 'draw' "host\*tiebreaker*.png (whole deck dealt)" `
  @{ CustomDuel = $true; HostMode = 'draw'; ClientMode = 'draw'; HostRelic = 'VAJRA' } `
  {
    Test-Line host 'match over: Verdict=Win Reason=Tiebreaker'
    Test-Line client 'match over: Verdict=Loss Reason=Tiebreaker'
  }

# A big deck's tiebreaker: the host's 300 cards deal 30 and leave 270 to draw, and Battle Trance then draws 3 of them.
# The client's 25 cards all go into the hand. Three Strikes and the rest Battle Trance, so any 30 hold one.
Invoke-Scenario 'bigtie' "host\*tiebreaker*.png (30 cards in a readable fan, draw pile 270 then 267, the notice says 30 random cards); client\*tiebreaker*.png (all 25 in hand, empty draw pile)" `
  @{ CustomDuel = $true; HostMode = 'draw'; ClientMode = 'draw'; HostRules = '{"MaxDeck":300,"MaxCopies":2147483647}'
     HostLoadout = 'cards=STRIKE_IRONCLAD*3,BATTLE_TRANCE*99,BATTLE_TRANCE*99,BATTLE_TRANCE*99'; ClientLoadout = 'cards=STRIKE_IRONCLAD*3,BATTLE_TRANCE*22' } `
  {
    Test-Line host 'tiebreaker: 30 of 300 deck cards in hand, 270 in the draw pile' 1
    Test-Line host 'tiebreaker after plays: .* 267 in the draw pile' 1
    Test-Line client 'tiebreaker: 25 of 25 deck cards in hand, 0 in the draw pile' 1
    foreach ($side in 'host', 'client') { Test-Line $side 'match over: .*Reason=Tiebreaker' 1; Test-Line $side '\[match\] ERROR|automatch step failed' 0 }
  }

# Check 5: closing the window mid-duel is a loss; a game that just dies gives no result.
Invoke-Scenario 'quit' "host\*.png (Victory, your opponent quit, no Rematch)" `
  @{ CustomDuel = $true; HostMode = 'lose'; ClientMode = 'lose'; QuitClientAt = 2 } `
  { Test-Line host 'match over: Verdict=Win Reason=Forfeit' }

Invoke-Scenario 'drop' "host\*.png (No result, the connection was lost)" `
  @{ CustomDuel = $true; HostMode = 'lose'; ClientMode = 'lose'; DropClientAt = 2 } `
  { Test-Line host 'match over: Verdict=Abandoned Reason=ConnectionLost' }

# Check 6: a full match still starts at the Act 1 opening. Both copies are stopped just after the run starts.
Invoke-Scenario 'full' "host\burst1-*-Lobby.jpg (no Custom Duel tag); the last burst*-InRun.jpg (the Act 1 opening)" `
  @{ HostMode = 'win'; ClientMode = 'lose'; ReadyDelay = 4; Burst = $true; StopWhenLog = 'run started' } `
  {
    Test-Line host 'run started'
    Test-Line host 'duel loadout' 0
  }

Write-Output "`nLog checks failed: $script:failed"
exit $script:failed
