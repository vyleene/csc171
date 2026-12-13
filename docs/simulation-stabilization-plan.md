# Stabilizing Kinfield before genetic algorithms

**Proposed plan · 13 December 2026 · Reference revision `3fc6501`**

Keep GA implementation on hold until ordinary gameplay sustains multiple generations, regularly offers a choice of parents, and produces repeatable results. Preserve today's behavior as a historical reference. Freeze the first configuration that passes the checks below as the non-GA control for future comparisons.

## Starting point

The [per-world results](simulation-reference-3fc6501.csv) cover ten 256 × 256 worlds run for 7,200 seconds each, plus two shorter map-size checks. All 12 matched their full replays for lifecycle events and starting human profiles. The ten long runs started with four unrelated adults and used the current `Exchange` family rules.

| Measure across ten long runs | Observed | Proposed acceptance threshold per ten-seed set |
|---|---:|---:|
| Reproductively viable worlds at two hours | 0/10 | At least 8/10 |
| Deepest lineage, founders at depth zero | 2 | At least 6 |
| Litters with multiple feasible pairs | 9/67 (13.4%) | At least 40% |
| Litters exceeding completed bed capacity | 0 | 0 |
| Exact lifecycle and profile replays | 10/10 | 10/10 |

All ten worlds produced children. Only three produced another child after the founders reached elder age at 1,404 seconds. Of 137 human deaths, 136 came from old age and one from deprivation. Focus first on who can form a family after the founding cohort ages out. Extending lifespans could postpone extinction without restoring reproduction.

Of 11,265 village checks with adult candidates of both sexes, kinship eliminated the last possible pair in 4,439 checks, the dependent limit in 2,339, housing in 1,603 and distance in 1,322. These are repeated observations in rule order. Use them to prioritize experiments. They cannot predict the effect of changing a rule.

## 1. Make the reference reproducible

- [ ] Restore a versioned headless runner under `tests/`. The earlier `EcosystemCheck` and `PopulationDiagnostics` sources are in Git revision `5e3bb5f`. Use the current gameplay code, include Diplomacy in the six starting skills, and update livestock fixtures to use the village's pasture collection. Keep test instrumentation out of normal play.
- [ ] Provide one command for a single seed and one for the full matrix. Have both fail on runtime errors, incomplete runs, failed assertions or replay mismatches. Record the commit, Godot and .NET versions, build options, seed, map size, founder settings, family policy, tick rate and duration. The reference used Godot 4.7.2 .NET, SDK 10.0.405 and optimized Debug on Windows.
- [ ] Run [world generation and simulation](../world/chunks/WorldChunks.cs) at a fixed 1/60 second per tick. Keep wildlife, vegetation and village systems active. Do not add residents, supplies or buildings during natural runs. Continue through extinction. Keep failed and zero-birth worlds in the report.
- [ ] Regenerate each world and repeat with family observers disabled. Compare the complete ordered [event ledger](../world/entities/PopulationLedger.cs) and human starting profiles, including IDs, sex, parents, attributes, traits and skills. Verify that the census matches living agents and that arrivals plus births minus deaths equals survivors for each species.
- [ ] Reproduce all 12 reference rows before tuning. Compare the lifecycle SHA-256 values using UTF-8 without a BOM and CRLF line endings. Investigate differences before accepting a new reference. Preserve the original CSV.

### Fixed test matrix

| Purpose | Seeds | Map | Simulated seconds |
|---|---|---|---:|
| Development | `kinfield`, `animals-small`, `animals-mainland`, `0`, `42`, `171`, `delta`, `harvest`, `winter`, `orchard` | 256 × 256 | 7,200 |
| Reserved validation | `kinfield-validation-01` through `kinfield-validation-10`, inclusive | 256 × 256 | 7,200 |
| Size checks | `animals-small` on small and `animals-mainland` on large | 128 × 128 and 512 × 512 | 1,800 |

Use the same development seeds for every candidate. Reserve validation seeds until the candidate and thresholds are frozen. Report each set separately. If validation results guide another change, retain those results and reserve a fresh, numbered set before tuning again. Size checks test integration only.

## 2. Locate the loss of reproductive opportunities

- [ ] Observe [family checks](../agents/humans/HumanFamilies.cs) immediately before each birth decision. Enumerate eligible pairs without consuming randomness or reserving tiles. Verify that the first feasible pair matches the parents selected by the current code.
- [ ] At 1,404, 3,600 and 7,200 seconds, count living children, adults and elders, founder lines with living descendants, compatible adult pairs anywhere, pairs in the same village and pairs ready to reproduce. Track each adult's time to first compatible encounter, second greeting, home and first child.
- [ ] Record the first rule that eliminates all candidates. Separate no compatible partner anywhere from partners in different settlements, unmet needs, cooldowns, lack of beds, dependent care, distance and blocked birth sites. Track invitations, arrivals, moves and new pairs following a move. Count each distinct pair as well as repeated checks.
- [ ] Add controlled tests with unrelated households, a related-only village, separated compatible adults, blocked routes, scarce beds and dependents. Include cases with zero, one and several feasible pairs. Keep these results separate from natural survival rates.

