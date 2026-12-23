<#
Custom Duel loadouts in the game: two copies on this PC, using the INSTALLED mod (install this branch's build first).
Usage:  powershell -File tests\autoplay\run-loadout.ps1 -Out <folder outside the repository> [-Only legal,toomany,...]
Scenarios: legal, toomany, starter-ironclad-silent, starter-defect-regent, starter-necrobinder, relics-a, relics-b.
Where a loadout is set, both copies get the same one and play Ironclad. Pictures hold game art, so -Out must not be inside the repository.
#>
param(
  [Parameter(Mandatory)][string]$Out,
  [string[]]$Only = @()
)
$runMatch = Join-Path $PSScriptRoot 'run-match.ps1'
$logs = Join-Path $PSScriptRoot 'out'
$script:failed = 0
$legal = 'cards=STRIKE_IRONCLAD*4,DEFEND_IRONCLAD*4,BASH+,INFLAME+,IRON_WAVE*2,SHRUG_IT_OFF;relics=VAJRA,ANCHOR;potions=FIRE_POTION*2'
$starterCards = 'cards=STRIKE_IRONCLAD*5,DEFEND_IRONCLAD*4,BASH'

function Add-Result($ok, $text) {
  if (-not $ok) { $script:failed++ }
  Write-Output ("{0}  {1}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $text)
}

function Test-Line($side, $pattern, [int]$count = -1) {
  $file = Join-Path $script:dir "match-$side.log"
  $n = if (Test-Path $file) { @(Select-String -Path $file -Pattern $pattern).Count } else { 0 }
  $ok = if ($count -lt 0) { $n -gt 0 } else { $n -eq $count }
  $want = if ($count -lt 0) { 'at least 1' } else { "$count" }
  Add-Result $ok "${side}: '$pattern' seen $n, wanted $want"
}

# Both copies resolved the same duel turns to the same state.
function Test-SameDuel {
  $hashes = foreach ($side in 'host', 'client') {
    $file = Join-Path $script:dir "match-$side.log"
    $found = if (Test-Path $file) { @(Select-String -Path $file -Pattern 'RESOLVED.*hash=(\S+)' | ForEach-Object { $_.Matches[0].Groups[1].Value }) } else { @() }
    $found -join ','
  }
  Add-Result ($hashes[0] -and $hashes[0] -eq $hashes[1]) 'both copies resolved the duel the same way'
}

function Invoke-Scenario($name, $loadout, $look, [hashtable]$options, [scriptblock]$checks) {
  if ($Only.Count -and $Only -notcontains $name) { return }
  Write-Output "`n######## $name"
  $script:dir = (New-Item -ItemType Directory -Force (Join-Path $Out $name)).FullName
  $match = @{ HostCharacter = 'IRONCLAD'; ClientCharacter = 'IRONCLAD' }
  foreach ($key in $options.Keys) { $match[$key] = $options[$key] }
  try {
    if ($loadout) { $env:STS2PVP_LOADOUT = $loadout } else { Remove-Item Env:STS2PVP_LOADOUT -ErrorAction SilentlyContinue }
    & $runMatch @match -CustomDuel -Shots $script:dir -TimeoutMinutes 12
  } finally { Remove-Item Env:STS2PVP_LOADOUT -ErrorAction SilentlyContinue }
  Copy-Item (Join-Path $logs 'match-host.log'), (Join-Path $logs 'match-client.log') $script:dir -ErrorAction SilentlyContinue
  & $checks
  foreach ($side in 'host', 'client') { Test-Line $side '\[match\] ERROR|\[duel\] FAULT|automatch step failed' 0 }
  Write-Output "Look at ($script:dir): $look"
}

Invoke-Scenario 'legal' $legal `
  "the duel pictures: Burning Blood, Vajra and Anchor in the relic bar, deck 13, two Fire Potions, Strength 1 and 10 Block at the start, Bash+ and Inflame+ shown upgraded; the same in the rematch" `
  @{ HostMode = 'win'; ClientMode = 'lose'; HostRematch = '10'; ClientRematch = '10' } `
  {
    foreach ($side in 'host', 'client') {
      Test-Line $side 'duel loadout: .*deck 13, relics 3, potions 2' 2
      Test-Line $side 'loadout: left out' 0
    }
    Test-Line host 'duel result: act 1 Verdict=Win final=True' 2
    Test-Line client 'duel result: act 1 Verdict=Loss final=True' 2
    Test-SameDuel
  }

# Three potions against the default limit of two. The duel is refused while the screen is still black from loading the run.
Invoke-Scenario 'toomany' ($legal -replace 'FIRE_POTION\*2', 'FIRE_POTION*3') `
  "every burst*.jpg in order: lobby, black, then 'A loadout broke the duel rules, so nobody wins.' on top of the black, readable, with Main menu; never a duel, map or event. Main menu then leads to the menu" `
  @{ HostMode = 'win'; ClientMode = 'lose'; ReadyDelay = 4; Burst = $true; HostRematch = 'menu'; ClientRematch = 'menu' } `
  {
    foreach ($side in 'host', 'client') {
      Test-Line $side 'match over: Verdict=Abandoned Reason=BadLoadout' 1
      Test-Line $side 'duel ready' 0
      Test-Line $side 'pressed Main menu: True' 1
    }
  }

# Without the setting, each character's starter deck passes the check as it is.
$starters = @(
  @{ Name = 'starter-ironclad-silent'; Host = 'IRONCLAD'; HostCards = 10; Client = 'SILENT'; ClientCards = 12 },
  @{ Name = 'starter-defect-regent'; Host = 'DEFECT'; HostCards = 10; Client = 'REGENT'; ClientCards = 10 },
  @{ Name = 'starter-necrobinder'; Host = 'NECROBINDER'; HostCards = 10; Client = 'IRONCLAD'; ClientCards = 10 }
)
foreach ($s in $starters) {
  Invoke-Scenario $s.Name '' "a normal duel, $($s.Host) against $($s.Client), each with the starter deck" `
    @{ HostMode = 'win'; ClientMode = 'lose'; HostCharacter = $s.Host; ClientCharacter = $s.Client } `
    {
      Test-Line host "duel loadout: .*deck $($s.HostCards), relics 1, potions 0" 1
      Test-Line client "duel loadout: .*deck $($s.ClientCards), relics 1, potions 0" 1
      Test-Line host 'duel result: act 1 Verdict=Win final=True' 1
      Test-SameDuel
    }
}

# Relics chosen for what else they do in a fight. Their pick-up effects run first, and nothing here clicks a card choice,
# so Pael's Tooth (choose 5 cards to remove) is left to run-pickup's by-hand scenarios.
$risky = @{
  'relics-a' = 'BYRDPIP,PAELS_LEGION,PUMPKIN_CANDLE,BIG_MUSHROOM'
  'relics-b' = 'PAELS_EYE,TOY_BOX,FUR_COAT,GOLDEN_COMPASS,SNECKO_EYE'
}
# The starting relic and the five or four picked; Toy Box also hands out five wax relics.
$riskyCount = @{ 'relics-a' = 5; 'relics-b' = 11 }
foreach ($name in 'relics-a', 'relics-b') {
  Invoke-Scenario $name "$starterCards;relics=$($risky[$name])" `
    "the duel pictures: every relic in the bar, no broken art or blank text, nobody stuck. relics-a has two pets on your side; relics-b: the copy that only ends turns holds Pael's Eye, which gives the game an extra turn, so watch that the duel carries on" `
    @{ HostMode = 'win'; ClientMode = 'lose' } `
    {
      foreach ($side in 'host', 'client') {
        Test-Line $side "duel loadout: .*deck 10, relics $($riskyCount[$name]), potions 0" 1
        Test-Line $side 'loadout: left out' 0
        Test-Line $side 'match over: Verdict=(Win|Loss) Reason=FinalDuel' 1
      }
      Test-SameDuel
    }
}

Write-Output "`nLog checks failed: $script:failed"
exit $script:failed
