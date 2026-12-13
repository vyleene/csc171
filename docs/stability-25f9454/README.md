# Kinfield stability check · 13 December 2026

**Both modes reproduced exactly. Neither reached the project's reproductive viability threshold.** The ten seed pairs support an exploratory paper on population outcomes and failure cases. They provide no evidence of a higher viability rate with GA. Keep the current settings provisional. The reserved validation set and four-hour endurance tests remain unrun for this revision.

## Two-hour development results

Each mode ran the same ten 256×256 worlds for 7,200 simulated seconds. All starting profiles, founder locations, placement probes and builds matched across each pair. All worlds, including extinctions, contribute to the [per-seed results](development.csv).

| [Predefined check](../simulation-stabilization-plan.md) | Non-GA | GA | Outcome for both |
| --- | ---: | ---: | --- |
| At least 8 viable worlds | 7/10 | 7/10 | **Fail** |
| Maximum lineage depth ≥6, founders at zero | 9 | 9 | Pass |
| Multiple feasible pairs in ≥40% of litters | 577/1,034 (55.8%) | 430/914 (47.0%) | Pass |
| Litters exceeding completed beds | 0 | 0 | Pass |
| Exact ordered lifecycle and profile replays | 10/10 | 10/10 | Pass |

Viability requires a feasible pair during the last 756 seconds and a compatible adult pair in the same village at the end. Every observed feasible decision resulted in a verified litter. A pair need not be ready on the final tick. The median maximum lineage depth was 8 in each mode.

### Where reproduction stopped

Six seeds remained viable in both modes. Two failed in both. The two remaining seeds changed in opposite directions.

| Seed | Non-GA | GA |
| --- | --- | --- |
| `delta` | Extinct at 5,265 s | Extinct at 4,401 s |
| `winter` | Extinct at 6,017 s | Extinct at 6,293 s |
| `animals-small` | 5 alive, no recent births or compatible pair | 51 alive, viable |
| `0` | 80 alive, viable | 11 alive, two recent births but no compatible pair |

Every human death in the four extinct runs was recorded as old age. On `delta`, after founders reached elder age at 1,404 s, Non-GA had compatible adults at 475 of 1,284 distinct decision times with living residents. They were always in separate settlements. GA had no compatible adults at any of 997 such times. Neither run recorded an invitation or move. Inspect the separation and partner availability on these seeds before changing selection weights. These observations do not establish the cause of extinction.

### Interpreting the comparison

| Measure over all ten seeds | Non-GA | GA |
| --- | ---: | ---: |
| Children born | 1,391 | 1,222 |
| People alive at two hours | 817 | 710 |
| Deprivation deaths | 5 | 4 |
| Severe hunger, pooled person-seconds | 18,306 / 3,293,896 (0.556%) | 15,445 / 2,903,596 (0.532%) |
| Severe hunger, first → last half hour | 0.341% → 0.659% | 0.331% → 0.603% |

Use the seed pair as the unit of analysis. GA ended with a smaller population in six pairs, a larger population in two and a tie in the two shared extinctions. The median paired difference was −10.5 people (GA minus Non-GA). The number of founder lines with living descendants matched in every pair. This count alone cannot measure trait diversity. Severe hunger means hunger ≥0.95, sampled once per simulated second per living person. It rose in every successive half hour in both modes.

The GA probability check reproduced every selected pair. On 64 of 430 multiple-choice decisions, applying a uniform draw to the same candidates with the same random value would have selected different parents (`changedVsUniform` in the CSV). This measures immediate selection differences only. The two gameplay modes change both parent choice and inheritance. To attribute effects to fitness weighting, use the [intermediate controls](../ga-implementation-plan.md) before making causal claims. Development seeds were used in earlier tuning. Keep held-out validation separate and freeze the candidate before running it.

## Software and performance checks

The build, five reporting tests and full regression suite passed. The existing pause and speed fixture uses historical Non-GA rules. The matched gameplay runs here used fixed simulation steps. The stress fixture also uses Non-GA and cannot estimate GA overhead.

| Humans | Median p95 update time | Plan reference | Median allocation per 1,200 ticks |
| --- | ---: | ---: | ---: |
| 300 | 5.076 ms | 3.72 ms (+36.5%) | 94.32 MiB |
| 600 | 11.188 ms | 8.50 ms (+31.6%) | 125.64 MiB |
| Settled village, 35 humans | 0.243 ms | — | 17.37 MiB |

State fingerprints matched across [three fresh processes](stress.csv) after 180 warm-up ticks each. Both stress medians exceeded the plan's 5% review threshold. Historical timings are sensitive to machine load. A previous local benchmark (`checks-20261213-141429-742`) measured 3.601 and 11.172 ms, so the 600-human result is close to that local median. Profile the 300-human case and rerun a controlled baseline before making performance claims.

## Reproduction and limits

The candidate was commit `25f94547e8990f66270abe19a1dc3f591eee9e3f` on Windows with Godot 4.7.2 .NET, SDK 10.0.405, runtime 10.0.16, Node 24.22.0 and optimized Debug. The two modes used the same assembly, eight compact founders, Exchange, standard housing, village jobs, all 48 traits and a fixed 60 Hz tick. The seed list, outcomes and SHA-256 lifecycle hashes are in [development.csv](development.csv). Each row represents one natural run plus a replay with family observers disabled. Replays are repeatability checks and add no independent observations.

```powershell
pwsh -File tests/regression.ps1 -Benchmark
pwsh -File tests/stability.ps1 -Set Development -Genetics NonGA -Jobs 5
pwsh -File tests/stability.ps1 -Set Development -Genetics GA -Jobs 5
pwsh -File tests/stability.ps1 -Set Sizes -Genetics NonGA -Jobs 1
pwsh -File tests/stability.ps1 -Set Sizes -Genetics GA -Jobs 1
```

Run `node tests/compare.cjs <NonGA-directory> <GA-directory>` on the two development outputs. The benchmark ran alone. Development runs overlapped across modes and with the map checks, so simulation wall times are unsuitable for a speed comparison. Both 128×128 and 512×512 checks passed at 1,800 seconds in each mode. These four checks are excluded from the two-hour results.

Local raw runs under `.godot/stability/` are listed below. Each trace name uses the width and zero-based index from its manifest. Use `summary.csv` and `thresholds.json` for measured development outcomes. The manifest's run specifications include historical reference values.

| Set | Directory |
| --- | --- |
| Regression and stress | `checks-20261213-225155-161` |
| Non-GA development | `Development-NonGA-8-exchange-compact-standard-20261213-225438-391` |
| GA development | `Development-GA-8-exchange-compact-standard-20261213-225444-529` |
| Non-GA sizes | `Sizes-NonGA-8-exchange-compact-standard-20261213-225605-201` |
| GA sizes | `Sizes-GA-8-exchange-compact-standard-20261213-225751-268` |
