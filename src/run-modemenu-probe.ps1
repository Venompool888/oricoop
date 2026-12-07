# One game copy walks the mode menu (ORICOOP_MODEMENU_PROBE=1): single / local / online -> server page -> ... (T-091 check).
param([string]$Repo = 'C:\OriCoop-wt\T-091', [int]$TimeoutSec = 150)
$ErrorActionPreference = 'Stop'
. (Join-Path $Repo 'src\test-launch.ps1')
Start-TestRun -Copy a
$testSaves = Join-Path $TL_AppData[0] 'Ori and the Blind Forest DE'
$pristine = 'C:\OriCoop\save-backup\20261114-150138'
if (Test-Path $pristine) { Copy-Item "$pristine\*" $testSaves -Force }
try {
    $vars = @{ LOCALAPPDATA = $TL_AppData[0]; ORICOOP_MODEMENU_PROBE = '1'; ORICOOP_SLOT = '1' }
    $p = Start-TestGame -Arguments '-screen-fullscreen 0 -screen-width 1280 -screen-height 720' -Vars $vars -Tag 'modeprobe'
    if (-not (Wait-TestGames @($p) $TimeoutSec)) { $p.Kill(); "TIMEOUT: game killed after $TimeoutSec s" }
}
finally { Complete-TestRun }
$log = Get-Content (Join-Path $TL_GameDir 'BepInEx\LogOutput.log')
'--- mode menu probe lines ---'
$log | Select-String 'mode menu probe|mode menu: page|host mode' | Select-Object -Last 30 | ForEach-Object Line
'--- probe errors ---'
$err = @($log | Select-String 'mode menu probe:.*(expected|still listed)')
$err | ForEach-Object Line
if ($err.Count -eq 0 -and ($log | Select-String 'mode menu: page servermode')) { 'MODEMENU PROBE PASS' } else { 'MODEMENU PROBE FAIL (errors=' + $err.Count + ')' }
Exit-TestRun
