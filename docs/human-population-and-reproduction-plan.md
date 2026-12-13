# Human population and reproduction overhaul

**13 December 2026 · Phase 4 village travel tested · Population viability and GA still on hold**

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

**Completed 13 December 2026.** All 12 historical runs reproduced the original lifecycle hashes from `17e4928`. The original Non-GA behavior is now a repeatable reference for measuring the effects of Phase 2.

### Results

| Check | Result |
|---|---|
| [Historical lifecycle hashes](../tests/fixtures/population-17e4928/summary.csv) | 12/12 matched across 21 simulated hours at 60 Hz. Ten 256 × 256 worlds ran for two hours each. The 128 × 128 and 512 × 512 worlds ran for 30 minutes each. |
| [Human profiles](../tests/fixtures/population-17e4928/humans.csv) | All 130 matched across the ten long runs, including 40 founders and 90 children. |
| [Manual placements](../tests/fixtures/population-17e4928/placement-probe.csv) | All 40 matched. Each probe ran before regeneration so placements stayed out of the natural population. |
| [Litters](../tests/fixtures/population-17e4928/litters.csv) | All 54 matched on time, parents, litter size, feasible pair count and spare beds. Only 7 had multiple eligible pairs. |
| Family diagnostics | The 12 historical runs and two shorter checks produced 40,335 observation rows, including 10,174 with no settled population. Pair counts never increased as restrictions were applied. |
| Regression tests | The build, human behavior checks, 131,072 trait samples and world integration checks passed. The 300- and 600-human stress tests reproduced the original state fingerprints. Concurrent simulations make these timings unsuitable for performance comparisons. |

**Replay parity passed.** Four runs compared every event and human profile with the family observer enabled and disabled. These covered both 30-minute size checks, 600 seconds on seed `0` and 300 seconds on `171`. A separate two-hour run on `0` also produced a byte-identical lifecycle CSV with diagnostics disabled.

[Controlled family tests](../tests/HumanSimulationCheck.cs) confirmed that blocked birth sites left reservations and cooldowns unchanged. One eligible pair and four eligible pairs produced the same first-choice behavior with the observer on and off. Two available homes did not double-count a pair. Regeneration cleared the observer and reproduced founder characteristics.

### Reproduce the checks

[EcosystemCheck](../tests/EcosystemCheck.cs) now accepts an optional [JSON companion export](../tests/PopulationDiagnostics.cs). It records the build and run settings, population IDs, parentage, lineage depth, initial attributes, trait masks, skills and deaths. At each three-second family check it records living members, beds, ready adults and the pairs remaining after each restriction. Only diagnostics enumerate every pair. Normal play still commits the first feasible pair.

```sh
dotnet build
godot_console --headless res://tests/EcosystemCheck.tscn -- seed=0 size=256 seconds=600 hz=60 diagnostics=.godot/families.json verify=true
```

The original short replay covered three litters. The [historical fixtures](../tests/fixtures/population-17e4928/README.md) preserve the known seed reuse, housing overflow and population decline. The [fixture verifier](../tests/verify_population_baseline.ps1) selects the matching reference set by simulation version. Use the Phase 2 guide below for current runs.

## 2. Separate random streams and establish a corrected control

**Completed 13 December 2026.** The [four-founder control](../tests/fixtures/population-non-ga-v2/README.md) passed the seed independence and replay checks. No world sustained a viable population for two hours. Use this control for Phase 3 and keep GA disconnected.

### What changed

In `non-ga-v1`, the first two manual placements reused the profile seeds of founders 1 and 3. The first child and its first sibling reused those of founders 2 and 4. The generators started from the same seed and advanced in a predictable order.

In `non-ga-v2`, each [human environment](../agents/humans/HumanEnvironment.cs) owns [two profile streams](../agents/humans/HumanCharacteristicSeeds.cs) derived from the world's human seed, the version and a stable label for each origin. [WorldHumans](../world/entities/WorldHumans.cs) draws once per accepted placement. [HumanFamilies](../agents/humans/HumanFamilies.cs) draws once per child after the birth site and parents qualify. Regeneration resets both streams.

[HumanAgent](../agents/humans/HumanAgent.cs) uses the new seed only for the existing attribute and named-trait generators. Founders keep their original profiles. Sex, litter size, movement and decisions retain their original random draws. Different attributes and traits can still change later behavior. The four-founder setting, housing, eligibility and mortality rules remain unchanged.

### Verification

