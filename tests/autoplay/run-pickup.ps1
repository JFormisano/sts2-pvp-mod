<#
Custom Duel relics with a pick-up effect: two copies on this PC, using the INSTALLED mod (install this branch's build first).
Usage:  powershell -File tests\autoplay\run-pickup.ps1 -Out <folder outside the repository> [-Only auto,setup,...]
Hands-free: auto, setup, drop, quit, toomany. Needs someone to click: choices-a, choices-b, rewards (STS2PVP_PICKS=hand, 7 minutes
to choose in each). drop and quit leave the client on a card choice that nobody makes.
Pictures hold game art, so -Out must not be inside the repository.
#>
param(
  [Parameter(Mandatory)][string]$Out,
  [string[]]$Only = @()
)
$runMatch = Join-Path $PSScriptRoot 'run-match.ps1'
$logs = Join-Path $PSScriptRoot 'out'
$script:failed = 0
$cards = 'cards=STRIKE_IRONCLAD*5,DEFEND_IRONCLAD*4,BASH'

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

function Invoke-Scenario($name, $look, [hashtable]$options, [scriptblock]$checks, [switch]$ByHand) {
  if ($Only.Count -and $Only -notcontains $name) { return }
  Write-Output "`n######## $name"
  $script:dir = (New-Item -ItemType Directory -Force (Join-Path $Out $name)).FullName
  $match = @{ HostCharacter = 'IRONCLAD'; ClientCharacter = 'IRONCLAD'; HostMode = 'win'; ClientMode = 'lose' }
  foreach ($key in $options.Keys) { $match[$key] = $options[$key] }
  try {
    if ($ByHand) { $env:STS2PVP_PICKS = 'hand' }
    & $runMatch @match -CustomDuel -Shots $script:dir -TimeoutMinutes 12
  } finally { Remove-Item Env:STS2PVP_PICKS -ErrorAction SilentlyContinue }
  Copy-Item (Join-Path $logs 'match-host.log'), (Join-Path $logs 'match-client.log') $script:dir -ErrorAction SilentlyContinue
  & $checks
  foreach ($side in 'host', 'client') { Test-Line $side '\[match\] ERROR|\[duel\] FAULT|automatch step failed' 0 }
  Write-Output "Look at ($script:dir): $look"
}

function Test-Finished {
  foreach ($side in 'host', 'client') { Test-Line $side 'match over: Verdict=(Win|Loss) Reason=FinalDuel' }
  Test-SameDuel
}

# No choices. Strawberry +7, Mango +14, Pear +10 on an Ironclad's 80; War Paint and Whetstone upgrade.
$auto = "$cards;relics=STRAWBERRY,MANGO,PEAR,WAR_PAINT,WHETSTONE;potions=FIRE_POTION*2"
Invoke-Scenario 'auto' "max HP 111 on both, upgraded cards in the duel, five relics in the bar; the same again in the rematch, not 142" `
  @{ HostLoadout = $auto; ClientLoadout = $auto; HostRematch = '10'; ClientRematch = '10' } `
  {
    foreach ($side in 'host', 'client') { Test-Line $side 'duel loadout: max HP 111 .*deck 10, relics 6, potions 2' 2 }
    Test-Finished
  }

# Three of the four that used to be refused (Sea Glass is in choices-a), plus the two map relics. Host: Ironclad with Bash. Client: no card for Archaic Tooth.
Invoke-Scenario 'setup' "host: Burning Blood became Black Blood, Bash became its ancient card, Dusty Tome added a card; no blank relic text; client sees the 'no card to change' notice" `
  @{ HostLoadout = "$cards;relics=TOUCH_OF_OROBAS,ARCHAIC_TOOTH,DUSTY_TOME"
     ClientLoadout = "cards=STRIKE_IRONCLAD*5,DEFEND_IRONCLAD*4,IRON_WAVE;relics=ARCHAIC_TOOTH,FUR_COAT,GOLDEN_COMPASS,DUSTY_TOME" } `
  {
    Test-Line host 'loadout: relic TOUCH_OF_OROBAS' 1
    Test-Line host 'loadout: relic ARCHAIC_TOOTH, ' 1
    Test-Line client 'loadout: relic ARCHAIC_TOOTH \(no pick-up effect\)' 1
    Test-Finished
  }

# The client is left choosing cards to remove. Its link drops, or its window is closed; the host is already waiting.
$choosing = "$cards;relics=EMPTY_CAGE"
$waiting = "$cards;relics=STRAWBERRY"
Invoke-Scenario 'drop' "the host leaves the waiting notice for a no-result screen" `
  @{ HostLoadout = $waiting; ClientLoadout = $choosing; DropClientWhen = 'duel loadout:' } -ByHand `
  { Test-Line host 'match over: Verdict=Abandoned Reason=ConnectionLost' 1; Test-Line host 'duel ready' 0 }
Invoke-Scenario 'quit' "the host is told the opponent quit and it won" `
  @{ HostLoadout = $waiting; ClientLoadout = $choosing; QuitClientWhen = 'duel loadout:' } -ByHand `
  { Test-Line host 'match over: Verdict=Win Reason=Forfeit' 1; Test-Line host 'duel ready' 0 }

# The other way round: the host is choosing and the client, already waiting, leaves. Its screen must give way to the result.
Invoke-Scenario 'quit-while-choosing' "the host's card choice closes, the result screen is on top and Main menu works" `
  @{ HostLoadout = $choosing; ClientLoadout = $waiting; QuitClientWhen = 'actFinished=True' } -ByHand `
  { Test-Line host 'match over: Verdict=Win Reason=Forfeit' 1; Test-Line host 'duel ready' 0 }

# The opponent leaves while a reward screen is up.
foreach ($pair in @(@('quit-bell', 'CALLING_BELL'), @('quit-bones', 'NEOWS_BONES'))) {
  Invoke-Scenario $pair[0] "the reward screen closes and the result screen is on top" `
    @{ HostLoadout = "$cards;relics=$($pair[1])"; ClientLoadout = $waiting; QuitClientWhen = 'actFinished=True' } -ByHand `
    { Test-Line host 'match over: Verdict=Win Reason=Forfeit' 1; Test-Line host 'duel ready' 0 }
}

# Hands-free presses the reward screens' own proceed button. No map may be left to travel on.
$rewardClose = "$cards;relics=CALLING_BELL,ORRERY,LOST_COFFER"
Invoke-Scenario 'reward-close' "after each reward screen a plain background, never a map; then the duel" `
  @{ HostLoadout = $rewardClose; ClientLoadout = $rewardClose; Burst = $true } `
  { Test-Finished; foreach ($side in 'host', 'client') { Test-Line $side 'floor entered' 0; Test-Line $side 'rewards offered' } }

# Over the limit of five relics: refused, and no pick-up screen first.
$six = "$cards;relics=EMPTY_CAGE,STRAWBERRY,MANGO,PEAR,WAR_PAINT,WHETSTONE"
Invoke-Scenario 'toomany' "no card choice on either copy; 'A loadout broke the duel rules'" `
  @{ HostLoadout = $six; ClientLoadout = $six; HostRematch = 'menu'; ClientRematch = 'menu' } `
  { foreach ($side in 'host', 'client') { Test-Line $side 'match over: Verdict=Abandoned Reason=BadLoadout' 1; Test-Line $side 'loadout: relic' 0 } }

# By hand. Choose on both copies; the duel then plays itself.
$screens = @{
  'choices-a' = 'EMPTY_CAGE,HEFTY_TABLET,SCROLL_BOXES,PANDORAS_BOX,SEA_GLASS'
  'choices-b' = 'ASTROLABE,CLAWS,DOLLYS_MIRROR,PAELS_GROWTH,POMANDER'
  'rewards'   = 'ORRERY,TOY_BOX,CALLING_BELL,NEOWS_BONES,LARGE_CAPSULE'
}
foreach ($name in 'choices-a', 'choices-b', 'rewards') {
  Invoke-Scenario $name "every screen appears readable over a plain background and can be finished; skipping rewards moves on; the duel starts only after both are done" `
    @{ HostLoadout = "$cards;relics=$($screens[$name])"; ClientLoadout = "$cards;relics=$($screens[$name])" } -ByHand `
    { Test-Finished }
}

Write-Output "`nLog checks failed: $script:failed"
exit $script:failed
