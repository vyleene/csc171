# Four-founder Non-GA control

Phase 2 of the [population plan](../../../docs/human-population-and-reproduction-plan.md) changed how placed humans and newborns roll attributes and traits. This control keeps four founders and the original housing and family rules. Use it for the founder and housing experiments. The [Phase 1 fixtures](../population-17e4928/README.md) retain the original seed reuse for historical comparisons.

The [summary](summary.csv) covers ten two-hour worlds and two 30-minute size checks at 60 Hz. Each run was replayed in full with family diagnostics disabled. The [human profiles](humans.csv), [placement probes](placement-probe.csv) and [litters](litters.csv) cover only the ten 256 x 256 worlds. Probes run in a discarded world before regeneration. A blank `founderMatch` means no founder shared all 12 attributes and the trait mask. `overCapacity` is 1 when the litter exceeded the spare beds at that check.

## Reproduce the control

The reference runs used Windows, Godot 4.7.2 .NET, .NET SDK 10.0.405 and a Debug build. From the project root in PowerShell 7, run the following commands. For a single comparison, filter the imported rows by both seed and size.

```powershell
dotnet build
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
foreach ($test in 'HumanSimulationCheck','HumanWorldCheck','HumanStressCheck','AnimalWorldCheck') {
    godot_console --headless "res://tests/$test.tscn"
    if ($LASTEXITCODE -ne 0) { throw "$test failed" }
}
foreach ($case in Import-Csv tests/fixtures/population-non-ga-v2/summary.csv) {
    $base = ".godot/control-$($case.seed)-$($case.size)"
    godot_console --headless res://tests/EcosystemCheck.tscn -- "seed=$($case.seed)" "size=$($case.size)" "seconds=$($case.seconds)" hz=60 founders=4 housing=legacy "csv=$base.csv" "diagnostics=$base.json" verify=true
    if ($LASTEXITCODE -ne 0) { throw "Simulation failed for $base" }
    ./tests/verify_population_baseline.ps1 -Path "$base.json"
}
```

The [verifier](../../verify_population_baseline.ps1) selects the reference set from the JSON's `SimulationVersion`. It checks the lifecycle SHA-256 for all sizes and compares profiles, initial skills, placements, parentage, deaths and litter details for 256 x 256 runs. The replay check compares full-precision events and profiles within each run. The fixtures store times to six decimal places. See the [JSON field guide](../population-17e4928/README.md#read-the-companion-json) for the family observations.