| Check | Result |
|---|---|
| [Draw order](../tests/HumanCharacteristicChecks.cs) | Across 10,000 world seeds, the original order reproduced all 34,940 predicted seed matches, including 4,940 first siblings. The corrected streams produced zero seed matches and zero exact profile matches in the same comparisons. Coincidental matches remain possible. |
| Controlled families | Singles, twins and triplets retained their profiles, sex and starting hunger after 11 extra placement draws or two blocked birth checks. Children started with zero skills, empty inventory, fresh memories and no learned social history. |
| [Placement and regeneration](../tests/HumanWorldCheck.cs) | Four successful placements reproduced the expected sequence with and without intervening rejected attempts. Neither sequence consumed the next newborn profile. |
| Regression tests | The build, human simulation, 131,072 trait samples, world integration and wildlife checks passed. The 300- and 600-human stress checks retained their original state fingerprints. Concurrent runs make the timings unsuitable for performance comparisons. |
| Full replay | All 12 configurations passed lifecycle and census checks. With family diagnostics enabled and disabled, every event and human profile matched across 21 simulated hours per pass. This includes two 30-minute size checks, excluded from the totals below. |

### Four-founder results

The same ten 256 x 256 worlds ran for 7,200 seconds at 60 Hz. All 40 founders retained their original entry profiles. The lifecycle CSVs matched the original through the first litter in all seven worlds with births. The other three matched for the entire run. None of the [94 newborns](../tests/fixtures/population-non-ga-v2/humans.csv) or [40 manual placements](../tests/fixtures/population-non-ga-v2/placement-probe.csv) matched any founder in their world on all 12 attributes and the trait mask.

Only the first birth column uses the original baseline. All other outcomes come from the [corrected runs](../tests/fixtures/population-non-ga-v2/summary.csv). Multi-pair counts [litters](../tests/fixtures/population-non-ga-v2/litters.csv) with at least two feasible pairs. Overflow counts litters that exceeded available beds. Depth starts at zero for founders.

| Seed | Original births | Corrected births | Litters | Multi-pair | Overflow | Max depth | Humans at end |
|---|---:|---:|---:|---:|---:|---:|---:|
| `kinfield` | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| `animals-small` | 4 | 5 | 4 | 1 | 0 | 2 | 0 |
| `animals-mainland` | 7 | 7 | 4 | 1 | 0 | 2 | 0 |
| `0` | 37 | 37 | 22 | 1 | 3 | 4 | 2 |
| `42` | 11 | 11 | 6 | 2 | 0 | 3 | 0 |
| `171` | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| `delta` | 6 | 6 | 4 | 0 | 0 | 2 | 0 |
| `harvest` | 23 | 26 | 16 | 3 | 2 | 3 | 0 |
| `winter` | 2 | 2 | 1 | 0 | 1 | 1 | 0 |
| `orchard` | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| **All worlds** | **90** | **94** | **57** | **8** | **6** | **4** | **2** |

**Viability remained 0/10.** Nine populations died out. Seed `0` finished with two elders. Across all ten worlds, all 132 human deaths were due to old age. No eligible pair or birth appeared in the final 756 seconds, and zero pairs were ready at the last check.

The 57 litters comprised 26 singles, 25 twin sets and 6 triplets. Only 8/57 (14.0%) offered a choice of parents, compared with 7/54 (13.0%) originally. Six litters exceeded capacity, down from seven. Housing rules were unchanged, so this difference does not establish a housing fix.

**Phase 3 handoff.** Compare 4, 8 and 12 founders first. Hold the selected count fixed when testing construction and litter limits. Track `171`, where no beds were built, separately from `kinfield`, where 32 beds produced no births.

## 3. Test founder counts and fix housing capacity

**Completed 13 December 2026.** The [new housing rules](../tests/fixtures/population-non-ga-v3/README.md) prevented all over-capacity litters. Survival worsened. All ten populations died out by the two-hour mark. Keep four founders and the housing safeguards for Phase 4. The population still fails the viability target.

### Founder experiment

Each group ran the same ten seeds for 7,200 seconds at 60 Hz with Phase 2 housing. All 240 requested founders spawned on distinct walkable tiles within their own worlds, with alternating sex and no parents. The first four retained their profiles and positions in every comparison. The [placement search](../world/entities/WorldHumans.cs) checked predator clearance and required ten forage patches within six steps for additional founders. The four-founder runs reproduced all ten Phase 2 lifecycle hashes.

| Founders per world | Births | Mean peak | Worlds with survivors | Humans at end | Founder lines at end | Max depth | Viable worlds |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 4 | 94 | 12.0 | 1/10 | 2 | 4/40 | 4 | 0/10 |
| 8 | 240 | 27.3 | 4/10 | 11 | 19/80 | 5 | 0/10 |
| 12 | 298 | 36.5 | 2/10 | 4 | 8/120 | 4 | 0/10 |

Founder lines count distinct founders represented by living descendants in each world, summed across the ten seeds. A single descendant can represent several lines. Mean peak averages each world's highest simultaneous human count.

| Founders | Severe hunger samples | Deprivation deaths | Crowded village checks | Litters above capacity | Litters with multiple eligible pairs |
|---:|---:|---:|---:|---:|---:|
| 4 | 1,142/403,539 (0.28%) | 0 | 92/22,369 (0.41%) | 6/57 | 8/57 |
| 8 | 1,608/977,865 (0.16%) | 1 | 253/61,777 (0.41%) | 15/148 | 21/148 |
| 12 | 3,605/1,274,126 (0.28%) | 3 | 959/83,104 (1.15%) | 19/191 | 30/191 |

