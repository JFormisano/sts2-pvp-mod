<#
The automated check of the Custom Duel loadout builder (Cards, Relics, Potions): two copies of the game on this PC, using the INSTALLED mod.
Usage:  powershell -File tests\autoplay\run-builder.ps1 -Out <folder outside the repository>
Pictures hold game art, so -Out must not be inside the repository. The logs and pictures are left in <Out>.
The script checks the logs; the pictures still have to be looked at (see "Look at" at the end).
Not covered, by hand: a real controller (the script only asks Godot which buttons its directions lead to), clicking and
scrolling with a mouse, typing in the search box, the shoulder buttons on the tabs, and hover tips under the mouse.
#>
param([Parameter(Mandatory)][string]$Out)
$runMatch = Join-Path $PSScriptRoot 'run-match.ps1'
$logs = Join-Path $PSScriptRoot 'out'
$script:failed = 0
$dir = (New-Item -ItemType Directory -Force $Out).FullName

function Test-Line($side, $pattern, [int]$count = -1) {
  $file = Join-Path $dir "match-$side.log"
  $n = if (Test-Path $file) { @(Select-String -Path $file -Pattern $pattern).Count } else { 0 }
  $ok = if ($count -lt 0) { $n -gt 0 } else { $n -eq $count }
  if (-not $ok) { $script:failed++ }
  $want = if ($count -lt 0) { 'at least 1' } else { "$count" }
  Write-Output ("{0}  {1}: '{2}' seen {3}, wanted {4}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $side, $pattern, $n, $want)
}

& $runMatch -CustomDuel -HostMode win -ClientMode lose -HostCharacter IRONCLAD -ClientCharacter SILENT -BuilderCheck -Shots $dir -TimeoutMinutes 12
Copy-Item (Join-Path $logs 'match-host.log'), (Join-Path $logs 'match-client.log') $dir -ErrorAction SilentlyContinue

Test-Line host 'buildercheck: FAIL' 0
Test-Line client 'buildercheck: FAIL' 0
Test-Line host "lobby: summary '10 cards, 0 relics, 0 potions', ready on" 1
Test-Line host 'starter: deck 10/20, upgraded 0/5, rows 3, ' 1
# Three Anger (not four), no sixth Strike, two upgrades, one Defend fewer.
Test-Line host 'edited: deck 12/20, upgraded 2/5, ' 1
Test-Line host "back: summary '12 cards, 0 relics, 0 potions', ready on" 1
Test-Line host "lowered: summary 'Remove 1 card. The host's limit is 11.', ready off, status 'Your loadout doesn't fit the rules yet.', ribbon dimmed, status red" 1
Test-Line host 'lowered, builder: deck 12/11' 1
Test-Line host "raised: summary '12 cards, 0 relics, 0 potions', ready on, status '[^']*', ribbon live, status plain" 1
# Strike, Defend, the character's other starter cards, then what was added.
Test-Line host 'starter, rows in order: Strike, Defend, Bash$' 1
Test-Line host 'edited, rows in order: Strike, Strike\+, Defend, Bash\+, Anger$' 1
Test-Line host 'other character, rows in order: Strike, Defend, Neutralize, Survivor$' 1
Test-Line client 'guest edited, rows in order: Strike, Defend, Neutralize\+, Survivor, Backflip$' 1
Test-Line host 'other character: deck 12/20, upgraded 0/5' 1
Test-Line host 'down from build goes to SILENT, picked SILENT' 1
Test-Line host 'down from build goes to DEFECT, picked DEFECT' 1
Test-Line host 'many warnings: deck 28/30' 1
Test-Line host 'warnings, top: 9 boxes, list shows 720 of' 1
Test-Line host 'warnings, last row: 9 boxes, list shows 720 of \d+, scrolled [1-9]' 1
Test-Line host 'controller can reach (\d+) of \1 builder buttons' 4
# Relics: one of each, a second press drops, and the list keeps the order picked.
# Nothing is off limits: every relic and potion in docs/coverage-table.md, less the two placeholders, the
# deprecated potion and the Ironclad's own starting relic. A new game version changes these two numbers.
Test-Line host 'buildercheck: relics: .*items listed 296$' 1
Test-Line host 'buildercheck: potions: .*items listed 64$' 1
Test-Line host 'relics picked: .*relics 3/5, potions 0/2' 1
Test-Line host 'relics picked, rows in order: Vajra, Pear, Anchor$' 1
Test-Line host 'relics own: .*items listed [1-9]\d?$' 1
Test-Line host 'down from the tabs lands on the page for 3 of 3' 1
# Potions repeat, stop at the limit, and are removed one at a time.
Test-Line host 'potions picked, rows in order: Fire Potion, Fire Potion$' 1
Test-Line host 'potion swapped, rows in order: Fire Potion, Block Potion$' 1
Test-Line host "items back: summary '12 cards, 3 relics, 2 potions', ready on" 1
Test-Line host "items lowered: summary 'Remove 1 relic. The host's limit is 2.', ready off, .*ribbon dimmed, status red" 1
Test-Line host 'relics over: .*relics 3/2, potions 2/1' 1
# Nothing is removed for the player; Remove all is their own press.
Test-Line host 'potions over: .*rows 2, relics 3/2, potions 2/1' 1
Test-Line host 'potions cleared: .*rows 0, relics 3/2, potions 0/1' 1
Test-Line host "items done: summary '12 cards, 3 relics, 2 potions', ready on" 1
Test-Line host 'loadout: relic PEAR, max HP 90' 1
Test-Line host 'duel loadout: max HP 90 .*relics 4, potions 2' 1
Test-Line host "back to first: summary '12 cards, 0 relics, 0 potions'" 1
Test-Line client 'guest edited: deck 14/20, upgraded 1/5' 1
Test-Line host 'duel loadout: max HP .*deck 12, ' 1
Test-Line client 'duel loadout: max HP .*deck 14, ' 1
foreach ($side in 'host', 'client') { Test-Line $side '\[match\] ERROR|automatch step failed' 0 }

Write-Output @"

Look at ($dir):
  host\*builder-lobby.png       the button and its line, against the approved lobby picture
  host\*builder-starter.png     the whole screen, against 1-builder-cards.png: cards, pills, filters, deck panel
  host\*builder-edited.png      a full card is dark with a gold pill; green upgraded rows with an undo arrow
  host\*builder-scrolled.png    cards drawn right to the bottom, none spilling over the tab or out of the grid
  host\*builder-search.png, *builder-cost.png   the filtered grid
  host\*builder-toomany*.png    the red line and box, the dimmed check ribbon
  host\*builder-warnings*.png   nine readable boxes; scrolled, the rows under them, with Reset to starter clear
  host\*builder-relics*.png     against 2-relics-and-potions.png: tabs, filters, groups, gold checks, the starting
                                relic first, empty slots; tiles and badges not clipped at the top, bottom or sides
  host\*builder-relics-tip.png  the game's tip on Pear with the green line about right before the fight
  host\*builder-potions*.png    number badges, one row per potion
  host\*builder-*toomany*.png   red count on the tab and panel, red boxes, nothing removed
  client\*builder-guest*.png    Silent's cards, and nothing about the host but the character
Log checks failed: $script:failed
"@
exit $script:failed
