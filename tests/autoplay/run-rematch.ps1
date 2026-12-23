<#
Custom Duel Rematch keeps your loadout: three duels in a row between two copies on this PC, using the INSTALLED mod
(install this branch's build first).
Usage:  powershell -File tests\autoplay\run-rematch.ps1 -Out <folder outside the repository>
The host (Ironclad) wins all three, so each rematch lobby is seen after a win on one side and a loss on the other.
Pictures hold game art, so -Out must not be inside the repository. The logs and pictures are left in <Out>.
Not covered: a rematch after a draw (the match tests cover the session), and a new lobby with someone else (by hand:
Main menu, host again, and the builder must show the starter deck with no relics or potions).
#>
param([Parameter(Mandatory)][string]$Out)
$runMatch = Join-Path $PSScriptRoot 'run-match.ps1'
$logs = Join-Path $PSScriptRoot 'out'
$script:failed = 0
$dir = (New-Item -ItemType Directory -Force $Out).FullName

function Test-Line($side, $pattern, [int]$count) {
  $file = Join-Path $dir "match-$side.log"
  $n = if (Test-Path $file) { @(Select-String -Path $file -Pattern $pattern).Count } else { 0 }
  $ok = $n -eq $count
  if (-not $ok) { $script:failed++ }
  Write-Output ("{0}  {1}: '{2}' seen {3}, wanted {4}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $side, $pattern, $n, $count)
}

& $runMatch -CustomDuel -HostMode win -ClientMode lose -HostCharacter IRONCLAD -ClientCharacter SILENT -RematchCheck -Rematches 2 -HostRematch 10 -ClientRematch 10 -Shots $dir -TimeoutMinutes 15
Copy-Item (Join-Path $logs 'match-host.log'), (Join-Path $logs 'match-client.log') $dir -ErrorAction SilentlyContinue

foreach ($side in 'host', 'client') {
  Test-Line $side 'buildercheck: FAIL' 0
  Test-Line $side 'match over: Verdict=(Win|Loss) Reason=FinalDuel' 3
  Test-Line $side '\[match\] ERROR|\[duel\] FAULT|automatch step failed' 0
}
# Host: what was built in the first lobby is what both rematch lobbies show.
Test-Line host "match 1, built, lobby: summary '11 cards, 3 relics, 2 potions', ready on" 1
foreach ($match in 2, 3) {
  Test-Line host "match $match, kept, lobby: summary '11 cards, 3 relics, 2 potions', ready on" 1
  Test-Line host "match ${match}: picked IRONCLAD" 1
  Test-Line host "match $match, kept, cards, rows in order: Strike, Defend, Bash\+, Anger$" 1
  Test-Line host "match $match, kept, relics, rows in order: Dusty Tome, Whetstone, Pear$" 1
  Test-Line host "match $match, kept, potions, rows in order: Fire Potion, Block Potion$" 1
}
# Without anything the pick-up relics added: every duel gets the same 12 cards (11 and the Tome's) and 4 relics.
Test-Line host 'duel loadout: max HP 90 .*deck 12, relics 4, potions 2' 3
# The host lowers the relic limit under the kept loadout: red, Ready off, nothing removed.
Test-Line host "match 2, lowered: summary 'Remove 1 relic. The host's limit is 2.', ready off, .*ribbon dimmed, status red" 1
Test-Line host 'match 2, lowered, relics: .*relics 3/2' 1
Test-Line host "match 2, raised: summary '11 cards, 3 relics, 2 potions', ready on" 1
Test-Line host "match 2, other character: summary '12 cards, 0 relics, 0 potions'" 1
Test-Line host "match 2, back to first: summary '11 cards, 3 relics, 2 potions'" 1
# The host lowers the deck limit under the ready guest's loadout: Ready is taken back and stays off until it fits.
Test-Line client 'match 2: ready taken back: True' 1
Test-Line client "match 2, over the limit: summary 'Remove 3 cards. The host's limit is 12.', ready off, .*ribbon dimmed, status red" 1
Test-Line client "match 2, limit back: summary '15 cards, 0 relics, 0 potions', ready on" 1
# Guest: built, kept, edited, and the edit kept.
Test-Line client 'match 1, built, cards, rows in order: Strike, Defend, Neutralize\+, Survivor, Backflip$' 1
Test-Line client "match 1, built, lobby: summary '14 cards, 0 relics, 0 potions'" 1
Test-Line client "match 2, kept, lobby: summary '14 cards, 0 relics, 0 potions'" 1
Test-Line client "match 3, kept, lobby: summary '15 cards, 0 relics, 0 potions'" 1

Write-Output @"

Look at ($dir):
  host\*rematch2-lobby.png, *rematch3-lobby.png   the Custom Duel lobby after a Rematch: rules panel, builder button and line
  host\*rematch2-cards.png, *-relics.png, *-potions.png   the same loadout as *rematch1-*, without the Tome's card or Whetstone's upgrades
  host\*rematch2-lowered-*.png   the red line and box, the dimmed check ribbon, all three relics still picked
  host\*rematch2-other-character.png   Silent's starter deck
  client\*rematch2-over-limit.png   the red line, the dimmed check ribbon
  client\*rematch2-edited.png, *rematch3-cards.png   the added Backflip is still there
  host\*result.png   the result screen with Rematch
Log checks failed: $script:failed
"@
exit $script:failed