Severe hunger means at least 0.95 hunger in a one-second sample of a living human. Crowding means more members than beds at a check in a village with completed housing. The [per-seed results](../tests/fixtures/population-non-ga-v3/summary.csv) include zero-birth worlds, extinction times and counts of compatible pairs.

**Decision.** Keep [four founders](../world/entities/profiles/HumanEntityProfile.cs) for the housing test and gameplay. Eight gave the most surviving lines and the lowest rate of severe hunger. Both larger groups produced births on all ten seeds, but none of the 30 worlds had a birth in the final 756 seconds or a compatible adult pair at the end. Revisit eight after family formation improves.

**Why `171` stalled.** With four founders, the first stockpile appeared at second 1,540. The founders had already become elders at second 1,404. The stockpile stayed empty and no hall or shelter project started. With eight founders, a settlement appeared at second 17, the hall finished at 271 and the first shelter at 310. With twelve, the corresponding times were 17, 226 and 237. The larger groups still died out. These times use one-second construction observations.

### Housing experiment

[HumanGroups](../agents/humans/HumanGroups.cs) treats a village with adult residents of both sexes as a prospective household for planning. With fewer than three spare beds, [HumanVillage](../agents/humans/HumanVillage.cs) can prioritize a new shelter over upgrades. It requires a completed hall, no pending project, a reachable lot, four wood, two stone and one food per resident plus one reserve unit, up to storage capacity. Ordinary construction still creates demand for missing supplies.

[HumanFamilies](../agents/humans/HumanFamilies.cs) retains the three-open-tile rule. It rechecks completed housing and spare beds before drawing once from the litter sizes that fit. The [controlled tests](../tests/HumanHousingChecks.cs) covered all 16 combinations of zero through three spare beds and open tiles. Rejected checks preserved reservations, cooldowns and the next draws. Siblings used distinct tiles. A blocked lot was retried and a stalled build resumed after restocking without duplicate plans.

| Spare beds | Expected weights for single / twins / triplets | Observed in 90,000 trials |
|---:|---|---|
| 0 | No draw | 90,000 blocked |
| 1 | 100 / 0 / 0 | 90,000 / 0 / 0 |
| 2 | 5 / 4 / 0 | 49,853 / 40,147 / 0 |
| 3 | 50 / 40 / 10 | 44,763 / 36,189 / 9,048 |

### Housing results with four founders

| Measure across ten worlds | Phase 2 housing | Phase 3 housing |
|---|---:|---:|
| Births / litters | 94 / 57 | 66 / 46 |
| Singles / twin sets / triplets | 26 / 25 / 6 | 28 / 16 / 2 |
| Litters above capacity | 6 | 0 |
| Crowded village checks | 92/22,369 | 9/16,932 |
| Litters with multiple eligible pairs | 8/57 (14.0%) | 7/46 (15.2%) |
| Mean peak / maximum lineage depth | 12.0 / 4 | 10.4 / 3 |
| Deprivation deaths | 0 | 0 |
| Worlds with survivors / viable worlds | 1 / 0 | 0 / 0 |

The nine crowded checks occurred on `0` and `harvest` when four residents shared their first three-bed shelter. No litter occurred during those checks. All 46 [recorded litters](../tests/fixtures/population-non-ga-v3/litters.csv) fit within completed housing.

Three seeds accounted for the net loss of 28 births. The comparison tested proactive building and capacity limits together, so it cannot isolate each rule's contribution to survival.

- **`0` fell from 37 births to 18.** Triplets at 1,118 seconds left one spare bed. A fifth shelter was planned by second 1,121 and finished by 1,126. At the next birth, the village had eight free beds compared with five in Phase 2. Later family decisions diverged. The last human died at 5,603 seconds. Phase 2 ended with two elders.
- **`harvest` fell from 26 births to 16.** At 292 seconds, the same parents had a single child with one free bed where the old rules allowed twins.
- **`winter` rose from two births to three.** A single child replaced twins in the first litter and a second litter followed.

**Verification.** All 40 primary runs passed lifecycle and census checks. All ten capacity runs also matched every event and profile in a full replay without the family observer. The final build reproduced all three original `171` hashes with legacy housing. The [fixture verifier](../tests/verify_population_baseline.ps1) passed 43 Phase 3 exports and 24 earlier exports. The build, human and wildlife regressions, trait distribution, world integration and 300- and 600-human state fingerprints passed. Concurrent runs preclude performance comparisons.

**Phase 4 handoff.** Use the four-founder capacity runs as the reference. Test partner seeking first. Track time to first bond and settlement on `171`, and the loss of later feasible pairs on `0` and `harvest`. Keep the GA selector disconnected.

## 4. Improve family formation and movement between villages

**Completed 13 December 2026.** With four founders, the full rules doubled births from 66 to 132 and produced children in all ten worlds. Every population still died out. The separate eight-founder trial also ended in ten extinctions. Keep four founders as the reference and leave the GA selector disconnected.

