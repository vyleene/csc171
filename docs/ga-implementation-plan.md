# Genetic algorithm implementation plan

**Status — proposal, 13 December 2026.** The World Settings selector is a preview. Both choices currently use Non-GA generation. This document proposes a human-only, steady-state genetic algorithm (GA) with direct inheritance of attributes and named traits. All rates and weights below are starting values for testing.

## Objective

Can inherited characteristics become more or less common under different conditions while Kinfield's existing family and survival rules remain in force?

Keep Non-GA as the default and experimental control. In GA mode, choose among eligible parent pairs using measured outcomes, then create each newborn through crossover and mutation. Adults keep their original characteristics for life. Births add individuals and ordinary deaths remove them from the living population. Overlapping generations continue without a global replacement cycle.

| Decision | Non-GA | GA |
| --- | --- | --- |
| Founders and manual placements | Existing seeded rolls | Identical seeded rolls |
| Eligible parents | First feasible pair in existing order | Weighted draw among feasible pairs in that village |
| Newborn attributes and named traits | Fresh seeded rolls | Inherited genome with mutation |
| Skills, relationships, inventory and memories | Fresh state | Fresh state |
| Behavior, needs, housing and wildlife | Existing rules | Same rules |

Keep Utility AI, action execution and all existing trait effects shared. Exclude animal genetics, mid-world mode changes and learned skill inheritance from this release.

## 1. Establish the control and world configuration

1. Capture baseline fingerprints before refactoring. Record founder and placement characteristics, parent IDs, litter sizes, newborn characteristics, birth times and final population for fixed seeds, sizes and tick rates. Include a fixture that produces several births.
2. Add an immutable per-world `HumanEvolutionSettings` with mode, algorithm version and operator parameters. Pass it from [WorldChunks](../world/chunks/WorldChunks.cs) through [WorldHumans](../world/entities/WorldHumans.cs) to [HumanEnvironment](../agents/humans/HumanEnvironment.cs). Preserve the existing two-argument `Generate(seed, size)` entry point as Non-GA. Use a distinctly named entry point for explicit mode selection so Godot callers need no overload resolution.
3. Keep [HumanFamilies](../agents/humans/HumanFamilies.cs) on its current first-feasible path in Non-GA. Preserve iteration order, random calls and early exits. Allocate no GA candidate lists or fitness histories in this path.

**Exit check** — Legacy calls and explicit Non-GA reproduce the baseline. Regenerating a world resets all evolution state. No UI wiring in this phase.

## 2. Define the genome and reproduction operators

Add a small immutable `HumanGenome` value in `agents/humans/` containing [HumanAttributes](../agents/humans/HumanAttributes.cs) and the existing [HumanTrait flags](../agents/humans/HumanTraits.cs). Reuse these values in [HumanAgent](../agents/humans/HumanAgent.cs). Avoid maintaining a second mutable copy.

| Component | Representation | Uniform crossover | Mutation after crossover |
| --- | --- | --- | --- |
| 12 attributes | Existing bytes, 0–100 | Independently choose either parent's value with equal probability | 5% per value. Choose a random sign and integer magnitude 1–10, then clamp to 0–100. |
| 16 unpaired traits | Present or absent | Copy one parent's state per trait | 1% per locus to resample using the existing rarity and attribute affinity. |
| 10 opposite pairs | One state per pair, either member or neither | Copy one parent's entire pair state | 1% per pair to resample both compatible alternatives in seeded random order, stopping at the first success. |

The current 36 flags form **26 independently inherited trait loci**. Derive the grouping from `HumanTraits.Catalog` and `Opposite` in stable numeric flag order. Validate unique single-bit IDs and symmetric opposite links at startup. Keep the existing unsigned 64-bit mask and the absence of a four-trait limit. Never mutate unused bits.

Use the child's post-mutation attributes when calling `Definition.Chance` for a resampled trait. A resample may keep the current value. Track attempted mutations separately from actual changes. This rarity-aware rule limits the tendency of uniform bit flips to make rare traits common. Measure its effect on trait loss in long runs.

