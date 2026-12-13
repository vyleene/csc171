# Simulation stabilization experiments at 3fc6501

These are development results. No configuration has been promoted. The [plan](../simulation-stabilization-plan.md) defines the acceptance criteria. The [runner guide](../../tests/README.md) describes commands and report fields.

## Reference reproduction

The gameplay revision is `3fc6501068c47e7b1505ca00686db0209566eb26` with restored test sources from `5e3bb5f` and added diagnostics. These runs used Windows, Godot 4.7.2 .NET, .NET SDK 10.0.405, runtime 10.0.16 and optimized Debug. Each tick was 1/60 second. Four compact founders used Exchange and completed-bed housing. Wildlife, vegetation and village systems remained active through extinction.

Run `pwsh -File tests/stability.ps1 -Set Reference -Jobs 8`. The ten 256 × 256 development worlds ran for 7,200 seconds each. The small and large integration worlds ran for 1,800 seconds each. The [regenerated rows](reference/summary.csv) match all fields of the [original CSV](../simulation-reference-3fc6501.csv). Both the restored observers and expanded diagnostics produced the same 12 lifecycle digests. Replays without family observers matched ordered events and human starting profiles in all 12 worlds. The second run's raw data is local to `.godot/stability/Reference-4-exchange-compact-20261213-135227-767/`. Each raw file uses map width and zero-based row index.

| Two-hour gate | Reference | Result |
| --- | ---: | --- |
| At least 8 viable worlds | 0/10 | Fail |
| Maximum depth at least 6 | 2 | Fail |
| At least 40% of litters with a choice | 9/67 (13.4%) | Fail |
| No capacity violations | 0 | Pass |
| Exact replays | 10/10 | Pass |

At the [one-hour snapshot](reference/milestones.csv), seven development worlds had no adults. The remaining three had 22 adults between them and no compatible pairs anywhere. After 1,404 seconds, [10,205 of 11,741 decision times](reference/opportunities.csv) with living humans had no compatible adult pair. At none of the remaining times were all compatible pairs separated. These observations include elderly-only populations. They motivate testing more unrelated founders before changing travel behavior.

The controlled diagnostics matched the first feasible parents with one and four feasible pairs and rejected blocked birth sites. Housing, kinship, exchange, trait, wildlife and 10,000-seed stream checks passed. The speed check crossed the first human litter in the small world at 1×, 2× and 4× with identical event sequences and verified that pause consumed no simulation time.

## Eight compact founders

Run `pwsh -File tests/stability.ps1 -Set Development -Founders 8 -Jobs 10`. The [paired comparison](compact-8/changes.csv) confirmed identical profiles and locations for the first four founders on every seed. The policy, map, duration and housing rules remained fixed. Raw traces are in `.godot/stability/Development-8-exchange-compact-20261213-135537-909/`.

All five [two-hour development gates](compact-8/thresholds.json) passed. Eight worlds remained viable, the maximum depth was 9 and 704 of 1,292 litters (54.5%) offered multiple feasible pairs. There were no over-capacity births or replay discrepancies. Seven worlds reached depth 8, one reached 9, and the other two reached 4 and 2. Seed `0` ended with two elders and `winter` went extinct. No world had a ready pair at the exact final tick, which is distinct from having a feasible pair during the final childhood and a compatible pair at the end.

[Half-hour totals](compact-8/intervals.csv) show why development success alone is insufficient. The ten worlds started with 80 people in total. Severe hunger means hunger at or above 0.95 sampled once per simulated second.

| Elapsed minutes | Living | Births in interval | Deaths in interval | Severe hunger share |
| ---: | ---: | ---: | ---: | ---: |
| 30 | 273 | 193 | 0 | 0.12% |
| 60 | 499 | 318 | 92 | 0.31% |
| 90 | 815 | 560 | 244 | 0.90% |
| 120 | 1,194 | 754 | 375 | 1.74% |

There were 18 deprivation deaths, including nine on seed `42`. The [per-seed results](compact-8/summary.csv) show substantial variation. No invitations or moves occurred. Of the two failed seeds, neither had a post-founder check where compatible partners were available only in separate locations. These data do not support prioritizing travel changes for those failures.

## Twelve compact founders

Run `pwsh -File tests/stability.ps1 -Set Development -Founders 12 -Jobs 10`. [All ten worlds passed viability](compact-12/summary.csv), with eight at depth 8 and two at depth 7. The first four profiles and positions matched the reference on each seed. Multiple feasible pairs were available for 1,474 of 2,182 litters (67.6%). All replays matched and all births stayed within capacity. [Changes](compact-12/changes.csv) are relative to four founders. Raw traces are in `.godot/stability/Development-12-exchange-compact-20261213-141751-273/`.

The larger starting group left 2,036 survivors in total, with 43 deaths from deprivation including 20 on seed `0`. Severe hunger rose from 0.30% of person-seconds in the first half hour to 2.32% in the last. The higher viability warrants further tests of food security.

## Reject the unconditional expansion reserve

Run `pwsh -File tests/stability.ps1 -Set Development -Founders 8 -Reserve Always -Jobs 4`. The experimental policy applies the existing discretionary food requirement when completed beds exactly equal residents. If residents already outnumber beds, they can still build. The [comparison](reserve-8/changes.csv) holds the eight founders, their positions and Exchange policy fixed. The original switch was named `-Reserve` before adding a third policy. Raw traces are in `.godot/stability/Development-8-exchange-compact-reserve-20261213-150453-490/`.

[No world remained viable](reserve-8/summary.csv). Deaths from deprivation fell to zero but the maximum depth was 5, only 53 of 142 litters offered a choice, and no births occurred during the final half hour. Eight worlds went extinct. The two others had no compatible pair. The next experiment defers the reserve until residents reach the shared store's food capacity.
