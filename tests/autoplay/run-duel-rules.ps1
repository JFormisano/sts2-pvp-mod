<#
The automated checks of the Custom Duel rules panel: two copies of the game on this PC, using the INSTALLED mod.
Usage:  powershell -File tests\autoplay\run-duel-rules.ps1 -Out <folder outside the repository> [-Only rules,full]
Pictures hold game art, so -Out must not be inside the repository. Each scenario leaves its logs and pictures in <Out>\<name>.
The script checks the logs; the pictures still have to be looked at (see "Look at" after each scenario).
Not covered, by hand: moving to the panel with a real controller (the script only asks Godot which buttons its
directions lead to), holding its select button, pressing and holding with a mouse, and typing the health on a keyboard.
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
  & $runMatch @options -LobbyCheck -Shots $script:dir -TimeoutMinutes 12
  Copy-Item (Join-Path $logs 'match-host.log'), (Join-Path $logs 'match-client.log') $script:dir -ErrorAction SilentlyContinue
  & $checks
  Write-Output "Look at ($script:dir): $look"
}

# Checks 1 to 6: the host's panel before and after the guest joins, the guest's panel, a change while the guest is ready,
# 150 starting health in the duel, the same rules after a Rematch, and where a controller can get to.
Invoke-Scenario 'rules' `
  "host\*rules-alone.png, *rules-joined.png, *rules-changed.png (against the approved picture); client\*rules-joined.png (no buttons), *rules-changed.png (the rules-changed line, no tick on the guest); both *rules-rematch.png; a *-duel.png (150/150 both)" `
  @{ CustomDuel = $true; HostMode = 'win'; ClientMode = 'lose'; HostRematch = '10'; ClientRematch = '10' } `
  {
    Test-Line host 'lobbycheck: FAIL' 0
    Test-Line host 'alone: panel shown, buttons 14, values \[20 10 3 Unlimited 50 2 Normal\]' 1
    Test-Line host 'joined: panel shown, buttons 14, values \[20 10 3 Unlimited 50 2 Normal\]' 1
    Test-Line client 'joined: panel shown, buttons 0, values \[20 10 3 Unlimited 50 2 Normal\]' 1
    Test-Line host 'guest still ready: False' 1
    Test-Line client 'ready taken back: True' 1
    Test-Line client "changed: panel shown, buttons 0, values \[20 10 3 Unlimited 50 3 150\], status '.*changed the rules" 1
    Test-Line host 'guest ready again' 1
    Test-Line host 'duel ready: .*max HP 150 .* vs 150 ' 2
    Test-Line host 'at start: you 150/150 .*opponent 150/150' 2
    Test-Line client 'at start: you 150/150 .*opponent 150/150' 2
    Test-Line host 'rematch: panel shown, buttons 14, values \[20 10 3 Unlimited 50 3 150\]' 1
    Test-Line client 'rematch: panel shown, buttons 0, values \[20 10 3 Unlimited 50 3 150\]' 1
    Test-Line host 'controller can reach 14 of 14' 1
    foreach ($side in 'host', 'client') { Test-Line $side '\[match\] ERROR|automatch step failed' 0 }
  }

# The ends of the starting health range, typed by the host: both sides' duels, and pictures of how the bars show them.
foreach ($hp in '1', '5000') {
  Invoke-Scenario "health$hp" "host\*-duel*.png and client\*-duel*.png ($hp/$hp on both bars and the top bar)" `
    @{ CustomDuel = $true; HostMode = 'lose'; ClientMode = 'lose'; LobbyHealth = $hp; StopWhenLog = 'RESOLVED' } `
    {
      Test-Line host "at start: you $hp/$hp .*opponent $hp/$hp"
      Test-Line client "at start: you $hp/$hp .*opponent $hp/$hp"
      foreach ($side in 'host', 'client') { Test-Line $side '\[match\] ERROR|automatch step failed|FAULT' 0 }
    }
}

# Check 7: a full match has no panel. Both copies are stopped just after the run starts.
Invoke-Scenario 'full' "host\*rules-none.png and client\*rules-none.png (no Duel rules panel)" `
  @{ HostMode = 'win'; ClientMode = 'lose'; StopWhenLog = 'run started' } `
  {
    Test-Line host 'full match: panel not shown' 1
    Test-Line client 'full match: panel not shown' 1
  }

Write-Output "`nLog checks failed: $script:failed"
exit $script:failed
