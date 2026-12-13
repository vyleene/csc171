# Human genetic algorithm implementation plan

## Scope

The first version evolves human characteristics through ordinary village births. Generations overlap. Adults keep their existing profiles and Utility AI continues to choose their actions. The objective is to test whether favoring parents who are meeting their needs changes survival, hunger and diversity over generations.

**World Settings → Trait system** offers **Non-GA** by default and **GA** as an opt-in. The choice applies to the new world for its lifetime. Start a new world with the same seed and size to compare modes. Both use eight founders, the same starting profiles, village jobs, map, wildlife and housing rules. Humans placed by the player receive fresh profiles in either mode.

## Implementation

1. **World creation.** The settings form sends the selected mode with seed and size through `world_setup.gd` and `main.gd`. The worker and synchronous fallback share one callable. `WorldChunks` passes the mode to the new human environment. The two-argument `Generate` entry point still creates a Non-GA world.
2. **Parent eligibility.** [HumanFamilies](../agents/humans/HumanFamilies.cs) applies the existing village capacity, cooldown, age, needs, threat, ancestry, bond, proximity, dependent, home and birth-tile checks. Each feasible pair appears once regardless of available homes. A village can produce at most one litter per check. No candidates means no draw. One candidate needs no selection draw.
3. **Selection.** Non-GA stops at the first feasible pair. GA considers every feasible pair in that village. For each adult use `1 + (health_fraction + (1 − hunger) + (1 − fatigue)) / 3`. Pair weight is the mean of both fitness scores. Select with probability equal to pair weight divided by total weight. The positive base keeps every eligible pair in contention. Eligibility already excludes severe distress, so the expected preference is modest. A single reading can reflect recent food access or workload.
4. **Crossover and mutation.** [HumanGenetics](../agents/humans/HumanGenetics.cs) draws each of twelve attributes independently from either parent with equal probability. Each has a 5% chance of a signed adjustment of 1–10 points, clamped to 0–100. For named traits, choose either parent's state independently for each trait or opposing pair. Absence is a valid state. Each choice has a 2% chance of taking its state from a fresh trait roll using the child's attributes. This preserves rarity and exclusions. A mutation may leave the value unchanged.
5. **Birth.** Each sibling gets a distinct draw from the existing birth profile stream. Attribute and trait operators use separate seed offsets. Pair selection uses its own world-seeded stream. Litter size, sex, behavior and manual placement retain their original streams. Skills, memories, inventory and job assignment start under the ordinary newborn rules.

## Verification

Run `pwsh -File tests/regression.ps1` for the full settings path and controlled cases. Check both buttons, a fresh default, weighted choice between eligible parents, mutation bounds, opposing traits, independent sibling rolls, blocked births, learned state and the existing family and housing checks. The headless runner records actual parents and verifies that each selected pair was eligible. Replay without observers must reproduce both the event ledger and human profiles.

The initial smoke test used seed `42`, a 256 × 256 map, eight founders, village jobs and 1,800 simulated seconds at 60 Hz. All four modes replayed exactly. Non-GA also matched the pre-change ledger, profiles, family checks and hunger counts. All modes reached depth two with zero deaths.

| Mode | Parent choice | Children | Final population | Litters with multiple choices | Severe hunger samples |
| --- | --- | --- | ---: | ---: | ---: |
| A · `NonGA` | First eligible | Independent | 35 | 5 of 17 | 15 / 38,837 |
| B · `RandomSelection` | Uniform | Independent | 34 | 4 of 16 | 24 / 37,757 |
| C · `Inheritance` | Uniform | Inherited | 34 | 9 of 19 | 23 / 36,739 |
| D · `GA` | Fitness weighted | Inherited | 34 | 9 of 19 | 23 / 36,739 |

Severe hunger counts living human samples with hunger at or above 0.95, sampled each simulated second. C and D produced the same event ledger here. This short run verifies wiring and reproducibility. It cannot establish a survival advantage.

## Next experiment

The two intermediate modes are available only in the test runner. Run the four development sets at the same revision and save the directories printed by each run.

```powershell
foreach ($mode in 'NonGA', 'RandomSelection', 'Inheritance', 'GA') {
    pwsh -File tests/stability.ps1 -Set Development -Genetics $mode
    if ($LASTEXITCODE) { throw "Failed run for $mode" }
}
```

Use `node tests/compare.cjs <control-directory> <candidate-directory>` on successive ten-seed sets. B minus A isolates pair ordering, C minus B measures inheritance and D minus C measures fitness weighting. Compare D against A for the player-visible effect. Preserve each `changes.csv` before reusing a candidate directory.

Report paired differences in births, surviving population, deprivation deaths, lineage depth, litters with multiple choices and severe hunger share. Retain extinct worlds and single-choice litters. Use the parent IDs, trait masks and attribute scores in the JSON to check founder representation, trait frequency and loss of variation by depth. Report survivor-only statistics separately. Measure runtime on the same machine with the same concurrency.

Before tuning, check the [stability plan](./simulation-stabilization-plan.md) thresholds for viability, depth, opportunities for choice, housing and replay. Keep the rates fixed for held-out validation. Run size and four-hour endurance checks before considering a default change. Long-run validation remains open.