**Example** — If one parent has Big Guy and the other has Tiny, a child inherits exactly one of those states before mutation. If only one parent has Lightning Fast and the other has neither speed trait, the child has a 50% chance of inheriting Lightning Fast before mutation. These two draws are independent. Do not reroll every named trait after crossover.

Implement the operators as pure C# functions in a proposed `HumanGenetics.cs`. Take two parent genomes, settings and a child seed. Return a validated genome. Use separate reproducible random streams for selection, crossover and mutation, derived from the world or child seed and fixed versioned salts. Avoid wall-clock seeds, process-dependent hashes and the agent's decision RNG. Consume the existing litter, child seed and sex draws in their original order. Give siblings independent draws.

**Exit check** — With mutation disabled, every locus matches a parent. Identical parents reproduce their genome exactly. Forced mutation tests exercise bounds, absence, incompatible alternatives and high bits above 31. Repeated seed inputs produce identical results.

## 3. Measure fitness from observed outcomes

Add GA-only counters per human in a proposed `HumanFitness.cs`. Begin measurement at adulthood or adult placement. Use simulation seconds. Update health and exposure once per simulated interval in `HumanAgent.Advance`. Count completed and failed actions once in [HumanAgent.Actions](../agents/humans/HumanAgent.Actions.cs) after final status resolution. Ignore cancellations, especially interruptions caused by threats. Never award fitness directly for owning a trait.

| Term | Initial weight | Measurement in the range 0–1 |
| --- | ---: | --- |
| Survival | 0.30 | Adult seconds alive divided by 360, capped at 1. This rewards experience for at most ten simulation years. |
| Health | 0.25 | Time-weighted mean HP fraction, using each individual's own maximum HP. |
| Resource acquisition | 0.20 | Success rate for food, wood and stone gathering, chopping, hunting and harvesting crops or livestock. |
| Production | 0.15 | Success rate for crafting, construction, tilling, planting, watering, weeding, taming and feeding livestock. |
| Cooperation | 0.10 | Success rate for food offers and stockpile deposits. Count the donor or depositor only. |

Use `(successes + 1) / (successes + failures + 2)` for each action rate. This gives an unobserved category a neutral 0.5. Use current health fraction before the first measured interval. Compute the weighted sum only when selecting parents. Retain cumulative counters because the short action history in [HumanMemory](../agents/humans/HumanMemory.cs) rolls over.

Check for bias toward older adults, low-risk work and frequent access to resources. Successful actions measure reliability, not total village contribution. Compare against uniform selection before tuning weights. Keep parameter changes versioned and fixed within a run.

## 4. Select a pair and commit the birth

Work inside the existing three-second family check. Retain home assignment, visits, village cooldowns, bed checks and the existing limit of one successful litter per village per check.

1. Extract a read-only feasibility check from `TryBirth`. Reuse `Ready`, `Compatible`, `Bonded`, proximity, dependent limits, completed home priority and the current requirement for three free birth tiles. Preserve the existing ancestry logic exactly. Never reserve a home, change a cooldown or consume a litter roll during evaluation.
2. In GA mode, enumerate each feasible mother–partner pair once in stable human ID order. Choose the same preferred home and tile order the existing rules would use. Multiple homes must not give a pair extra entries.
3. Assign each pair weight `0.05 + (fitnessA + fitnessB) / 2`. Select by a cumulative weighted draw over the village total. The floor keeps every feasible pair eligible. Skip the draw for a single pair. With no pairs, leave state unchanged and retry on the next normal check.
4. Commit only the chosen pair. Keep the current litter distribution of 50% single, 40% twins and 10% triplets. For each child, compute the genome before constructing the agent. Pass the existing `attributes`, `traits` and `parents` arguments, including an explicit `HumanTrait.None` for an empty inherited set. Derived HP, speed, inventory capacity and other effects must initialize from those values.
5. Assign village, home and cooldowns and record births using the existing flow. Keep [skills](../agents/humans/HumanSkills.cs) at zero. Founders and manually placed adults continue through the original generators. Treat missing parents in a GA family birth as an invariant failure in tests.

