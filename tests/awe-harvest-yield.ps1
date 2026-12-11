<#
Botanist harvest with a raised yield (Nexus bug "Botanist harvest bug have empty hands", AWE 1.5.0).

Vanilla HarvestPotBehaviour.OnActionSuccess switches off one bud per unit of product. A mod that raises the yield in
GetHarvestedProduct makes that loop run past the bud list: ArgumentOutOfRangeException, the botanist stands at the
pot and never carries the harvest away. The harvest guard does the harvest itself and cuts only the buds.

    pwsh -File tests/awe-harvest-yield.ps1 -Slot mptest [-WatchSeconds 240]

Needs a Debug build and a loaded save with botanists at pots (template 'played'). 'awe harvestyield <n> [off]' adds n
units to every weed and coca harvest like a yield mod; 'off' bypasses the guard. Checks:
  repro-crash          guard off, yield +2: the vanilla harvest throws the reported exception
  guard-no-crash       guard on, yield +2: no new exception while botanists harvest
  guard-harvested      guard on, yield +2: the guard counted a harvest with a raised yield
  guard-carries        guard on: a botanist carries a harvest away (MoveItemBehaviour) after a guarded harvest
  owners-logged        the Harmony owners of GetHarvestedProduct are named once in the log
  plain-harvest        yield +0: the guard harvests without reporting a raised yield
Prints PASS or FAIL per check and a SUMMARY line.
#>
param(
    [Parameter(Mandatory)][string]$Slot,
    [int]$WatchSeconds = 240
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

function Crashes { @((S1 log --grep 'HarvestPotBehaviour.OnActionSuccess' -n 5000) -split "`n" | Where-Object { $_ -match 'HarvestPotBehaviour\.OnActionSuccess' }).Count }
function Status {
    $l = (S1 run 'awe harvestyield') -split "`n" | Where-Object { $_ -match 'harvests=(\d+) yieldRaised=(\d+)' } | Select-Object -Last 1
    if ($l -match 'harvests=(\d+) yieldRaised=(\d+)') { return [pscustomobject]@{ Harvests = [int]$Matches[1]; Raised = [int]$Matches[2] } }
    return [pscustomobject]@{ Harvests = -1; Raised = -1 }
}
function SetYield([string]$arg) { S1 run "awe harvestyield $arg" | Out-Null }
function Finish {
    SetYield '0'
    S1 run 'awe reset reliability.stuckworkseconds' | Out-Null
    Write-Host "SUMMARY harvest-yield pass=$pass fail=$fail"
    exit ([int]($fail -gt 0))
}

S1 run 'settimescale 1' | Out-Null
S1 time 0700 | Out-Null
S1 run 'awe set reliability.stuckworkseconds 30' | Out-Null

# A: guard off, yield +2 -> the vanilla loop runs past the bud list.
$c0 = Crashes
SetYield '2 off'
S1 run 'growplants' | Out-Null
$deadline = (Get-Date).AddSeconds($WatchSeconds)
while ((Get-Date) -lt $deadline -and (Crashes) -le $c0) { Wait-Seconds 3 }
$c1 = Crashes
Result ($c1 -gt $c0) 'repro-crash' "OnActionSuccess exceptions $c0 -> $c1"

# B: guard on, yield +2.
SetYield '2'
$s0 = Status
S1 run 'growplants' | Out-Null
$carried = $false
$deadline = (Get-Date).AddSeconds($WatchSeconds)
while ((Get-Date) -lt $deadline) {
    $s = Status
    if (-not $carried -and $s.Raised -gt $s0.Raised) {
        $carried = [bool]((S1 run 'awe stuckwork') -split "`n" | Where-Object { $_ -match '\(Botanist\): behaviour=MoveItemBehaviour' })
    }
    if ($s.Raised -gt $s0.Raised + 1 -and $carried) { break }
    Wait-Seconds 3
}
$s1st = Status
$c2 = Crashes
Result ($c2 -eq $c1) 'guard-no-crash' "OnActionSuccess exceptions $c1 -> $c2"
Result ($s1st.Raised -gt $s0.Raised) 'guard-harvested' "raised-yield harvests $($s0.Raised) -> $($s1st.Raised) (all harvests $($s0.Harvests) -> $($s1st.Harvests))"
Result $carried 'guard-carries' ($(if ($carried) { 'a botanist runs MoveItemBehaviour after a guarded harvest' } else { 'no botanist seen carrying' }))
$owners = (S1 log --grep 'Harmony owners on Plant.GetHarvestedProduct' -n 5000) -split "`n" | Where-Object { $_ -match 'Harmony owners' } | Select-Object -Last 1
Result ([bool]$owners) 'owners-logged' "$owners"

# C: yield +0 -> plain harvest through the guard, no raised yield reported.
SetYield '0'
$p0 = Status
S1 run 'growplants' | Out-Null
$deadline = (Get-Date).AddSeconds($WatchSeconds)
while ((Get-Date) -lt $deadline -and (Status).Harvests -le $p0.Harvests) { Wait-Seconds 3 }
$p1 = Status
Result ($p1.Harvests -gt $p0.Harvests -and $p1.Raised -eq $p0.Raised -and (Crashes) -eq $c2) 'plain-harvest' "harvests $($p0.Harvests) -> $($p1.Harvests), raised $($p0.Raised) -> $($p1.Raised)"
Finish