### What changed

1. **Partner seeking.** [Social encounters](../agents/humans/HumanAgent.Social.cs) now record where two people met. During [leisure time](../agents/humans/HumanAgent.Decisions.cs), compatible adults who greeted once and separated can revisit that spot, a stockpile or a completed home within 18 reachable steps. A visit does not award a greeting. A second encounter can occur during a birth cooldown. Danger, hunger, rest and dependent care retain priority.
2. **Ancestry.** [HumanFamilies](../agents/humans/HumanFamilies.cs) excludes direct relatives at any depth and anyone sharing a parent or grandparent within two generations on both sides. This covers half and full siblings, aunts or uncles with nieces or nephews, and first cousins. More distant shared ancestry alone is allowed. Death does not erase parent links. Independent households and births use the same test. Only historical comparisons retain the hash exception.
3. **Village exchange.** [HumanExchange](../agents/humans/HumanExchange.cs) checks for isolated adults every 30 seconds. Visits last at most 45 seconds. The visitor retains their home until arrival, two greetings and a fresh check of a reachable, unreserved bed and one food per resident including the newcomer plus one reserve unit. A successful move starts a 180-second cooldown. Expiration delays another attempt by 30 seconds. Established households and guardians are protected. The experiment also routes ordinary village switches through these checks.

### Experimental design

The [comparison](../tests/fixtures/population-non-ga-v4/README.md) used the same ten 256 x 256 worlds at 60 Hz for 7,200 seconds per configuration. Each four-founder stage added one change to the preceding rules. An extra eight-founder trial used the complete Phase 4 rules. All runs retained the Phase 3 housing limits, life stages, birth cooldowns, dependent limits and health thresholds. No replacement population was added.

The [controlled tests](../tests/HumanFamilyChecks.cs) covered a second encounter during cooldown, hunger, rest, dependent care, unreachable visits, lost food or housing, expiration, a successful move and household protection. The explicit ancestry policy agreed with all ten expected relationships in both directions, including after parental deaths. The historical rule agreed in nine cases. A separate household fixture rejected related childhood friends for both settlement formation and birth.

### Results

| Rules | Births | Litters | Multi-pair litters | Distinct feasible pairs | Independent households | Max depth | Worlds with survivors | Viable worlds |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Phase 3 control | 66 | 46 | 7 | 30 | 5 | 3 | 0/10 | 0/10 |
| Add partner seeking | 170 | 105 | 11 | 59 | 27 | 4 | 1/10 | 0/10 |
| Add explicit ancestry | 129 | 81 | 9 | 44 | 14 | 2 | 0/10 | 0/10 |
| Add village exchange | 132 | 83 | 10 | 45 | 12 | 2 | 0/10 | 0/10 |
| All rules with eight founders | 232 | 160 | 28 | 111 | 25 | 4 | 0/10 | 0/10 |

The [per-seed results](../tests/fixtures/population-non-ga-v4/summary.csv) include extinction times, population depth and checks by reason. No litter exceeded capacity. No configuration recorded a birth in the last 756 seconds or a feasible pair at the final check. The partner-seeking trial alone retained nine people in one world, but that trial still allowed the historical ancestry exception.

| Rules | Adults observed | Adults with a bond | Median wait to bond | Adults with a child | Median wait to first child |
|---|---:|---:|---:|---:|---:|
| Phase 3 control | 106 | 62 | 0.8 s | 41 | 364.3 s |
| Add partner seeking | 210 | 139 | 0.8 s | 90 | 372.5 s |
| Add explicit ancestry | 169 | 88 | 0.8 s | 67 | 370.3 s |
| Add village exchange | 172 | 88 | 0.8 s | 67 | 358.2 s |
| All rules with eight founders | 312 | 241 | 0.9 s | 132 | 368.8 s |

The [adult records](../tests/fixtures/population-non-ga-v4/adults.csv) measure from adulthood and leave missed milestones blank. Medians include only people who reached each milestone. Childhood greetings count when both partners become compatible adults. Many therefore qualify on their first one-second sample. Among the 40 original founders, the number bonding rose from 26 to 36 while their median wait increased from 32.5 to 44 seconds. The number becoming parents rose from 22 to 34.

**Settlement timing.** On `171`, the first stockpile moved from second 1,539 to second 49. The first compatible adult bond appeared by second 52 and the first birth at 328. The final rules produced 15 children. On `0`, the number of distinct feasible pairs fell from seven to two and the last birth occurred at second 1,233. On `harvest`, nine pairs fell to seven despite births rising from 16 to 23. Its last birth was at second 2,285.

**Village exchange.** Four-founder worlds scheduled one visit and completed zero moves. The three extra births over the kinship trial cannot be attributed to relocation. The exchange stage also protected households and changed when villagers could switch settlements. With eight founders, 59 scheduled visits produced two moves. On `animals-small` and `0`, each mover and host later qualified as a new pair. Only 10/83 litters (12.0%) with four founders and 28/160 (17.5%) with eight offered a choice of parents, below the proposed 40% target.

