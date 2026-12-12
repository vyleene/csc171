# Human population and reproduction overhaul

**Proposed 13 December 2026 · Non-GA control before live GA integration**

The goal is to give ordinary settlements enough opportunities to produce several generations while preserving food pressure, housing costs, individual behavior and the possibility of extinction. Keep the GA selector disconnected. Leave wildlife, trait effects, skill learning and the population CSV format unchanged.

## Why this comes first

The [world simulation assessment](world-simulation-readiness.md) followed ten 256 × 256 worlds for 7,200 seconds each at 60 Hz. Nine lost all humans. Seed `0` finished with two elders. Of 128 human deaths, 127 came from old age. Start with reproduction and settlement formation before considering changes to lifespan or mortality.

| Observation | First investigation |
|---|---|
| In all seven worlds with births, the first child matched founder 2 on all 12 attributes and the entire trait mask. | Separate the random streams before measuring inheritance. |
| `171` never completed a bed. `kinfield` reached 32 beds without a birth. | Track construction and adult readiness separately. |
| Only 7 of 54 litters had multiple eligible pairs. On `42`, ancestry blocked 719 of 1,484 village checks. | Measure how founders, relationships and migration affect the number of potential parents. |
| Seven litters exceeded available beds. | Coordinate construction, eligibility and the litter draw. |

## 1. Preserve the original baseline and make the diagnostics repeatable

Start with a test-only change to [EcosystemCheck](../tests/EcosystemCheck.cs). Preserve the original `17e4928` event hashes and human profiles as historical fixtures. Record the commit, build, simulation version, seed, dimensions, tick rate and parameters for each new run.

- Add an optional companion export keyed by run and population ID. Record origin, time, sex, parents, lineage depth, 12 scores, hexadecimal trait mask, initial skills and death cause. Keep placement probes in a separate world and regenerate before natural runs.
- At each three-second family check, record living members, completed beds, ready adults, and the number of pairs remaining after each restriction. Include housing, cooldowns, ancestry, bonding, proximity, dependents, reachable homes and free birth tiles. Record periods with no village as well.
- Count each feasible pair once immediately before a successful litter. Multiple homes must not multiply its entries. Share a read-only feasibility check with the first-feasible production path. Enable exhaustive counting only in diagnostics. Preserve iteration order and avoid random draws, claims, cooldown changes and extra work in normal play.

**Pass when** instrumentation on and off produce identical event and characteristic traces for the same configuration. Test rejected attempts, one pair, several pairs and regeneration. Save the original traces before any behavior changes.

## 2. Separate random streams and establish a corrected control

[WorldHumans](../world/entities/WorldHumans.cs) gives founders, placements and the [human environment](../agents/humans/HumanEnvironment.cs) the same seed. [HumanFamilies](../agents/humans/HumanFamilies.cs) starts another generator from it. The different draw orders reuse founder seeds for later agents.

1. Keep the existing founder sequence. Derive independent, versioned seeds for placement and newborn characteristics using stable domain labels and the world seed. Advance each stream only on a successful entry of that origin.
2. In [HumanAgent](../agents/humans/HumanAgent.cs), separate characteristic generation from the existing seed used for decisions and movement. Use the existing attribute and named-trait generators. Preserve the original draws for litter size, sex and behavior where possible. Children start with zero skills and fresh relationships, inventory and memories.
3. Repeat the 10,000-seed draw-order test. In a controlled fixture, vary rejected attempts and placement draws while holding family inputs fixed. Check that newborn draws stay identical. Test the actual streams as well as profile matches, since chance similarities are valid.

**Pass when** the systematic founder matches disappear, equal inputs replay exactly, regeneration resets all streams and the existing trait distribution checks pass. Run the ten worlds again with four founders and no other changes. Label this corrected control separately so later population changes can be measured against it.

## 3. Test founder counts and fix housing capacity

Run the following experiments separately. Keep four founders as the reference until the results support a change.

**Founder experiment.** Compare 4, 8 and 12 unrelated adults using [HumanEntityProfile](../world/entities/profiles/HumanEntityProfile.cs) and the existing placement search. Preserve alternating sex, distinct walkable tiles, threat clearance and access to food. Verify that the first four founders retain their profiles and positions where terrain permits. Report any placement shortfall. Compare survival, food shortages, peak population and the number of founder lines still represented in living descendants. Prefer the smallest count that meets the targets without persistent crowding or starvation.

**Housing experiment.** Keep founder count fixed. A tier-one shelter has three beds. Requiring three free beds for every birth would prevent a two-adult household in that shelter from having a first child. Test the following policy together with proactive construction.

