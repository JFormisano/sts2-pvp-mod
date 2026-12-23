<#
Plays one full match hands-free between two copies of the game on this PC, using the INSTALLED mod.
Usage:  powershell -File tests\autoplay\run-match.ps1 [-HostMode win] [-ClientMode lose] [-Seed ABC123]
Modes: win, lose, draw (draw on both sides reaches the act 3 tiebreaker), die (dies at the act 1 boss). See docs/m5-verification.md.
Logs:  tests\autoplay\out\match-host.log and match-client.log ([match] and [duel] lines only).
#>
param(
  [ValidateSet('win','lose','draw','die')][string]$HostMode = 'win',
  [ValidateSet('win','lose','draw','die')][string]$ClientMode = 'lose',
  [string]$Seed = '',
  [switch]$CustomDuel,    # STS2PVP_MODE=duel: the host hosts a Custom Duel (one duel, no climb)
  [string]$HostCharacter = '',   # IRONCLAD (default), SILENT, DEFECT, NECROBINDER or REGENT
  [string]$ClientCharacter = '',
  [int]$TimeoutMinutes = 40,
  [int]$HostDeck = 0,     # STS2PVP_DECK for the host's copy: fills its deck to this many cards (a bigger tiebreaker hand)
  [int]$ClientDeck = 0,
  [string]$HostRules = '',   # STS2PVP_RULES: the Custom Duel limits the host starts with, as CustomDuelRules.Encode writes them
  [string]$HostRelic = '',   # STS2PVP_RELIC for the host's copy, e.g. VAJRA
  [string]$ClientRelic = '',
  [string]$HostLoadout = '',    # STS2PVP_LOADOUT for one copy only (with -CustomDuel); both empty: whatever is already set
  [string]$ClientLoadout = '',
  [string]$QuitClientWhen = '', # closes the client's window once the host log has this pattern
  [string]$DropClientWhen = '', # kills the client's copy once the host log has this pattern
  [string]$HostDuelCards = '',    # STS2PVP_DUELCARDS: card id played first on turn 1 of the 1st|2nd|3rd duel, e.g. FEED|THE_HUNT|HAND_OF_GREED
  [string]$ClientDuelCards = '',
  [string]$HostDuelMaxHp = '',   # STS2PVP_DUELMAXHP: max HP taken into the duel of act 1|2|3 only, e.g. ||1
  [string]$ClientDuelMaxHp = '',
  [int]$HostRunHp = 0,            # STS2PVP_RUNHP: the copy stays hurt (this much HP) through the run, to look at a hurt run entering a duel
  [int]$ClientRunHp = 0,
  [string]$StopWhenLog = '',      # with -StopWhenCount: kill both copies once the host log has this pattern this many times
  [int]$StopWhenCount = 1,
  [int]$StopAfterActs = 0,        # kill both copies once the host has logged this many duel results (0: play the whole match)
  [int]$HostMaxHp = 0,            # STS2PVP_MAXHP: the run's max HP for this copy (small, so one card can kill in a duel)
  [int]$ClientMaxHp = 0,
  [string]$HostRematch = '',     # STS2PVP_REMATCH: seconds after the first result to press Rematch, or 'menu' to press Main menu
  [string]$ClientRematch = '',
  [int]$DropClientAt = 0, # stops the client's copy once the host has resolved this many duel turns: a lost link mid-duel
  [int]$QuitClientAt = 0, # closes the client's window once the host has resolved this many duel turns: a quit on purpose
  [int]$ReadyDelay = 0,   # STS2PVP_READYDELAY: seconds each copy waits in the lobby before readying
  [switch]$LobbyCheck,    # STS2PVP_LOBBYCHECK: works the Custom Duel rules panel by itself in the lobby
  [switch]$BuilderCheck,  # STS2PVP_BUILDERCHECK: works the Custom Duel deck builder by itself in the lobby
  [switch]$RematchCheck,  # STS2PVP_REMATCHCHECK: builds a loadout, then reads it back in each Rematch lobby
  [int]$Rematches = 0,    # STS2PVP_REMATCHES: how many times in a row Rematch is pressed (with -HostRematch and -ClientRematch)
  [string]$LobbyHealth = '',   # STS2PVP_LOBBYHEALTH: with -LobbyCheck, the starting health the host types (150)
  [switch]$Burst,         # STS2PVP_BURST: with -Shots, pictures every 0.1 s from the lobby into the duel
  [string]$Shots = '',   # folder for screenshots; each copy gets its own subfolder
  [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2'
)
$exe = Join-Path $GameDir 'SlayTheSpire2.exe'
$out = Join-Path $PSScriptRoot 'out'; New-Item -ItemType Directory -Force $out | Out-Null
$hostLog = Join-Path $out 'match-host.log'; $clientLog = Join-Path $out 'match-client.log'
# The host log does not exist until the game writes to it; Select-String on a missing path throws.
function Count-HostLog($pattern) { if (Test-Path $hostLog) { @(Select-String -Path $hostLog -Pattern $pattern -ErrorAction SilentlyContinue).Count } else { 0 } }
Remove-Item $hostLog, $clientLog -ErrorAction SilentlyContinue
try {
  if ($Seed) { $env:STS2PVP_SEED = $Seed }
  if ($CustomDuel) { $env:STS2PVP_MODE = 'duel' }
  if ($ReadyDelay -gt 0) { $env:STS2PVP_READYDELAY = $ReadyDelay }
  if ($Burst) { $env:STS2PVP_BURST = '1' }
  if ($LobbyCheck) { $env:STS2PVP_LOBBYCHECK = '1' }
  if ($BuilderCheck) { $env:STS2PVP_BUILDERCHECK = '1' }
  if ($RematchCheck) { $env:STS2PVP_REMATCHCHECK = '1' }
  if ($Rematches -gt 0) { $env:STS2PVP_REMATCHES = $Rematches }
  if ($LobbyHealth) { $env:STS2PVP_LOBBYHEALTH = $LobbyHealth }
  if ($HostRules) { $env:STS2PVP_RULES = $HostRules }
  $env:STS2PVP_MATCH = 'host'; $env:STS2PVP_AUTOMATCH = $HostMode; $env:STS2PVP_LOGFILE = $hostLog
  if ($Shots) { $env:STS2PVP_SHOTS = (New-Item -ItemType Directory -Force (Join-Path $Shots 'host')).FullName }
  if ($HostDuelCards) { $env:STS2PVP_DUELCARDS = $HostDuelCards } else { Remove-Item Env:STS2PVP_DUELCARDS -ErrorAction SilentlyContinue }
  if ($HostDuelMaxHp) { $env:STS2PVP_DUELMAXHP = $HostDuelMaxHp } else { Remove-Item Env:STS2PVP_DUELMAXHP -ErrorAction SilentlyContinue }
  if ($HostRunHp -gt 0) { $env:STS2PVP_RUNHP = $HostRunHp } else { Remove-Item Env:STS2PVP_RUNHP -ErrorAction SilentlyContinue }
  if ($HostMaxHp -gt 0) { $env:STS2PVP_MAXHP = $HostMaxHp } else { Remove-Item Env:STS2PVP_MAXHP -ErrorAction SilentlyContinue }
  if ($HostRelic) { $env:STS2PVP_RELIC = $HostRelic } else { Remove-Item Env:STS2PVP_RELIC -ErrorAction SilentlyContinue }
  if ($HostDeck -gt 0) { $env:STS2PVP_DECK = $HostDeck } else { Remove-Item Env:STS2PVP_DECK -ErrorAction SilentlyContinue }
  $env:STS2PVP_CHARACTER = $HostCharacter
  if ($HostRematch) { $env:STS2PVP_REMATCH = $HostRematch } else { Remove-Item Env:STS2PVP_REMATCH -ErrorAction SilentlyContinue }
  $ownLoadouts = $HostLoadout -or $ClientLoadout
  if ($ownLoadouts) { $env:STS2PVP_LOADOUT = $HostLoadout }
  $h = Start-Process $exe -WorkingDirectory $GameDir -PassThru
  Start-Sleep -Seconds 25
  $env:STS2PVP_MATCH = 'join:127.0.0.1'; $env:STS2PVP_AUTOMATCH = $ClientMode; $env:STS2PVP_LOGFILE = $clientLog
  if ($Shots) { $env:STS2PVP_SHOTS = (New-Item -ItemType Directory -Force (Join-Path $Shots 'client')).FullName }
  if ($ClientDuelCards) { $env:STS2PVP_DUELCARDS = $ClientDuelCards } else { Remove-Item Env:STS2PVP_DUELCARDS -ErrorAction SilentlyContinue }
  if ($ClientDuelMaxHp) { $env:STS2PVP_DUELMAXHP = $ClientDuelMaxHp } else { Remove-Item Env:STS2PVP_DUELMAXHP -ErrorAction SilentlyContinue }
  if ($ClientRunHp -gt 0) { $env:STS2PVP_RUNHP = $ClientRunHp } else { Remove-Item Env:STS2PVP_RUNHP -ErrorAction SilentlyContinue }
  if ($ClientMaxHp -gt 0) { $env:STS2PVP_MAXHP = $ClientMaxHp } else { Remove-Item Env:STS2PVP_MAXHP -ErrorAction SilentlyContinue }
  if ($ClientRelic) { $env:STS2PVP_RELIC = $ClientRelic } else { Remove-Item Env:STS2PVP_RELIC -ErrorAction SilentlyContinue }
  if ($ClientDeck -gt 0) { $env:STS2PVP_DECK = $ClientDeck } else { Remove-Item Env:STS2PVP_DECK -ErrorAction SilentlyContinue }
  $env:STS2PVP_CHARACTER = $ClientCharacter
  if ($ClientRematch) { $env:STS2PVP_REMATCH = $ClientRematch } else { Remove-Item Env:STS2PVP_REMATCH -ErrorAction SilentlyContinue }
  if ($ownLoadouts) { $env:STS2PVP_LOADOUT = $ClientLoadout }
  $c = Start-Process $exe -WorkingDirectory $GameDir -PassThru
  $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
  while ($StopWhenLog -and -not $h.HasExited -and (Get-Date) -lt $deadline) {
    if ((Count-HostLog $StopWhenLog) -ge $StopWhenCount) { Start-Sleep -Seconds 5; foreach ($p in $h, $c) { if (-not $p.HasExited) { $p.Kill() } }; Write-Output "Stopped both copies at the host log line $StopWhenLog (x$StopWhenCount)"; break }
    Start-Sleep -Milliseconds 500
  }
  while ($StopAfterActs -gt 0 -and -not $h.HasExited -and (Get-Date) -lt $deadline) {
    if ((Count-HostLog 'duel result: act') -ge $StopAfterActs) { Start-Sleep -Seconds 15; foreach ($p in $h, $c) { if (-not $p.HasExited) { $p.Kill() } }; Write-Output "Stopped both copies after $StopAfterActs duel result(s)"; break }
    Start-Sleep -Milliseconds 500
  }
  while ($DropClientAt -gt 0 -and -not $c.HasExited -and (Get-Date) -lt $deadline) {
    if ((Count-HostLog 'RESOLVED') -ge $DropClientAt) { $c.Kill(); Write-Output "Dropped the client after duel turn $DropClientAt" }
    Start-Sleep -Milliseconds 100
  }
  while (($QuitClientWhen -or $DropClientWhen) -and -not $c.HasExited -and -not $h.HasExited -and (Get-Date) -lt $deadline) {
    if ($QuitClientWhen -and (Count-HostLog $QuitClientWhen)) { Start-Sleep -Seconds 3; $null = $c.CloseMainWindow(); Write-Output "Closed the client's window at the host log line $QuitClientWhen"; break }
    if ($DropClientWhen -and (Count-HostLog $DropClientWhen)) { Start-Sleep -Seconds 3; $c.Kill(); Write-Output "Dropped the client at the host log line $DropClientWhen"; break }
    Start-Sleep -Milliseconds 200
  }
  while ($QuitClientAt -gt 0 -and -not $c.HasExited -and (Get-Date) -lt $deadline) {
    if ((Count-HostLog 'RESOLVED') -ge $QuitClientAt) { $null = $c.CloseMainWindow(); Write-Output "Closed the client's window after duel turn $QuitClientAt"; break }
    Start-Sleep -Milliseconds 100
  }
  foreach ($p in $h, $c) {
    $left = [int][Math]::Max(1000, ($deadline - (Get-Date)).TotalMilliseconds)
    if (-not $p.WaitForExit($left)) { $p.Kill(); Write-Output "Stopped copy $($p.Id): still running after $TimeoutMinutes minutes" }
  }
} finally {
  'STS2PVP_MATCH','STS2PVP_MODE','STS2PVP_READYDELAY','STS2PVP_BURST','STS2PVP_LOBBYCHECK','STS2PVP_BUILDERCHECK','STS2PVP_REMATCHCHECK','STS2PVP_REMATCHES','STS2PVP_AUTOMATCH','STS2PVP_LOGFILE','STS2PVP_SEED','STS2PVP_SHOTS','STS2PVP_CHARACTER','STS2PVP_DECK','STS2PVP_RELIC','STS2PVP_DUELCARDS','STS2PVP_MAXHP','STS2PVP_RUNHP','STS2PVP_DUELMAXHP','STS2PVP_REMATCH','STS2PVP_LOBBYHEALTH','STS2PVP_RULES' | ForEach-Object { Remove-Item "Env:$_" -ErrorAction SilentlyContinue }
  if ($ownLoadouts) { Remove-Item Env:STS2PVP_LOADOUT -ErrorAction SilentlyContinue }
}
foreach ($f in $hostLog, $clientLog) {
  Write-Output "== $f"
  if (Test-Path $f) { Select-String -Path $f -Pattern '\[match\] (seed|duel result|RewardEarned|match over|RESULT|ERROR)' | ForEach-Object Line } else { Write-Output 'no log' }
}
# Both sides must have resolved every duel turn to the same state.
$hashes = foreach ($f in $hostLog, $clientLog) { if (Test-Path $f) { ,@(Select-String -Path $f -Pattern 'RESOLVED.*hash=(\S+)' | ForEach-Object { $_.Matches[0].Groups[1].Value }) } else { ,@() } }
$same = ($hashes[0].Count -gt 0) -and (($hashes[0] -join ',') -eq ($hashes[1] -join ','))
Write-Output "duel turns: host $($hashes[0].Count), client $($hashes[1].Count); hashes match: $same"