**What blocked births.** Of 39,272 family observations with the full four-founder rules, 20,173 lacked an adult pair, including checks without an occupied village. Of the 19,099 observations with adult pairs, ancestry eliminated the last remaining pair 6,692 times. Health and needs did so 1,854 times and personal cooldowns 841 times. Readiness did not block most checks, so no thresholds were relaxed.

**Verification.** All 50 primary runs passed census and lifecycle checks. All ten four-founder exchange runs matched the complete ledger and human profiles with the observers enabled and disabled. All ten control hashes reproduced Phase 3. The [fixture verifier](../tests/verify_population_baseline.ps1) passed 50 current and 64 earlier exports. The build, human simulation, world integration, trait distribution and wildlife tests passed. The 300- and 600-human stress checks reproduced their new state fingerprints on repeat and the original fingerprints with `--control`. Timing under concurrent load does not establish performance parity.

**Before Phase 5.** Keep the close-relative exclusions and housing limits. Trace the reasons visits expire and test whether compatible, uncommitted adults can meet at reachable destinations earlier. Compare against the saved four-founder runs before selecting a candidate for validation on additional seeds. GA readiness remains blocked.

### Phase 4 follow-up · Coordinated village visits

**Decision on 13 December 2026.** Keep four founders and `families=exchange` as the gameplay reference. The new `families=meetings` option stays experimental. Twelve founders produced four viable worlds and reached depth eight. The proposed targets require eight viable worlds and multiple feasible pairs in at least 40% of litters. No configuration met both. Leave the ten additional validation seeds unused and GA disconnected.

**Where invitations failed.** We reran all eight Phase 4 worlds that scheduled visits. Their lifecycle hashes matched the originals. The other twelve four- and eight-founder worlds had no invitations and use their saved exports. Of 60 invitations, 53 expired, five became invalid and two resulted in a move. At the furthest step observed during each visit, 51 guests had never reached the destination at a valid check, three arrived without meeting the host there, one lacked two greetings, one guest and one host were unavailable, and one pair failed the commitment or compatibility check. Neither housing nor food was the last obstacle in these 60 visits. Both resources were already required to issue the invitation.

**What changed.** The [experimental rules](../agents/humans/HumanExchange.cs) check every ten seconds for uncommitted adults. A settled couple or caregiver no longer counts as an available local match. In an independent village, the founding couple remains protected while unrelated residents and grown children can visit if they have no household or dependent obligations. Both adults must be free and able to reach the destination stockpile. Both can prioritize the trip over casual roaming. After one greeting the guest resumes ordinary activities until the two separate. Only a fresh encounter can earn the second greeting. The 45-second deadline, kinship exclusions, care, rest, danger, food, housing and cooldown checks still apply.

The [experiment](../tests/fixtures/population-non-ga-v4-meetings/README.md) used the original ten seeds at 256 x 256, 60 Hz for 7,200 seconds. The four- and eight-founder comparisons hold starting profiles fixed within each seed. The twelve-founder trial tested a larger starting population under coordinated visits only. The experiment combines several changes and cannot isolate the effect of one rule.

| Rules and founders | Invitations | Arrivals | Meetings | Moves | New guest–host pairs | Subsequent children of movers with their hosts |
|---|---:|---:|---:|---:|---:|---:|
| Exchange, 4 | 1 | 0 | 0 | 0 | 0 | 0 |
| Meetings, 4 | 2 | 1 | 0 | 0 | 0 | 0 |
| Exchange, 8 | 59 | 9 | 6 | 2 | 2 | 5 |
| Meetings, 8 | 140 | 50 | 45 | 19 | 18 | 36 |
| Meetings, 12 | 471 | 181 | 140 | 66 | 63 | 141 |

With eight founders, the share of invitations ending in moves rose from 3.4% to 13.6%. Travel still blocked 90 of 140 visits. The [visit records](../tests/fixtures/population-non-ga-v4-meetings/visits.csv) count a new pair when guest and host first pass all family checks at or after the move. A subsequent birth does not prove that the move caused it. One twelve-founder visit was still open at the cutoff.

| Rules and founders | Births | Multi-pair litters | Distinct feasible pairs | Max depth | Worlds with survivors | Viable worlds |
|---|---:|---:|---:|---:|---:|---:|
| Exchange, 4 | 132 | 10/83 (12.0%) | 45 | 2 | 0 | 0 |
| Meetings, 4 | 133 | 10/84 (11.9%) | 46 | 2 | 0 | 0 |
| Exchange, 8 | 232 | 28/160 (17.5%) | 111 | 4 | 0 | 0 |
| Meetings, 8 | 247 | 37/169 (21.9%) | 131 | 5 | 3 | 0 |
| Meetings, 12 | 599 | 68/395 (17.2%) | 275 | 8 | 6 | 4 |

