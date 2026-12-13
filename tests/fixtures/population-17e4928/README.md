# Human population baseline

Phase 1 of the [population plan](../../../docs/human-population-and-reproduction-plan.md) preserves the original Non-GA behavior, including known seed reuse and housing overflow. The CSV fixtures come from the [13 December 2026 audit](../../../docs/world-simulation-readiness.md) of commit `17e4928dfd34943425e7dcb77ccae081ee10928c` on Windows with Godot 4.7.2 .NET, .NET SDK 10.0.405 and a Debug build. All historical runs used 60 Hz and four founders.

| Fixture | Scope |
|---|---|
| [summary.csv](summary.csv) | SHA-256 of each original lifecycle CSV and population outcomes for ten 256 × 256 runs and two shorter size checks |
| [humans.csv](humans.csv) | 40 founders and 90 children from the ten long runs |
| [placement-probe.csv](placement-probe.csv) | Four manual placements per long run in a discarded instance of the world |
| [litters.csv](litters.csv) | All 54 litters, including parent IDs, feasible pair counts and spare beds immediately before each birth |

The original audit's `matched` and `replayThrough` columns describe its replay coverage. The hashes cover each **complete** production run. Keep these fixtures unchanged when the next phase corrects the generator. Save the new control under a separate version.

## Quick check

From the project root, use the Godot .NET console executable for your platform. The output paths are filesystem paths relative to the working directory. Use distinct paths for each run.

```sh
dotnet build
godot_console --headless res://tests/HumanSimulationCheck.tscn
godot_console --headless res://tests/EcosystemCheck.tscn -- seed=0 size=256 seconds=600 hz=60 diagnostics=.godot/families.json csv=.godot/families.csv verify=true
```

The 600-second run exercises three litters on the original simulation. The first has four eligible pairs. This short check tests replay parity. Use the exact durations below for historical comparisons.

- `diagnostics=<file.json>` enables the observer. Omitting this argument leaves the ordinary first-feasible search in place. The existing `csv=` option remains independent.
- `verify=true` requires diagnostics and doubles the simulation work. It regenerates the world, confirms the observer was cleared and compares every ledger event and human profile in memory, including full-precision times. Both passes capture initial characteristics. Only the first counts all candidate pairs.
- The placement probe runs before regeneration. It tries up to four successful placements near the founders. Its IDs can repeat in the natural run. The artificial child, elder and wildlife death used by the lifecycle self-test never enter the natural trace.

## Replay the historical matrix

Run the following in PowerShell 7 after building. The script checks each export against its historical configuration. Add `verify=true` after the Godot argument separator to also run a second pass without exhaustive counting.

```powershell
foreach ($case in Import-Csv tests/fixtures/population-17e4928/summary.csv) {
    $output = ".godot/population-$($case.seed)-$($case.size).json"
    godot_console --headless res://tests/EcosystemCheck.tscn -- "seed=$($case.seed)" "size=$($case.size)" "seconds=$($case.seconds)" hz=60 "diagnostics=$output"
    if ($LASTEXITCODE -ne 0) { throw "Simulation failed for $output" }
    ./tests/verify_population_baseline.ps1 -Path $output
}
```

The verifier checks the original CSV hash for all sizes. The 256 × 256 comparisons also check the individual profiles, initial skill scores, placements, parent links, lineage depth, deaths, birth times, litter sizes, pair counts and spare beds. Historical times have six decimal places. The two other sizes have no historical profile fixtures.

## Read the companion JSON

Each document describes one run. Its metadata includes a unique `RunId`, the source commit embedded by the .NET SDK, assembly ID, build configuration, engine and runtime versions, simulation version, seed, dimensions, duration, tick rate, founder setting and replay status. The commit can be null in a build without source revision metadata. Local edits can change the assembly ID without changing the commit. `LifecycleSha256` uses UTF-8 with CRLF line endings to match the original Windows CSVs.

Join `Humans[].Id` to the population CSV within the same run. `PlacementProbe` has its own ID scope. Entry profiles include the 12 scores, a 64-bit hexadecimal mask and five initial skill scores. Newborns are captured at the end of the birth tick before their first action. Depth starts at zero and increases by one over the deeper parent. `End` and `Death` are null for survivors.

`FamilyChecks` contains a row per occupied village at each scheduled check, identified by simulation time and founding tile. Null coordinates mark a check with no settled population. `Living` counts all living humans at observation time. `Members` and `Beds` refer to the village before the litter. `ReadyFemales` and `ReadyMales` include personal cooldowns even when housing or the village cooldown prevents a birth.

The remaining counts are cumulative. Read left to right in this order.

| Field | Pairs still eligible after this condition |
|---|---|
| `AdultPairs` | One adult of each sex, counted once per pair |
| `Housing` | At least one spare bed in completed housing |
| `VillageCooldown` | The village may have another litter |
| `Needs` | Both adults meet the threat, health, hunger and fatigue rules |
| `ParentCooldown` | Both personal cooldowns have elapsed |
| `Ancestry` | The existing compatibility rule permits this pairing |
| `Bond` | The greeting requirement is met |
| `Proximity` | The adults are within the family radius |
| `Dependents` | Fewer than two dependent children for this pair |
| `Home` | A completed home is in range of both adults under the existing home priority rule |
| `FeasiblePairs` | At least three unoccupied birth tiles reachable from the preferred home |

The home check uses the existing distance test. The birth tile check searches from the home's access point. One pair contributes at most once regardless of the number of homes. The first feasible pair's IDs are checked against the actual birth events before export. `LitterSize` is zero when no birth occurred. Exclude zero-litter rows when calculating the fraction of litters with a choice of parents.