**Decision.** If no compatible adults remain anywhere, start with founder diversity. If eligible adults are separated, test travel and settlement access. If they live together, use the recorded failure stage to choose the next experiment.

## 3. Test one change at a time

Compare each candidate against the last accepted configuration on identical seeds. Keep the four-founder default available throughout. Record per-seed gains and losses before combining changes.

| Order | Experiment | Evidence to evaluate |
|---|---|---|
| 1 | Compare 4, 8 and 12 compact founders with the same exchange policy. Preserve the first four profiles and locations. | Founder lines that become parents, descendants who reproduce, compatible pairs at midpoint and late births |
| 2 | At a fixed founder count, compare compact and separated, mutually reachable groups using the same profiles. The existing grouped mode requires 12 founders and a compatible test configuration. Hold family policy fixed across both layouts. | Local and distant pairs, independent settlements, mergers and survival after founders age out |
| 3 | In [village exchange](../agents/humans/HumanExchange.cs), compare stockpile meetings with a reachable meeting site near the host. Keep invitation cadence, visit duration and work interruption rules fixed. Test timing separately. | Invitations that lead to arrivals, completed moves and newly feasible pairs |
| 4 | Where local pairs stall, test earlier housing planning or better coordination of leisure visits separately. Track completed beds, construction delays, care duties and available food. | Extra feasible pairs and successful births without shortages, abandoned children or capacity violations |

Earlier trials at `5e3bb5f` reached only four viable worlds out of ten with twelve founders and coordinated visits. Treat that result as a hypothesis to revisit after the village changes. A larger founding population alone cannot establish success.

Keep close-relative exclusions, adult age limits, care requirements, hunger and fatigue rules, and birth capacity intact. Reject any candidate with broken invariants. Prefer the smallest change that improves viability and parent choice without hiding declines in lineage diversity, food security or performance. If progress stalls, revisit the failure data before changing another rule.

## 4. Validate the candidate

Apply the opening thresholds independently to development and validation. Use these definitions consistently.

- **Viable world.** At least one feasible pair appeared during the final 756 seconds, one childhood, and at least one compatible living adult pair remains in the same village at the end. Report recent births and currently ready pairs separately.
- **Depth.** A child has one plus the greater parental depth. Report every world's maximum and the distribution across worlds so a single deep lineage is visible.
- **Parent choice.** Divide successful litters with two or more feasible pairs in that village at decision time by all successful litters. Twins and triplets count as one decision. Report numerator and denominator per seed. A set with no litters fails.

Before acceptance, also complete these checks.

- [ ] Verify unique IDs, chronological events, living adult parents at birth, valid ancestry, compatible traits, bounded attributes and vitals, finite positions, zero starting skills and completed bed capacity. Confirm that placements and blocked births cannot shift newborn characteristic draws. Retain the 10,000-seed stream test.
- [ ] Repeat pause and 1×, 2× and 4× checks across a birth with equal simulated time. Run both size checks and the family, housing, trait and wildlife regressions.
- [ ] Compare three sequential fresh runs at 300 and 600 humans against a same-machine reference. Use 180 warm-up ticks and 1,200 measured ticks. Record median p95 human update time, allocations and state fingerprints. Reference p95 values were 3.72 and 8.50 ms respectively. Investigate repeatable regressions above 5% before acceptance.
- [ ] Run a settled village benchmark and extend the development worlds to four hours. Check for delayed collapse, runaway growth, increasing hunger, rising family-check costs and retained dead-agent memory. Compare population, births and deaths by half-hour. Document and resolve any sustained deterioration before sign-off.

## 5. Freeze the non-GA control

- [ ] Publish a versioned results directory under `docs/` with the exact revision, configuration, commands, seed lists, raw trace locations, per-seed summaries, hashes, performance results and an explicit pass or fail for each threshold. Preserve failed candidates separately.
- [ ] Confirm the accepted settings are the ones used in gameplay. Tag the accepted revision and add a regression check for deterministic replays. Any subsequent simulation rule change requires a new baseline version and a rerun.
- [ ] Begin GA implementation only after both seed sets pass and the integrity and performance reviews are complete. If a criterion fails, record the blocking measure and return to the relevant experiment.

### Future comparison design

Keep the frozen gameplay control unchanged. Compare four runs per seed to separate the effects of parent selection and inheritance.

| Arm | Parent selection | Newborn characteristics |
|---|---|---|
| A · Frozen gameplay | First eligible pair | Independent rolls |
| B · Random selection control | Uniform among eligible pairs | Independent rolls |
| C · Inheritance | Uniform among eligible pairs | Recombination and mutation |
| D · Fitness selection | Fitness-weighted among eligible pairs | Same operators and rates as C |

Use A versus B to measure ordering effects, B versus C for inheritance and C versus D for fitness weighting. Match terrain, initial populations, founder profiles, eligibility, resources and simulation time. Keep selection and inheritance randomness separate from behavior and placement. Predefine fitness metrics and mutation rates before running comparisons.

Report paired differences by seed for survival, births, depth, parent choice, founder-line diversity, trait distributions, health and runtime. Include extinct worlds and decisions with only one eligible pair. Report any analysis restricted to surviving populations separately.