**Survival and reproduction.** The [per-seed results](../tests/fixtures/population-non-ga-v4-meetings/summary.csv) show why the distinction matters. The eight-founder trial ended with 16 survivors, including just one adult. With twelve founders, `kinfield`, `animals-mainland`, `171` and `winter` remained viable. They produced 49 children in the last 756 seconds and retained 32 compatible same-village pairs. No pair passed every readiness check at the final sample. Two other worlds had survivors but no compatible pair anywhere.

**Founder representation at second 3,600.** Each child receives half of each parent's ancestry weights for analysis. The effective number of founders is the reciprocal of the sum of squared founder shares among living descendants. This measure falls when a few lines dominate. The table averages both line measures over all ten worlds, including zeros. It measures pedigree representation only. Non-GA characteristics are drawn independently.

| Rules and founders | Mean represented lines | Mean effective founders | Adult pairs passing ancestry anywhere in their own world |
|---|---:|---:|---:|
| Exchange, 4 | 3.4 | 3.25 | 0/151 |
| Meetings, 4 | 3.4 | 3.23 | 0/151 |
| Exchange, 8 | 6.1 | 5.51 | 20/283 |
| Meetings, 8 | 6.1 | 5.55 | 16/184 |
| Meetings, 12 | 9.5 | 8.18 | 122/436 |

Coordinating travel barely changed midpoint founder representation at fixed population sizes. Removing all village boundaries would still have left the four-founder worlds without an eligible pair at that snapshot. Four of the twelve-founder worlds also had zero compatible pairs by then. Even with twelve founders, 100 of 122 possible pairs were concentrated in `kinfield`, `animals-mainland` and `171`.

**Verification.** All 30 new trials passed lifecycle and census checks with zero over-capacity litters. The fixture verifier matched all 54 exports, including the 20 references and four repeat runs. Full observer-on/off replays matched events and profiles on four-founder `animals-small` and eight-founder `171`. Final-build reruns reproduced the eight-founder `0` reference and `orchard` experiment. The optimized build, human simulation, world integration, wildlife and 300/600-human state checks passed. [Controlled tests](../tests/HumanFamilyChecks.cs) covered two physical encounters, hunger interrupting a longer trip, death during a visit, lost resources, household protection and ancestry. Concurrent runs cannot establish performance parity.

**Placement experiment proposed after the visit trial.** Keep the ancestry and housing rules. Compare the same twelve founder profiles under the current placement and several nearby, independently settled groups within walking range. Track which lines become parents before second 1,400 and how many compatible adult pairs remain by second 3,600. Check the four seeds with no midpoint pairs (`0`, `42`, `delta` and `harvest`) alongside the successful worlds. Keep this separate from changing the number of founders or relaxing readiness thresholds.

### Phase 4 follow-up · Three groups of four founders

**Decision on 13 December 2026.** Keep grouped placement experimental. It increased the number of founder lines and left survivors in eight worlds. Only four worlds remained reproductively viable, the same as the compact comparison. The share of litters with multiple feasible pairs fell from 17.2% to 14.8%. Both measures fall short of the proposed Phase 5 targets. Keep the four-founder gameplay setting, leave GA disconnected and reserve the additional ten seeds for validation.

**Comparison.** The [headless experiment](../tests/fixtures/population-non-ga-v4-groups/README.md) used the same twelve people on each of the ten maps, with `families=meetings`, capacity-limited housing, 60 Hz and 7,200 simulated seconds. The reference uses the saved compact runs. The new `layout=groups` option [places](../world/entities/WorldHumans.cs) three groups of four, each with two women and two men. Each group starts within three walking steps of its anchor. Members of different groups start more than four tiles apart. Anchors are at least nine tiles apart with routes of at most 18 steps between each pair. Every starting tile must be walkable, clear of predators and near at least ten reachable forage patches.

No village, bed, relationship or food was granted. By second 1,400, two original members had established a settlement together in 21 of 30 groups. In 19 groups two original members had a child together. Initial placement changes access to resources and neighbors, so spacing alone cannot explain the differences.

| Measure across ten worlds | Compact | Three groups |
|---|---:|---:|
| Original founders becoming parents before second 1,400 | 95/120 | 104/120 |
| Births before second 1,400 | 207 | 205 |
| Mean represented lines at second 3,600 | 9.5 | 10.4 |
| Mean effective founders at second 3,600 | 8.18 | 8.94 |
| Adult pairs passing ancestry anywhere within their world at second 3,600 | 122/436 | 240/707 |
| Worlds with at least one such pair | 6 | 9 |
| Completed moves / invitations | 66/471 | 86/492 |
| Births | 599 | 695 |
| Litters with multiple feasible pairs | 68/395 | 66/445 |
| Maximum lineage depth | 8 | 8 |
| Litters exceeding completed beds | 0 | 0 |
| Births in the last 756 seconds | 49 | 66 |
| Compatible same-village pairs at the end | 32 | 52 |
| Pairs ready at the final check | 0 | 0 |
| Survivors / worlds with survivors | 196 / 6 | 253 / 8 |
| Viable worlds | 4/10 | 4/10 |

