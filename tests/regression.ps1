#Requires -Version 7.2
param([switch]$Benchmark)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
node tests/ga-report.test.cjs
if ($LASTEXITCODE) { throw 'GA reporting checks failed' }
$dir = (New-Item -ItemType Directory -Path ".godot/stability/checks-$(Get-Date -Format yyyyMMdd-HHmmss-fff)" -Force).FullName
Write-Host "Results in $dir"
dotnet build -c Debug -p:Optimize=true
if ($LASTEXITCODE) { throw 'Build failed' }

function Invoke-CheckScene($Scene, $Marker, $Label, $Options = @()) {
    $out = "$dir/$Label.out"
    godot_console --headless --log-file "$dir/$Label.log" "res://tests/$Scene.tscn" -- @Options *> $out
    if ($LASTEXITCODE -or (Select-String 'ERROR:' $out) -or !(Select-String -SimpleMatch $Marker $out)) {
        throw "Check failed or incomplete. See $out"
    }
    Get-Content $out | Write-Host
}
godot_console --headless --log-file "$dir/settings.log" --script res://tests/ga_settings_check.gd *> "$dir/settings.out"
if ($LASTEXITCODE -or (Select-String 'ERROR:' "$dir/settings.out") -or
    !(Select-String -SimpleMatch 'GA settings checks passed.' "$dir/settings.out")) {
    throw "GA settings check failed. See $dir/settings.out"
}
godot_console --headless --log-file "$dir/hud.log" --quit-after 90 --script res://tests/world_hud_check.gd *> "$dir/hud.out"
if ($LASTEXITCODE -or (Select-String 'ERROR:' "$dir/hud.out") -or
    !(Select-String -SimpleMatch 'World HUD checks passed.' "$dir/hud.out")) {
    throw "World HUD check failed. See $dir/hud.out"
}
godot_console --headless --log-file "$dir/save.log" --quit-after 3600 --script res://tests/save_game_check.gd *> "$dir/save.out"
if ($LASTEXITCODE -or (Select-String 'ERROR:' "$dir/save.out") -or
    !(Select-String -SimpleMatch 'Save and menu checks passed.' "$dir/save.out")) {
    throw "Save and menu check failed. See $dir/save.out"
}
godot_console --headless --log-file "$dir/tree.log" --quit-after 60 --script res://tests/family_tree_check.gd *> "$dir/tree.out"
if ($LASTEXITCODE -or (Select-String 'ERROR:' "$dir/tree.out") -or
    !(Select-String -SimpleMatch 'Family tree checks passed.' "$dir/tree.out")) {
    throw "Family tree check failed. See $dir/tree.out"
}
Invoke-CheckScene StabilityChecks 'Stability checks passed.' stability
Invoke-CheckScene AnimalWorldCheck 'Animal headless checks passed.' wildlife @('--simulation-only')
if ($Benchmark) {
    $data = foreach ($i in 1..3) {
        Invoke-CheckScene HumanStressCheck 'Stress checks passed.' "stress$i"
        foreach ($line in Get-Content "$dir/stress$i.out") {
            if ($line -match '^Humans=(\d+); ticks=1200; .*p95=([\d.]+) ms; allocated=([\d.]+) MiB; .*state=(\w+);') {
                [pscustomobject]@{run=$i; humans=[int]$Matches[1]; p95=[double]$Matches[2]; MiB=[double]$Matches[3]; state=$Matches[4]}
            }
        }
    }
    $data | Export-Csv "$dir/stress.csv" -NoTypeInformation
    if ($data.Count -ne 9) { throw 'Missing stress results' }
    foreach ($n in ($data.humans | Sort-Object -Unique)) {
        $samples = $data | Where-Object humans -eq $n | Sort-Object p95
        if ($samples.Count -ne 3 -or ($samples.state | Sort-Object -Unique).Count -ne 1) { throw "Incomplete or divergent benchmark for $n" }
        Write-Host "$n humans median p95 $($samples[1].p95) ms"
    }
}
