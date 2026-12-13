# Human genetic algorithm implementation plan

## Scope

The first version evolves human characteristics through ordinary village births. Generations overlap. Adults keep their existing profiles and Utility AI continues to choose their actions. The objective is to test whether favoring parents who are meeting their needs changes survival, hunger and diversity over generations.

**World Settings → Trait system** offers **Non-GA** by default and **GA** as an opt-in. The choice applies to the new world for its lifetime. Start a new world with the same seed and size to compare modes. Both use eight founders, the same starting profiles, village jobs, map, wildlife and housing rules. Humans placed by the player receive fresh profiles in either mode.

## Implementation

1. **World creation.** The settings form sends the selected mode with seed and size through `world_setup.gd` and `main.gd`. The worker and synchronous fallback share one callable. `WorldChunks` passes the mode to the new human environment. The two-argument `Generate` entry point still creates a Non-GA world.
2. **Parent eligibility.** [HumanFamilies](../agents/humans/HumanFamilies.cs) applies the existing village capacity, cooldown, age, needs, threat, ancestry, bond, proximity, dependent, home and birth-tile checks. Each feasible pair appears once regardless of available homes. A village can produce at most one litter per check. No candidates means no draw. One candidate needs no selection draw.
3. **Selection.** Non-GA stops at the first feasible pair. GA considers every feasible pair in that village. Each adult scores `1 + (health_fraction + (1 − hunger) + (1 − fatigue)) / 3`. Average the two scores to get pair fitness `f`. Give the pair weight `1 + 3 / (1 + exp(20 × (1.8 − f)))` and divide by the sum of weights to get its probability. Equal scores get equal chances. The ratio between any two weights stays below four. Fitness measures current condition and can reflect recent food access or workload.
4. **Crossover and mutation.** [HumanGenetics](../agents/humans/HumanGenetics.cs) draws each of twelve attributes independently from either parent with equal probability. Each has a 5% chance of a signed adjustment of 1–10 points, clamped to 0–100. For named traits, choose either parent's state independently for each trait or opposing pair. Absence is a valid state. Each choice has a 2% chance of taking its state from a fresh trait roll using the child's attributes. This preserves rarity and exclusions. A mutation may leave the value unchanged.
5. **Birth.** Each sibling gets a distinct draw from the existing birth profile stream. Attribute and trait operators use separate seed offsets. Pair selection uses its own world-seeded stream. Litter size, sex, behavior and manual placement retain their original streams. Skills, memories, inventory and job assignment start under the ordinary newborn rules.

## Tuning parent selection

The original rule used pair fitness directly as its weight. The headless `LinearGA` mode preserves that rule. Both versions use the same eligibility checks, crossover, mutation and random streams. The tuning set uses the ten development seeds for 1,800 simulated seconds each on 256 × 256 maps with eight founders and village jobs.

Of 120 original litters, 34 offered a choice. Their 108 candidate scores ranged from 1.696 to 1.901 with a median of 1.804. The original weights picked the same parents as uniform sampling on every recorded draw. A trial weight of `1 + 3 × (f − 1)^6` also left every draw unchanged.

The sigmoid centers the strongest response near the observed median. For two pairs scoring 1.75 and 1.85, the fitter pair's probability rises from 51.4% to 63.9%. On the original candidate lists, the mean expected fitness gain over uniform selection rose from 0.00054 to 0.00502. The mean effective share of candidate pairs fell from 99.97% to 97.54%. This measures how concentrated the probabilities are. Actual founder representation must be measured separately.

Three recorded draws would change, all on seed `0`. These are comparisons with the original candidates held fixed. Once the first parents change, later candidates can differ.

Run `pwsh -File tests/ga.ps1 -Set Tuning` to simulate both rules. All 20 worlds replayed exactly with zero bed overflows. Nine seeds produced identical event histories across rules. On seed `0`, the first changed pairing occurred at 1,079 simulated seconds. The final population rose from 24 to 26 and founder lines represented at depth two rose from five to six. Litters with a choice fell from five to three.

| Ten worlds combined | LinearGA | GA |
| --- | ---: | ---: |
| Births | 184 | 186 |
| Final population | 263 | 265 |
| Litters with multiple pairs | 34 / 120 | 32 / 121 |
| Deprivation deaths | 1 | 1 |
| Severe hunger samples | 1,123 / 303,726 | 1,123 / 304,709 |

These short development runs show stronger selection with fewer subsequent choices on one seed. They cannot establish a long-term survival benefit.

## Verification

Run `pwsh -File tests/regression.ps1` for the full settings path and controlled cases. Check both buttons, a fresh default, weighted choice between eligible parents, mutation bounds, opposing traits, independent sibling rolls, blocked births, learned state and the existing family and housing checks. The headless runner records actual parents and verifies that each selected pair was eligible. Replay without observers must reproduce both the event ledger and human profiles.

The initial smoke test used the original linear weights, seed `42`, a 256 × 256 map, eight founders, village jobs and 1,800 simulated seconds at 60 Hz. All four modes replayed exactly. Non-GA also matched the pre-change ledger, profiles, family checks and hunger counts. All modes reached depth two with zero deaths.

| Mode | Parent choice | Children | Final population | Litters with multiple choices | Severe hunger samples |
| --- | --- | --- | ---: | ---: | ---: |
| A · `NonGA` | First eligible | Independent | 35 | 5 of 17 | 15 / 38,837 |
| B · `RandomSelection` | Uniform | Independent | 34 | 4 of 16 | 24 / 37,757 |
| C · `Inheritance` | Uniform | Inherited | 34 | 9 of 19 | 23 / 36,739 |
| D · `GA` | Fitness weighted | Inherited | 34 | 9 of 19 | 23 / 36,739 |

Severe hunger counts living human samples with hunger at or above 0.95, sampled each simulated second. C and D produced the same event ledger here. This short run verifies wiring and reproducibility. It cannot establish a survival advantage.

## Next experiment

The two intermediate modes are available only in the test runner. Run the four modes in sequence with matched settings. The smoke check uses seed 42 by default.

```powershell
pwsh -File tests/ga.ps1 -Set Smoke
pwsh -File tests/ga.ps1 -Set Development
```

The final GA directory contains [paired results and cohort reports](../tests/README.md#comparing-genetic-modes) and the four input paths. B minus A isolates pair ordering, C minus B measures inheritance and D minus C measures fitness weighting. Compare D against A for the player-visible effect.

Report paired differences in births, surviving population, deprivation deaths, lineage depth, litters with multiple choices and severe hunger share. Retain extinct worlds and single-choice litters. Use the parent IDs, trait masks and attribute scores in the JSON to check founder representation, trait frequency and loss of variation by depth. Report survivor-only statistics separately. Measure runtime on the same machine with the same concurrency.

Check the [stability plan](./simulation-stabilization-plan.md) thresholds for viability, depth, opportunities for choice, housing and replay on the full two-hour sets. Keep the rates fixed for held-out validation. Run size and four-hour endurance checks before considering a default change. Long-run validation remains open.