Cache each eligible adult's fitness within a check. Reuse candidate buffers and avoid repeated path searches for the same home when safe. Profile dense villages because GA evaluates more pairs than the first-match control.

**Exit check** — No invalid pair can reproduce. A lone feasible pair still reproduces. Synthetic pairs with weights 1 and 3 should receive approximately 25% and 75% of draws over 10,000 fixed trials. Selection must not alter litter probabilities.

## 5. Connect World Settings after the backend passes

This is a future integration step. Keep the current preview intact until both paths pass the checks above.

- Read the existing Non-GA / GA button group in [world_settings.gd](../ui/world_settings.gd) at submission. Forward the mode through [world_setup.gd](../ui/world_setup.gd) and [main.gd](../ui/main.gd). Capture the value before starting the generation thread. Pass the same mode on the synchronous fallback.
- Default to Non-GA on a fresh setup. Remove the preview hint in [world_settings.tscn](../ui/world_settings.tscn) only when the setting actually controls generation. Explain that GA affects future births.
- Display the active mode and lineage depth in the existing human inspector. Use depth 0 for founders and placements, then `1 + max(parent depths)` for births. Depth describes ancestry in an overlapping population. Compare populations at equal elapsed times as well.

## 6. Validate evolution and performance

Keep the existing [population ledger](../world/entities/PopulationLedger.cs) CSV compatible. Add an opt-in companion export keyed by run ID and world-local population ID. Include seed, size, tick rate, mode, operator version, parameters, origin, birth time, parent IDs, lineage depth, attributes, trait mask as hexadecimal text, parental fitness and mutation counts. Record feasible pair count and chosen pair probability per litter. Write on events or at export time, outside timed simulation loops.

| Check | Proposed coverage | Pass condition |
| --- | --- | --- |
| Operator tests | New `tests/HumanGeneticsCheck.tscn` and C# companion | Deterministic crossover, bounded mutation, valid flags, no cap, zero inherited skills. |
| Family integration | [HumanSimulationCheck](../tests/HumanSimulationCheck.cs) | Existing restrictions, sibling independence, zero/one/many pairs, no side effects from rejected pairs. |
| World and UI | [HumanWorldCheck](../tests/HumanWorldCheck.cs) plus setup smoke test | Both modes load, founder parity, inherited effects visible, replay matches, no state leaks on regeneration. |
| Population | Extend [EcosystemCheck](../tests/EcosystemCheck.cs) with mode and export options | Parent links resolve, births and deaths reconcile, identical settings reproduce the event trace. |
| Performance | [HumanStressCheck](../tests/HumanStressCheck.cs) at 300 and 600 humans plus a settled, birth-heavy fixture | Compare mean, p95, allocations and family-check time. Investigate over 5% Non-GA regression or over 15% GA p95 overhead against matched runs. |

Run three matched experiments on each of at least ten fixed seeds. Start with 256×256, 60 Hz and 7,200 simulated seconds for every run.

1. **Non-GA** — current production behavior.
2. **Inheritance with uniform selection** — same GA birth operators and candidate enumeration, equal pair weights. Expose this only in the test harness.
3. **Full GA** — weighted selection, crossover and mutation.

Record births, surviving population, extinction time, fraction of litters with multiple feasible pairs, trait frequencies, attribute means and variance, and parent–offspring similarity. Separate newborns from living adults and manual placements. Report paired differences by seed, including extinctions. If few births reach later generations or most litters have one feasible pair, report limited selection opportunity and extend the experiment before drawing conclusions.

Compare the two inheritance arms to isolate fitness weighting. Compare full GA with Non-GA for the overall gameplay effect. A frequency change alone can reflect chance, founder composition or mortality. Do not require any particular trait to become more common for the implementation to pass.

## Delivery order

Land the baseline and mode plumbing first, then the genome operators, fitness collection and birth integration. Add the headless comparisons before enabling the selector. Finish with UI integration, documentation and published benchmark settings. Keep Non-GA usable throughout so a regression can be isolated by switching modes on the next world.
