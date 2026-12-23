<#
Custom Duel loadouts in the game: two copies on this PC, using the INSTALLED mod (install this branch's build first).
Usage:  powershell -File tests\autoplay\run-loadout.ps1 -Out <folder outside the repository> [-Only legal,toomany,starter]
Both copies get the same STS2PVP_LOADOUT and play Ironclad. Pictures hold game art, so -Out must not be inside the repository.
#>
param(
  [Parameter(Mandatory)][string]$Out,
  [string[]]$Only = @()
)
$runMatch = Join-Path $PSScriptRoot 'run-match.ps1'
$logs = Join-Path $PSScriptRoot 'out'
$script:failed = 0
$legal = 'cards=STRIKE_IRONCLAD*4,DEFEND_IRONCLAD*4,BASH+,INFLAME+,IRON_WAVE*2,SHRUG_IT_OFF;relics=VAJRA,ANCHOR;potions=FIRE_POTION*2'

function Test-Line($side, $pattern, [int]$count = -1) {
  $file = Join-Path $script:dir "match-$side.log"
  $n = if (Test-Path $file) { @(Select-String -Path $file -Pattern $pattern).Count } else { 0 }
  $ok = if ($count -lt 0) { $n -gt 0 } else { $n -eq $count }
  if (-not $ok) { $script:failed++ }
  $want = if ($count -lt 0) { 'at least 1' } else { "$count" }
  Write-Output ("{0}  {1}: '{2}' seen {3}, wanted {4}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $side, $pattern, $n, $want)
}

function Invoke-Scenario($name, $loadout, $look, [hashtable]$options, [scriptblock]$checks) {
  if ($Only.Count -and $Only -notcontains $name) { return }
  Write-Output "`n######## $name"
  $script:dir = (New-Item -ItemType Directory -Force (Join-Path $Out $name)).FullName
  try {
    if ($loadout) { $env:STS2PVP_LOADOUT = $loadout } else { Remove-Item Env:STS2PVP_LOADOUT -ErrorAction SilentlyContinue }
    & $runMatch @options -CustomDuel -HostCharacter IRONCLAD -ClientCharacter IRONCLAD -Shots $script:dir -TimeoutMinutes 12
  } finally { Remove-Item Env:STS2PVP_LOADOUT -ErrorAction SilentlyContinue }
  Copy-Item (Join-Path $logs 'match-host.log'), (Join-Path $logs 'match-client.log') $script:dir -ErrorAction SilentlyContinue
  & $checks
  Write-Output "Look at ($script:dir): $look"
}

Invoke-Scenario 'legal' $legal `
  "the duel pictures: Burning Blood, Vajra and Anchor in the relic bar, deck 13, two Fire Potions, Strength 1 and 10 Block at the start, Bash+ and Inflame+ shown upgraded; the same in the rematch" `
  @{ HostMode = 'win'; ClientMode = 'lose'; HostRematch = '10'; ClientRematch = '10' } `
  {
    foreach ($side in 'host', 'client') {
      Test-Line $side 'duel loadout: .*deck 13, relics 3, potions 2' 2
      Test-Line $side 'loadout: left out' 0
      Test-Line $side '\[match\] ERROR|automatch step failed' 0
    }
    Test-Line host 'duel result: act 1 Verdict=Win final=True' 2
    Test-Line client 'duel result: act 1 Verdict=Loss final=True' 2
  }

# Three potions against the default limit of two.
Invoke-Scenario 'toomany' ($legal -replace 'FIRE_POTION\*2', 'FIRE_POTION*3') `
  "both result screens say 'A loadout broke the duel rules, so nobody wins.'; no duel is ever shown" `
  @{ HostMode = 'win'; ClientMode = 'lose' } `
  {
    foreach ($side in 'host', 'client') {
      Test-Line $side 'match over: Verdict=Abandoned Reason=BadLoadout' 1
      Test-Line $side 'duel ready' 0
    }
  }

# Without the setting, the starter deck as before.
Invoke-Scenario 'starter' '' "a normal duel with the starter deck" `
  @{ HostMode = 'win'; ClientMode = 'lose' } `
  {
    foreach ($side in 'host', 'client') { Test-Line $side 'duel loadout: .*deck 10, relics 1, potions 0' 1 }
    Test-Line host 'duel result: act 1 Verdict=Win final=True' 1
  }

Write-Output "`nLog checks failed: $script:failed"
exit $script:failed
