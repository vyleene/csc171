# Kinfield world simulation and GA readiness

**13 December 2026 · Start isolated GA development. Hold comparative experiments and player-facing activation.**

The engine completed every tested world, with balanced population records and repeatable outcomes. The current Non-GA baseline confounds inheritance measurements. It duplicates some founder characteristics, and ordinary villages rarely offer the selector a choice. Nine of ten long runs lost all humans. The tenth ended with two elders, so none could produce another child without an intervention.

## What passed

The original project at `17e4928` rebuilt with zero errors or warnings on Windows, Godot 4.7.2 .NET, .NET SDK 10.0.405, Debug. The existing settings preview and draft GA plan were left in place. No production logic changed. All runs used the current Non-GA behavior.

- **12 production worlds** advanced 4,536,000 fixed ticks at 60 Hz, totaling 21 simulated hours. All 44,063 events reconciled. Across runs, 1,240 arrivals plus 22,672 births or hatches minus 20,151 deaths left 3,761 living individuals. Each world passed the ledger, parent references, chronology, live census, placement and regeneration checks.
- **10 instrumented replays** reproduced the production lifecycle CSV byte for byte through the tested interval. Seeds `0` and `42` ran the full two hours again. The other eight stopped on the first whole second with no humans left. The checks covered all human births and deaths, including parent sex, adult status, newborn skills, valid trait combinations, bounded scores and stable lifetime characteristics. Vital signs and finite positions were sampled once a second and at births.
- **Regression tests** passed for human behavior, 131,072 trait samples, human and animal world integration, HUD inspection and positioning, and ore generation and extraction. The HUD test exercised 36 icons and 18 placements. Reduced motion skipped the spawn-effect count. The 600-second behavior benchmark also completed.
- **Speed and reset** passed on seed `0`. After 350 simulated seconds, pause held the world still and 30 more seconds at 1×, 2× and 4× produced the same census, positions, health and action snapshots across two litters. The first probe included animal render IDs, which intentionally change on regeneration. The corrected comparison used species and active data, excluding transient IDs and unused array capacity.

## Population outcomes

Each long run started with four human founders on a 256 × 256 map. Every row covers 7,200 seconds. Depth counts generations from founders at zero. Choice counts litters with at least two feasible pairs in the same village at the actual decision time. Extinction times are rounded to the nearest simulation second.

| Seed | Births | Litters | Choice | Peak humans | End | Depth | Extinction (s) | Species left / introduced |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `kinfield` | 0 | 0 | 0 | 4 | 0 | 0 | 2484 | 16 / 18 |
| `animals-small` | 4 | 3 | 2 | 8 | 0 | 1 | 4428 | 16 / 18 |
| `animals-mainland` | 7 | 4 | 1 | 11 | 0 | 2 | 5263 | 14 / 16 |
| `0` | 37 | 22 | 1 | 33 | 2 | 4 | Survived | 17 / 18 |
| `42` | 11 | 6 | 0 | 15 | 0 | 3 | 5421 | 15 / 18 |
| `171` | 0 | 0 | 0 | 4 | 0 | 0 | 2484 | 15 / 18 |
| `delta` | 6 | 4 | 0 | 10 | 0 | 2 | 4488 | 13 / 15 |
| `harvest` | 23 | 14 | 3 | 27 | 0 | 2 | 5645 | 15 / 18 |
| `winter` | 2 | 1 | 0 | 6 | 0 | 1 | 3924 | 15 / 16 |
| `orchard` | 0 | 0 | 0 | 4 | 0 | 0 | 2484 | 16 / 18 |

Together the ten worlds produced **90 children in 54 litters**. Three worlds had no births and two reached at least three descendant generations. Of 128 human deaths, 127 came from old age and one from deprivation. On `0`, the last child arrived at 4,459 seconds, leaving roughly 46 minutes without a birth. The two survivors were both past the 60-year adult cutoff. The sample describes these seeds only.

The additional 1,800-second size checks ended with 6 humans and 18 of 18 species on `animals-small` at 128 × 128, and 14 humans and 15 of 16 species on `animals-mainland` at 512 × 512. These shorter checks establish map-size coverage and say little about long-term survival.

## What would bias the GA comparison

### 1. Reused random streams create apparent inheritance

In **all seven worlds with births**, the first newborn matched founder 2 on all 12 attributes and the entire 36-trait mask. In four cases that founder was not a parent. On `42`, mother 103 and father 106 produced child 218 with founder 104's exact profile. In every world the first two manual placements matched founders 1 and 3 respectively. Sex can differ.

