# Founder counts and housing capacity

[Phase 3](../../../docs/human-population-and-reproduction-plan.md) compares four, eight and twelve founders under the [Phase 2 rules](../population-non-ga-v2/README.md), then changes housing with four founders. The headless options apply to one world and its regenerations. Ordinary gameplay uses four founders and capacity limits. The simulation version is `non-ga-v3` and the profile streams still use `non-ga-v2`.

## Replay

Run from the project root in PowerShell 7. The reference used Windows, Godot 4.7.2 .NET and .NET SDK 10.0.405 with an optimized Debug build. For a shorter comparison, select rows by seed, founder count and housing. Full observer parity doubles simulation time. Set `verify=true` for any row to request it.

```powershell
dotnet build -p:Optimize=true
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
foreach ($test in 'HumanSimulationCheck','HumanWorldCheck','HumanStressCheck','AnimalWorldCheck') {
    godot_console --headless "res://tests/$test.tscn"
    if ($LASTEXITCODE -ne 0) { throw "$test failed" }
}
foreach ($case in Import-Csv tests/fixtures/population-non-ga-v3/summary.csv) {
    $base = ".godot/$($case.housing)-$($case.founders)-$($case.seed)"
    godot_console --headless res://tests/EcosystemCheck.tscn -- "seed=$($case.seed)" size=256 seconds=7200 hz=60 families=control "founders=$($case.founders)" "housing=$($case.housing)" "csv=$base.csv" "diagnostics=$base.json" "verify=$($case.replay)"
    if ($LASTEXITCODE -ne 0) { throw "Simulation failed for $base" }
    ./tests/verify_population_baseline.ps1 -Path "$base.json"
}
```

The [verifier](../../verify_population_baseline.ps1) checks the full lifecycle hash for each configuration. Four-founder comparisons also cover [profiles](humans.csv), [placements](placement-probe.csv) and [litters](litters.csv) for the selected housing version. These three files here contain capacity runs only. The [JSON field guide](../population-17e4928/README.md#read-the-companion-json) explains the original family records.

## Reading the summary

The [40 runs](summary.csv) use 256 x 256 maps at 60 Hz. World-local IDs and founder lines are independent across runs.

| Columns | Definition |
|---|---|
| `founders`, `placed` | Requested and realized unrelated adults. The separate placement probes do not enter the natural population. |
| `births`, `litters`, `singles`, `twins`, `triplets` | Individual newborns, successful litters and counts by litter size. |
| `multi`, `overflow` | Litters with two or more feasible pairs, and litters larger than the available beds immediately before birth. |
| `peak`, `end`, `lines`, `depth` | Peak and final living humans, distinct founders represented by living descendants at the end, and deepest generation reached. Both parents contribute ancestry. Founders have depth zero. |
| `recentBirths`, `finalReady`, `compatible`, `viable` | Births in the final 756 seconds, feasible pairs at the last check, compatible living adult pairs in the same village at the end, and the plan's viability indicator. |
| `deprivation`, `hungry`, `living` | Deprivation deaths, one-second human samples at hunger ≥ 0.95, and all living human samples including unsettled people. |
| `crowded`, `housedChecks` | Occupied village checks with more members than beds, and all occupied village checks with at least one completed bed. Joining an existing village can still cause crowding. |
| `hall`, `shelter`, `extinct` | First second with a completed hall or shelter anywhere in the world and time of last human death if extinct. Blanks mean the event did not occur. Construction snapshots capture changes at one-second resolution and stock levels every minute. |
| `replay`, `sha256` | Whether a second observer-free pass matched in memory, and the hash of the complete lifecycle CSV. |