- In [HumanGroups](../agents/humans/HumanGroups.cs) and [HumanVillage](../agents/humans/HumanVillage.cs), plan another shelter when a prospective household has fewer than three spare beds. Check pending work, reachable lots, building materials and food reserves. Avoid duplicate plans. Trace time to first hall, first shelter and stalled construction on `171`.
- In the family check, require a completed home and at least one free bed. Preserve the existing three-open-tile rule initially to isolate housing effects. For a feasible pair, draw once from the original 50/40/10 weights restricted to litter sizes that fit. One bed permits a single child, two permit singles or twins in a 5:4 ratio, and three or more retain the full distribution.
- Check capacity again before committing. Place siblings on distinct open tiles. Apply cooldowns once per successful litter. A failed check creates no child, consumes no draw and changes no family reservation.

**Pass when** fixtures with zero through three spare beds and zero through three open tiles behave as specified. Verify no birth exceeds capacity, no stalled build prevents later retries, and the measured distribution matches the available capacity. Report the change in litter sizes alongside survival.

## 4. Improve family formation and movement between villages

Introduce each change independently and compare against the previous accepted configuration.

1. **Partner seeking.** Use [social encounters](../agents/humans/HumanAgent.Social.cs) and [leisure decisions](../agents/humans/HumanAgent.Decisions.cs) to help compatible adults meet again at reachable homes or gathering places. Allow social visits before both adults are simultaneously ready for birth. Preserve the two-greeting requirement and prioritize danger, hunger, rest and dependent care. Measure the time from adulthood to first bond and first child.
2. **Ancestry.** Replace the current hash exception for shared ancestry with an explicit, testable relationship policy. Always exclude direct ancestors, descendants, full and half siblings. Start by also excluding aunt or uncle relationships and first cousins. Compare this policy with the corrected control using known pedigrees, including distant shared ancestors and parents who have died. Apply the same rule to independent households and births.
3. **Village exchange.** If compatible adults remain isolated, test occasional visits between reachable settlements. Allow an adult to relocate only after securing a destination with food and housing. Preserve existing households and guardianship. Use a cooldown to prevent repeated switching. Verify that a failed move leaves the original membership and home intact. Measure independent settlement formation, successful moves and new eligible pairs.

Keep the existing adult ages, personal and village cooldowns, dependent limits and health thresholds during these trials. If readiness still blocks most checks, vary one threshold at a time using the recorded reasons. Never force a birth or silently replace extinct families.

## 5. Validate the proposed control

Use the same ten seeds for each accepted stage. Run `kinfield`, `animals-small`, `animals-mainland`, `0`, `42`, `171`, `delta`, `harvest`, `winter` and `orchard` at 256 × 256, 60 Hz, for 7,200 seconds. Keep zero-birth and extinct worlds in the results. Repeat the final configuration on ten additional seeds selected before tuning. Report both sets separately.

| Measure | Original | Proposed acceptance target |
|---|---:|---|
| Reproductively viable worlds | 0/10 | At least 8/10 in each set |
| Maximum lineage depth | 4 | At least 6 in each set, with per-world depths reported |
| Litters with multiple feasible pairs | 7/54 | At least 40% in each set, with counts per seed |
| Births exceeding housing capacity | 7 litters | Zero |
| Systematic founder seed reuse | Reproduced | Zero stream reuse in deterministic tests |
| Replay and ledger integrity | Passed over tested intervals | Exact full-duration replay, balanced census and no crashes |

For this experiment, count a world as **viable** if a feasible pair was observed in the final 756 seconds (one childhood) and at least one compatible living adult pair remains in the same village at the end, allowing temporary cooldowns. Report recent births and the number of pairs ready at the final check separately. Founders have depth zero. A child's depth is one plus the greater parental depth. Divide multi-pair litters by all successful litters, and report zero-birth worlds separately. Treat the numerical targets as engineering proposals, not guarantees of equilibrium.

Also repeat the 128 × 128 and 512 × 512 checks, pause and speed parity, and the [human simulation](../tests/HumanSimulationCheck.cs), [world integration](../tests/HumanWorldCheck.cs) and wildlife regressions. Add a settled fixture with several unrelated households for repeated competing-pair decisions. Keep fixture outcomes separate from natural worlds.

## 6. Profile performance and hand off to GA

Run [HumanStressCheck](../tests/HumanStressCheck.cs) at 300 and 600 humans in at least three sequential fresh processes, plus a separate sprite-sync run. Profile settled villages and long-lived worlds for ancestry scans, temporary collections and retained dead agents. Compare median p95 tick time, family-check time, allocations and memory growth under matched conditions. Investigate a repeatable Non-GA p95 increase above 5%. Optimize measured bottlenecks and recheck fingerprints after each change.

Publish the selected settings, paired seed results, failures, hashes and performance data in `docs`. If a target is missed, identify the limiting check and rerun that experiment. Keep the last accepted configuration available for comparison.

Once accepted, use the corrected Non-GA traces for the baseline in the [GA implementation plan](ga-implementation-plan.md). Update its ancestry and litter assumptions to match the chosen rules before integrating births. Share the same founders, housing, eligibility and migration rules across Non-GA, uniform inheritance and fitness-weighted inheritance. Keep the original traces for historical comparison. Enable the world setting only after the GA plan's own integration checks pass.
