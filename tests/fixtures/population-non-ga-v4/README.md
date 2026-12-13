# Family formation and village exchange

The [Phase 4 results](../../../docs/human-population-and-reproduction-plan.md) use ten 256 x 256 seeds per configuration, each run for 7,200 seconds at 60 Hz. Four founders and capacity-limited births remain the defaults. The eight-founder runs are a separate comparison.

| Headless option | Active rules |
|---|---|
| `families=control` | [Phase 3 control](../population-non-ga-v3/README.md) |
| `families=visits` | Add return visits while retaining historical compatibility for comparison |
| `families=kinship` | Use explicit kinship exclusions with return visits |
| `families=exchange` | Also allow visits and checked moves between settlements. This is the gameplay setting. |

## Reproduce the runs

The reference used Windows, Godot 4.7.2 .NET and .NET SDK 10.0.405. In PowerShell 7 from the project root, run the following. Filter the imported rows to select a single seed or configuration.

```powershell
dotnet build -p:Optimize=true
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
foreach ($test in 'HumanSimulationCheck','HumanWorldCheck','HumanStressCheck','AnimalWorldCheck') {
    godot_console --headless "res://tests/$test.tscn"
    if ($LASTEXITCODE -ne 0) { throw "$test failed" }
}
foreach ($case in Import-Csv tests/fixtures/population-non-ga-v4/summary.csv) {
    $base = ".godot/$($case.stage)$($case.founders)-$($case.seed)"
    godot_console --headless res://tests/EcosystemCheck.tscn -- "seed=$($case.seed)" size=256 seconds=7200 hz=60 "founders=$($case.founders)" "families=$($case.stage)" "csv=$base.csv" "diagnostics=$base.json" "verify=$($case.replay)"
    if ($LASTEXITCODE -ne 0) { throw "Simulation failed for $base" }
    ./tests/verify_population_baseline.ps1 -Path "$base.json"
}
```

The [fixture verifier](../../verify_population_baseline.ps1) checks the complete lifecycle hash for each row. The control uses Phase 3 profiles. The four-founder exchange runs additionally compare the [human profiles](humans.csv), [placement probes](placement-probe.csv) and [litters](litters.csv) in this folder. Only these ten exchange runs used full observer-free replay in this experiment.

## Read the data

The [summary](summary.csv) keeps one row per world and configuration. Times are in simulated seconds. The [adult records](adults.csv) join on stage, founder count, seed and human ID. Blanks indicate a milestone never observed before death or the end of the run. A zero wait means the milestone was already present at adulthood or occurred during the same sample.

- `adults` counts people observed as adults in one-second samples. Founders start as adults. For children, adulthood begins 756 seconds after birth. `bonded` requires a living compatible adult with two greetings, including childhood greetings. The first qualifying sample gives the bond time to within one second. First child times use recorded births. Median waits include only people reaching that milestone.
- `firstBond`, `firstSettlement` and `firstBirth` are world times. A stockpile can form between adults who are ineligible to reproduce together. `independent` counts successful pairs establishing independent households, including reuse of a vacant settlement site.
- `separated` counts distinct compatible pairs observed in different villages while the woman had no compatible adult man in her own village. This is a measure of isolation. It does not test route, housing or food availability.
- `invitations` counts scheduled visits. `moves` counts completed changes of village after arrival. `uniquePairs` counts distinct pairs passing every family check at least once. `newAfterMove` counts pairs first passing the checks after one member moved. A temporal association alone cannot establish causation.
- `recentBirths`, `ready`, `compatible` and `viable` use the [population plan](../../../docs/human-population-and-reproduction-plan.md) definition. `hungry` and `living` are one-second human samples. `starved` counts deprivation deaths.
- Columns from `AdultPairs` through `FeasiblePairs` count checks by the first stage that left **zero** pairs. `AdultPairs` includes checks with no occupied village. `Passed` counts successful checks. The [original JSON field guide](../population-17e4928/README.md#read-the-companion-json) describes each stage.