`WorldHumans.cs` initializes the placement generator, environment and founder generator from the same seed. `HumanEnvironment.cs` forwards it to `HumanFamilies.cs`. Founders consume one draw each. Placements alternate characteristic and sex draws. A litter uses one size draw, then alternating characteristic and sex draws. A separate 10,000-seed draw-order check reproduced all three matches and the founder 4 match for all 4,940 first litters with multiple children.

**Before comparing inheritance**, freeze this trace as the legacy behavior. Give placement and newborn characteristics separate versioned random streams in the experimental control. Keep the sequence for litter size, sex and behavior stable where possible. Re-run the baseline and test that placement draws cannot shift the newborn random stream. Keep initial populations identical across experiment arms. A changed control must be labeled separately from the current replay-compatible version.

### 2. Weighted selection rarely has a choice

Only **7 of 54 litters (13.0%)** had multiple eligible pairs. The other 47 give every selector the same parents. The eligible-pair count comes from a dry run of the existing birth checks immediately before the litter draw. It checked that the first candidate matched the production parents. Inheritance can still operate with one pair. Fitness weighting cannot affect that choice.

Separate probes recorded the furthest rule reached per village check, with matching lifecycle traces.

- On `171`, all 314 village checks stopped at housing. No completed beds were available.
- On `kinfield`, a village reached 32 beds. Of 802 village checks, 103 stopped at housing, 365 lacked a ready mother and 334 lacked a ready male partner after finding a ready mother.
- On `42`, 719 of 1,484 village checks through 4,500 seconds reached ready opposite-sex candidates but none passed ancestry compatibility. Only six checks produced litters, each with one choice. The current ancestry rule allows some related pairs. Across the ten long runs, 18 litters had intersecting ancestries.

**Before interpreting fitness effects**, keep the ten natural worlds, including all extinctions, and add separate settled fixtures with several unrelated households, adequate homes and repeated competing pairs. Use `harvest` to cover several real choices, `0` for lineage depth, `42` for single-pair births and `kinfield` for no births. Compare uniform and weighted selection with the same inheritance operators. Report results by seed and the number of real choices in each arm.

### 3. One spare bed admits a full litter

The family check requires at least one free bed and three free birth tiles. It then draws one to three children. **7 of 54 litters** exceeded the beds available at that instant. Village growth can add more beds later. The observation concerns capacity at birth.

In 3,000 controlled family trials across 1,000 seeds, blocked sites prevented births. Opening the sites produced identical offspring for a single feasible pair, four feasible pairs in the original ordering and a replay. The distribution per 1,000 was 499 singles, 401 twins and 100 triplets. With one spare bed, 501 litters exceeded capacity. Cooldowns, distinct birth tiles and zero initial skills passed. Decide whether this temporary overflow is intentional and apply the same rule in both modes.

## Performance baseline

Three sequential runs produced the same final-state fingerprint at each load. A fourth run with sprite synchronization enabled reproduced both fingerprints and passed sprite counts, positions, facing and animation checks.

| Humans | Median mean tick | Median p95 | p95 range | Managed allocations per run | State fingerprint |
|---:|---:|---:|---:|---:|---|
| 300 | 0.665 ms | 2.437 ms | 2.303–2.487 ms | 39.59–39.63 MiB | `b4b6227fce677c8f` |
| 600 | 1.608 ms | 3.658 ms | 2.342–3.847 ms | 43.53–47.51 MiB | `709643ac0ea56a35` |

The 600-human run with sprite updates measured a separate 1.329 ms p95 for human snapshot and synchronization. The earlier stress report recorded 8.01 MiB for 600 humans. Current allocations warrant profiling before adding fitness history. The versions and workloads differ, so this comparison cannot identify the source of the increase. Use matched repeated runs for the proposed performance thresholds.

These timings measure the human update only, with wildlife advanced outside the timed section. The stress test uses 180 warm-up ticks and 1,200 measured ticks per population on a 128 × 128 map. It covers startup density, with limited village development. A settled population benchmark is still needed for the cost of enumerating eligible parents. No GPU frame rate, long-running memory guarantee, GA overhead or GA effectiveness is established by these tests.

## Reproduction

```sh
dotnet build
godot_console --headless res://tests/EcosystemCheck.tscn -- seed=0 size=256 seconds=7200 hz=60 csv=baseline.csv
godot_console --headless res://tests/HumanStressCheck.tscn
godot_console --headless res://tests/HumanStressCheck.tscn -- --render
```

The companion evidence archive contains world ledgers, SHA-256 fingerprints, human profiles, placement probes, litter records, population samples, test logs and reproduction scripts. The diagnostics ran in isolated copies. The GA selector remains a preview.