**Paired outcomes.** The [founder records](../tests/fixtures/population-non-ga-v4-groups/founders.csv) identify each parent, their first child time and their line's share of living descendants at midpoint. The [world results](../tests/fixtures/population-non-ga-v4-groups/summary.csv) include all extinctions. Each number pair below gives compact first and grouped second. The midpoint count ignores settlement boundaries and temporary eligibility checks.

| Seed | Founder parents by 1,400 | Possible pairs at 3,600 | Depth | Survivors | Viability |
|---|---:|---:|---:|---:|---|
| `0` | 8 → 11 | 0 → 11 | 2 → 7 | 0 → 45 | Gained |
| `42` | 7 → 9 | 0 → 38 | 2 → 8 | 0 → 100 | Gained |
| `delta` | 6 → 11 | 0 → 64 | 4 → 3 | 4 → 0 | Neither |
| `harvest` | 10 → 11 | 0 → 39 | 3 → 4 | 0 → 3 | Neither |
| `orchard` | 11 → 12 | 12 → 40 | 3 → 7 | 0 → 33 | Gained |
| `kinfield` | 11 → 11 | 53 → 19 | 7 → 7 | 80 → 46 | Both |
| `animals-small` | 10 → 9 | 4 → 4 | 4 → 7 | 3 → 12 | Neither |
| `animals-mainland` | 11 → 10 | 28 → 2 | 8 → 6 | 49 → 11 | Lost |
| `171` | 12 → 12 | 19 → 23 | 7 → 3 | 34 → 3 | Lost |
| `winter` | 9 → 8 | 6 → 0 | 8 → 2 | 26 → 0 | Lost |

**Why more potential pairs did not guarantee births.** All four previously isolated seeds had compatible adults at midpoint with grouped placement. Only `0` and `42` remained viable. On `delta`, the last child was born at second 3,170. In the [second half](../tests/fixtures/population-non-ga-v4-groups/second-half.csv), none of seven guests reached their destination at a valid scan. Of 5,983 family observations, 4,467 lacked a local adult pairing, 220 lost all pairs to immediate needs or health, and 1,296 lost all remaining pairs to ancestry. On `harvest`, 25 of 34 later invitations recorded no arrival and only three moves completed.

Of the 379 grouped litters with only one feasible pair, the [first check eliminating the last alternative](../tests/fixtures/population-non-ga-v4-groups/constraints.csv) was ancestry for 104. Another 86 started with only one adult combination. Distance between partners accounted for 79 and dependent limits for 74. These counts follow the order of checks and cannot predict the effect of changing one rule.

**Verification.** All ten grouped runs passed lifecycle, census, capacity and full-duration observer-on/off replay checks. The [world tests](../tests/HumanWorldCheck.cs) verified spacing, routes, starting resources and unchanged founder profiles on all ten maps. Fresh compact runs on `0` and `winter` and an additional grouped run on `orchard` matched the original ledgers, profiles and family observations. The optimized build, human simulation, world integration, wildlife and 300/600-human state checks passed. The earlier 50 exports still passed their fixture checks. Timings under concurrent load are unsuitable for performance comparisons.

**Travel experiment proposed after the placement trial.** Keep the twelve-founder compact and grouped runs as paired references. Trace where compatible adults live and their route length, hunger, fatigue and current task at invitation and during travel. Test choosing a nearer reachable meeting site and a time when both adults can complete the trip. Retain two actual greetings, the checks for food and housing at the destination, and the current ancestry and care rules. Compare completed visits, new local pairs and multi-pair litters on all ten seeds. Pay particular attention to `delta` and `harvest`, and check for regressions in `171`, `animals-mainland` and `winter`.

### Phase 4 follow-up · Village travel and departure timing

**Decision on 13 December 2026.** Keep `families=routes` experimental. Under both twelve-founder layouts the number of viable worlds fell from four to one. The new rules produced shorter trips and a higher move rate per invitation. Too few invitations went out to sustain the previous number of moves. Keep the four-founder gameplay default and the two twelve-founder `families=meetings` references. Leave GA disconnected and the Phase 5 validation seeds unused.

**Design.** The [comparison](../tests/fixtures/population-non-ga-v4-routes/README.md) uses the same ten 256 × 256 worlds at 60 Hz for 7,200 seconds under each of four configurations. Starting human profiles, coordinates and initial animal entries matched within each layout. The [travel policy](../agents/humans/HumanExchange.cs) checks for potential visits every three seconds. The reference checks every ten seconds. It invites two adults only when both are idle, roaming or between tasks. Only discretionary activity can be interrupted.

The stockpile and entrances to completed, unreserved shelters with room are potential meeting sites. The planner minimizes the time until both can be there. It estimates the remaining step, walking distance including diagonals, speed, fatigue and hunger while waiting for the slower traveler. It leaves one second for a group scan. The estimate covers arrival, so another encounter may still be necessary to earn a second greeting. Neither greetings nor movement are granted automatically. The 18-step stockpile access check, 45-second invitation, ancestry, safety, care, food and housing requirements remain in effect.

