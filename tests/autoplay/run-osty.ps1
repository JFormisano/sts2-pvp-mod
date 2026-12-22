<#
The game checks for the opponent's character and Osty, against the INSTALLED mod. Takes about two matches' time.
Usage:  powershell -File tests\autoplay\run-osty.ps1 [-SkipMatches]
Pictures go to tests\autoplay\out\osty\. Mouse aiming and overlaps need a person: run aimosty with STS2PVP_AUTOPLAY_QUIT=0
and drag a Strike onto Osty once the script has finished.
#>
param([switch]$SkipMatches, [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2')
$out = Join-Path $PSScriptRoot 'out\osty'
function Invoke-Shots($name, $scenario) {
  $env:STS2PVP_SHOTS = (New-Item -ItemType Directory -Force (Join-Path $out $name)).FullName
  & (Join-Path $PSScriptRoot 'run-autoplay.ps1') -Scenarios $scenario -GameDir $GameDir
  $errors = @(Select-String -Path (Join-Path $PSScriptRoot "out\$scenario.log") -Pattern '\[duel\].*(failed|FAULT)|Exception')
  Write-Output "$name : $($errors.Count) error lines in the log"; $errors | Select-Object -First 5 | ForEach-Object Line
}
Invoke-Shots 'aim' 'aimosty'
Invoke-Shots 'cycle' 'ostycycle'
Invoke-Shots 'debuffs' 'ostydebuffs'
# Icon rows and the opponent's list beside Osty; also a bot-duel win while he is alive.
$env:STS2PVP_OPPONENT_CHARACTER = 'NECROBINDER'
Invoke-Shots 'crowded' 'readout'
Remove-Item Env:STS2PVP_OPPONENT_CHARACTER, Env:STS2PVP_SHOTS -ErrorAction SilentlyContinue
if (-not $SkipMatches) {
  $match = Join-Path $PSScriptRoot 'run-match.ps1'
  Write-Output '== Necrobinder against Necrobinder: hashes must match'
  & $match -HostCharacter NECROBINDER -ClientCharacter NECROBINDER -HostMode win -ClientMode lose -Shots (Join-Path $out 'mirror') -GameDir $GameDir
  Write-Output '== Ironclad loses to Necrobinder while her Osty lives, then plays on into the next act'
  & $match -HostCharacter NECROBINDER -ClientCharacter IRONCLAD -HostMode win -ClientMode lose -Shots (Join-Path $out 'loser') -GameDir $GameDir
}
