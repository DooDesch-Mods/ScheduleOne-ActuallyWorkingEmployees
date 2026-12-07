<#
Long botanist and packager actions against the stuck-work watchdog (Fix 7).

A botanist at a pot and a packager at a packaging station or brick press show no progress until the action ends: they
do not move and the item counts stay the same. With an action time above "Stuck task time before restart" Fix 7 used
to release the task in the middle of every action, so the employee never finished it. The watchdog must allow at least
the configured action time.

    pwsh -File tests/awe-long-action.ps1 -Slot mptest2 [-ActionSeconds 60] [-StuckSeconds 30] [-WatchSeconds 300]

Needs a loaded save with botanists at pots and packagers at stations (template 'played'). Sets the stuck time to its
minimum and the water, soil, sow, additive, mushroom-bed, packaging and brick-press times above it, raises the water
level so pots get watered, and watches the employees through 'awe stuckwork'. Checks:
  long-action-seen         an employee stood at a timed action longer than the stuck time
  no-restart-mid-action    no [Fix7] restart of a timed action in the window
  action-finished          an employee that stood at least ActionSeconds - 10 s at one action moved on without a restart
  limit-covers-action      'awe stuckwork' reports a limit of at least ActionSeconds at a timed action
Resets every option it set. Prints PASS or FAIL per check and a SUMMARY line.
#>
param(
    [Parameter(Mandatory)][string]$Slot,
    [int]$ActionSeconds = 60,
    [int]$StuckSeconds = 30,
    [int]$WatchSeconds = 300
)
$s1 = Join-Path $PSScriptRoot '..\..\Workspace\tools\bridge\s1.py'
if (-not (Test-Path $s1)) { $s1 = 'F:\Projects\Mods\Schedule1\Workspace\tools\bridge\s1.py' }
$env:PYTHONIOENCODING = 'utf-8'
$pass = 0; $fail = 0
function Result([bool]$ok, [string]$name, [string]$detail) {
    if ($ok) { $script:pass++; Write-Host "PASS $name $detail" } else { $script:fail++; Write-Host "FAIL $name $detail" }
}
function S1 { param([Parameter(ValueFromRemainingArguments)][string[]]$A) (& python $s1 --slot $Slot @A 2>&1 | Out-String).Trim() }
function Wait-Seconds([double]$s) { $t = (Get-Date).AddSeconds($s); while ((Get-Date) -lt $t) { Start-Sleep -Milliseconds 250 } }

$grow = 'AddSoilToGrowContainerBehaviour|ApplyAdditiveToGrowContainerBehaviour|ApplySpawnToMushroomBedBehaviour|SowSeedInPotBehaviour|WaterPotBehaviour|PackagingStationBehaviour|BrickPressBehaviour'
$timeKeys = 'botanist.watertime', 'botanist.soiltime', 'botanist.sowtime', 'botanist.additivetime', 'botanist.mushroombedtime', 'packager.packagingstationtime', 'packager.brickpresstime'
$allKeys = $timeKeys + 'botanist.waterlevel', 'botanist.criticalwaterlevel', 'reliability.stuckworkseconds'

function GrowRestarts {
    @((S1 log --grep '[Fix7] restarted' -n 2000) -split "`n" | Where-Object { $_ -match 'Fix7\] restarted .*\((?:Botanist|Packager)\)' -and $_ -match $grow }).Count
}
function Finish {
    foreach ($k in $allKeys) { S1 run "awe reset $k" | Out-Null }
    Write-Host "SUMMARY long-action pass=$pass fail=$fail"
    exit ([int]($fail -gt 0))
}

S1 run 'settimescale 1' | Out-Null
S1 time 0700 | Out-Null
foreach ($k in $timeKeys) {
    $r = S1 run "awe set $k $ActionSeconds"
    if ($r -notmatch [regex]::Escape($k)) { Write-Host "  set $k : $r" }
}
S1 run 'awe set botanist.criticalwaterlevel 0.9' | Out-Null
S1 run 'awe set botanist.waterlevel 1' | Out-Null
S1 run "awe set reliability.stuckworkseconds $StuckSeconds" | Out-Null
$check = S1 run 'awe get reliability.stuckworkseconds'
Write-Host "  $(($check -split "`n" | Select-Object -Last 1))"

$before = GrowRestarts
Write-Host "  grow restarts before: $before"

# Per botanist: the grow action it stands at, the longest stillFor seen at it, and whether it then moved on.
$state = @{}
$maxStill = 0; $maxLimit = 0; $finished = @()
$deadline = (Get-Date).AddSeconds($WatchSeconds)
while ((Get-Date) -lt $deadline) {
    $lines = (S1 run 'awe stuckwork') -split "`n" | Where-Object { $_ -match '\[Fix7\] (.+?) \((?:Botanist|Packager)\): behaviour=(\S+) work=(\w+) moving=(\w+) stillFor=(\d+)s limit=(\S+)s' }
    foreach ($l in $lines) {
        if ($l -notmatch '\[Fix7\] (.+?) \((?:Botanist|Packager)\): behaviour=(\S+) work=(\w+) moving=(\w+) stillFor=(\d+)s limit=(\S+)s') { continue }
        $name = $Matches[1]; $beh = $Matches[2]; $moving = $Matches[4]; $still = [int]$Matches[5]; $limit = $Matches[6]
        $atGrow = $moving -eq 'False' -and $beh -match "^($grow)$"
        $prev = $state[$name]
        if ($atGrow) {
            if ($still -gt $maxStill) { $maxStill = $still }
            if ($limit -match '^\d+$' -and [int]$limit -gt $maxLimit) { $maxLimit = [int]$limit }
            if ($prev -and $prev.Beh -eq $beh -and $still -ge $prev.Still) { $prev.Still = $still }
            else {
                if ($prev -and $prev.Still -ge ($ActionSeconds - 10)) { $finished += "$name $($prev.Beh) after $($prev.Still) s" }
                $state[$name] = [pscustomobject]@{ Beh = $beh; Still = $still }
            }
        } elseif ($prev) {
            if ($prev.Still -ge ($ActionSeconds - 10)) { $finished += "$name $($prev.Beh) after $($prev.Still) s" }
            $state.Remove($name)
        }
    }
    if ($finished.Count -gt 0 -and $maxStill -gt $StuckSeconds) { break }
    Wait-Seconds 3
}
$after = GrowRestarts
Result ($maxStill -gt $StuckSeconds) 'long-action-seen' "longest stand at a grow action: $maxStill s (stuck time $StuckSeconds s, action $ActionSeconds s)"
Result ($after -eq $before) 'no-restart-mid-action' "grow restarts $before -> $after"
if ($after -gt $before) {
    $last = ((S1 log --grep '[Fix7] restarted' -n 2000) -split "`n" | Where-Object { $_ -match $grow } | Select-Object -Last 1)
    Write-Host "  last: $last"
}
Result ($finished.Count -gt 0) 'action-finished' ($(if ($finished.Count) { $finished[0] } else { 'no botanist finished a long grow action' }))
Result ($maxLimit -ge $ActionSeconds) 'limit-covers-action' "highest limit at a grow action: $maxLimit s"
Finish