| Ten worlds per column | Compact reference | Compact routes | Grouped reference | Grouped routes |
|---|---:|---:|---:|---:|
| Invitations | 471 | 58 | 492 | 65 |
| Mean guest route at invitation, steps | 11.1 | 6.6 | 10.7 | 6.7 |
| Shelter meetings scheduled | 0 | 39 | 0 | 40 |
| Guest arrivals | 181 (38.4%) | 48 (82.8%) | 207 (42.1%) | 59 (90.8%) |
| Met host at site | 140 | 48 | 163 | 58 |
| Moves | 66 (14.0%) | 37 (63.8%) | 86 (17.5%) | 42 (64.6%) |
| New feasible guest–host pairs | 63 | 36 | 82 | 40 |
| Distinct feasible pairs, all residents | 275 | 200 | 313 | 209 |
| Births | 599 | 431 | 695 | 467 |
| Litters with multiple feasible pairs | 68/395 (17.2%) | 55/284 (19.4%) | 66/445 (14.8%) | 52/317 (16.4%) |
| Maximum depth | 8 | 8 | 8 | 7 |
| Survivors | 196 | 73 | 253 | 61 |
| Births in the last 756 seconds | 49 | 7 | 66 | 4 |
| Compatible same-village pairs at the end | 32 | 12 | 52 | 3 |
| Pairs ready at final check | 0 | 0 | 0 | 0 |
| Viable worlds | 4/10 | 1/10 | 4/10 | 1/10 |

**What changed in transit.** Across the two layouts, the [visit records](../tests/fixtures/population-non-ga-v4-routes/visits.csv) show 79 of 123 experimental invitations used a shelter entrance. For those same invitations, guests were an average of 6.8 steps from the chosen entrance and 9.2 steps from the stockpile. The entrance shortened the guest's route in 65 cases. Other invitations could favor the host's arrival time. Across all invitations, 79 of 123 led to moves, compared with 152 of 963 under the reference rules. The total number of moves fell by 73.

In the grouped reference, at least one person was occupied at the start of 423 of 492 invitations. Of 285 visits with no recorded arrival, 269 recorded the guest at or above both the hunger and fatigue thresholds during the visit, sometimes at different times. These are overlapping observations. The trial changed site choice, departure checks, scan frequency and interruption of roaming together, so it cannot attribute the viability loss to any one change.

**Where opportunities were lost.** [Adult locations](../tests/fixtures/population-non-ga-v4-routes/locations.csv) distinguish same-village pairs from people who would have to travel. The [per-seed table](../tests/fixtures/population-non-ga-v4-routes/summary.csv) keeps all extinct and nonviable worlds.

- **Grouped `delta`.** At midpoint, all 64 compatible pairs in the reference lived in different villages. Only three pairs had either person within the initial 18-tile radius of the other stockpile. The seven guests invited in the second half were all working at invitation, with routes of 12–17 steps. None arrived. Under the new rule the single second-half invitation led to a move. Across the whole run, both rules produced three arrivals and two moves. The two survivors could not form a compatible pair.
- **Grouped `harvest`.** Invitations fell from 53 to seven, moves from eight to four and new feasible guest–host pairs from eight to three. None of the three later invitations led to a move. The world remained nonviable.
- **Regressions.** The compact trial lost viability on `171`, `animals-mainland` and `winter`. Only `kinfield` stayed viable. The grouped trial gained viability on `animals-mainland` but lost it on `kinfield`, `0`, `42` and `orchard`. A higher percentage of multi-pair litters in both layouts came with fewer such litters in absolute terms.

**Verification.** All 40 runs passed lifecycle, census and housing checks, with no over-capacity litters. The 20 reference runs reproduced their earlier ledgers, profiles, construction, family checks and visit outcomes. Five experimental runs matched full observer-on/off replays for events and human profiles. These covered grouped `delta` and `harvest`, plus compact `171`, `animals-mainland` and `winter`. The [controlled tests](../tests/HumanFamilyChecks.cs) covered an alternate entrance, two separate encounters, a closed or unreachable shortcut, rest, hunger, fatigue, expiry, and lost beds or food. The build, human simulation, world integration, wildlife and 300/600-human state checks passed, as did 60 earlier fixture checks. Concurrent runs do not establish performance parity.

**Next experiment before Phase 5.** Isolate the meeting site change. Keep the reference ten-second invitation schedule and allow work to finish under the original rules. Compare stockpile-only visits against choosing the nearer feasible destination site without requiring both travelers to be idle at invitation. Track invitations, completed moves, new feasible pairs, [where the last alternative disappears](../tests/fixtures/population-non-ga-v4-routes/constraints.csv), and end-of-run viability. Revisit departure timing separately if that comparison preserves enough opportunities.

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
