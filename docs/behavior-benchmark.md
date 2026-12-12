# Kinfield movement behavior benchmark

**Result:** Agents independently converge on the same tiles and routes. The clearest cases are leisure roaming in dense villages, ground animals selecting the same forage tile, and birds reusing the same perch links. The benchmark did not find a single shared decision controlling these cases. It did reproduce a route tie-break that merges paths even on an open grid.

## Follow-up: implemented changes

Villagers now reserve leisure destinations for the duration of the trip without reserving the tile for unrelated work. Grazers prefer patches with fewer animals already headed there; birds prefer an open perch and avoid immediately reversing a leg when an equally suitable option exists. Both can still take a contested destination if alternatives are scarce. Human travel and ground-animal route states now vary adjacent steps per agent where the swap preserves the destination, travel distance, walkability, and habitat cost.

| Matched scenario and metric | Before | After |
| --- | ---: | ---: |
| Dense village: moving humans sharing any destination | 31.3% | 10.7% |
| Dense village: largest simultaneous target group | 11 (all roaming) | 3 (mixed actions, one roamer) |
| Dense village: recent three-step route reuse | 27.4% | 19.8% |
| Dense village: roaming trips that merged with a recent peer from a different start | 344 / 2,048 | 133 / 1,540 |
| Small map: grazing arrivals that reused a recent peer destination | 558 / 2,217 | 76 / 1,853 |
| Small map: grazing trips that repeated a peer's exact route | 321 / 2,217 | 18 / 1,853 |
| Small map: bird samples sharing a target perch | 25.6% | 1.2% |
| Small map: flight legs repeating a peer's exact perch link | 45.9% | 36.9% |

The dense-city replay again matched exactly. On the open grid, 16 seeded trips with the same start and destination produced six distinct routes of identical length. The forage and perch controls also chose an open alternative while retaining access to the only available destination when there was no alternative.

This reduces simultaneous crowding more consistently than it reduces sequential reuse. Default-map bird target overlap fell from 13.0% to zero sampled overlaps, while repeated links went from 28.6% to 29.7%. Ground wildlife's shared-target rate improved in the small, mainland, and dense-village runs, but rose from 4.8% to 5.4% in the default run. Shared destinations for work, roaming within constrained habitat, and escape routes remain possible. The benchmark does not treat all tile reuse as a defect.

## Baseline world runs

Four headless runs used [Main.tscn](../Main.tscn)'s generated world and normal simulation order, with 36,000 ticks per run (10 simulated minutes at 60 Hz). Three used normal founders. The fourth added 56 villagers near the first founder using the existing stress-test placement helper. The dense run produced exactly the same result on replay.

| Seed / population | Group | Moving agents sharing a target | Agents sharing a tile | Recent three-step route reuse | Largest same-target group |
| --- | --- | ---: | ---: | ---: | --- |
| `animals-small`, 128² | Humans | 2.8% | 2.6% | 5.1% | 2 (deposit and flee) |
| | Ground wildlife | 18.9% | 19.9% | 21.7% | 12 grazing |
| | Birds | 25.6% | 15.6% | — | 5 flying |
| `kinfield`, 256² | Humans | 0.0% | 1.2% | 3.1% | 1 |
| | Ground wildlife | 4.8% | 7.2% | 8.9% | 4 fleeing |
| | Birds | 13.0% | 4.3% | — | 4 flying |
| `animals-mainland`, 512² | Humans | 4.7% | 6.4% | 7.3% | 2 roaming |
| | Ground wildlife | 3.5% | 4.7% | 6.5% | 5 roaming |
| | Birds | 11.2% | 4.3% | — | 4 flying |
| `kinfield`, 256², 60 starting humans | Humans | 31.3% | 32.8% | 27.4% | 11 roaming |
| | Ground wildlife | 4.5% | 7.4% | 8.8% | 4 fleeing |
| | Birds | 13.0% | 4.3% | — | 4 flying |

The two snapshot percentages use agent-samples taken once per simulated second. For example, 8,614 of 27,531 moving human samples in the dense run had another human aiming at the same tile. Occupancy uses positions, includes stationary agents, and excludes indoor humans and airborne birds. Route reuse counts each traversed sequence of three adjacent steps (four tiles) if a different agent in the same group traversed the same directed sequence in the previous 10 seconds, regardless of their destination. Steps separated by more than five seconds do not form a sequence.

## Baseline causes of overlap

**1. Human leisure roaming is the clearest crowding issue.** At 9:03 in the dense run, 11 humans targeted `(-3, -1)` under `Roam`. Their three village hubs were `(-3, 1)` (3), `(-4, 0)` (7), and `(-4, -2)` (1), all within two tiles of that target. The [leisure rule](../agents/humans/HumanAgent.Decisions.cs#L132) centers local roaming on the village's first completed home's access tile, or its stockpile. It checks [traffic](../agents/humans/HumanEnvironment.cs#L177), but that tracks occupied tiles and immediate next steps, not downstream destinations. Of the 2,048 completed roaming trips, 1,571 reached a tile another roamer had reached in the preceding 30 seconds, 242 repeated an entire route, and 344 merged onto the same last three steps from a different start.

**2. Grazing chooses shared targets without reserving them.** At 8:21 on `animals-small`, five does and seven stags targeted forage at `(19, 0)`. The [graze decision](../agents/animals/ground/GroundAnimalBehavior.Decisions.cs#L39) searches for available forage; [consumption](../agents/animals/ground/GroundAnimalBehavior.States.cs#L175) happens after travel and feeding, so multiple animals can commit before a patch is consumed. On an open grid with equal-cost forage at `(0, -3)` and `(0, 3)`, the production search chose `(0, -3)` from both `(-1, 0)` and `(1, 0)`. In the live small-map run, 558 of 2,217 completed grazing trips shared a recent destination, 321 repeated an entire route, and 65 merged from different starts. This is separate from intentional herding: the [production population tick](../agents/animals/ground/GroundAnimalPopulation.cs#L216) does not supply a herd target. Ground roaming also showed convergence: on default `kinfield`, 562 of 1,208 completed `Roam` trips reused a recent destination and 132 merged from different starts. The `Roam` label includes return-to-habitat trips.

**3. Birds reuse perch links.** On `animals-small`, 3,378 of 7,355 completed legs (45.9%) repeated another bird's exact origin and target within 30 seconds; the other normal maps were 22.1% and 28.6%. At 9:04, five robins targeted `(-49, 19)`. [Flight selection](../agents/animals/flying/FlyingAnimalMotion.cs#L63) originally ranked aligned and preferred-length legs without checking whether the target was occupied or already targeted. Shared groves are expected; several birds aiming for the same perch or repeatedly flying the same link is the narrower issue. Identical perch endpoints do not imply identical flight curves.

**4. The route solver adds convergence on top of destination choice.** [Human reachability](../agents/humans/HumanReachability.cs#L58) keeps the first parent found for each tile. The [shared neighbor order](../agents/animals/ground/GroundAnimalNavigation.cs#L20) lists cardinal steps before diagonals, and the unweighted animal search is likewise first-found. In the open-grid control, both solvers sent agents starting at `(0, 0)` and `(0, 1)` through `(5, 0)` and `(5, 1)`, respectively, then merged them onto `(6, 1) → (7, 2) → (8, 3)`. Both had other equally short routes. This demonstrates avoidable merging without implying that every live-map overlap is avoidable; some paths go through a real bottleneck.

**Expected overlap:** Stockpile delivery deliberately targets a shared tile. In the dense run, 177 of 266 deposits reused a recent destination and 52 merged from different starts. [Site claims](../agents/humans/HumanAgent.Actions.cs#L44) serialize access rather than changing the destination. In contrast, none of 499 dense-run human food-gathering arrivals reused another gatherer's destination within 30 seconds. Predator avoidance can also send several prey to the same escape tile; these one-step retreats are not evidence of duplicate long routes. Only one tamed cow was observed, so the livestock sample does not establish how a populated pasture behaves.

## Reproduce

```sh
dotnet build
godot --headless res://tests/BehaviorBenchmark.tscn -- seed=animals-small size=128 seconds=600
godot --headless res://tests/BehaviorBenchmark.tscn -- seed=kinfield size=256 seconds=600
godot --headless res://tests/BehaviorBenchmark.tscn -- seed=animals-mainland size=512 seconds=600
godot --headless res://tests/BehaviorBenchmark.tscn -- seed=kinfield size=256 seconds=600 humans=60
```

The [benchmark](../tests/BehaviorBenchmark.cs) prints `ROUTE_CONTROL` and `BEHAVIOR_RESULT` JSON. It compares each completed trip with the latest arrival of each other agent at that tile in the preceding 30 seconds, within the same group and action. Exact ground routes include the starting tile; merged routes require different starts and the same final three steps. Completed trips exclude abandoned routes and moving hunt/tame targets. Those dynamic movements can still contribute to occupancy and actual three-step reuse. The results are seed- and density-specific; the one-second snapshots can miss brief overlaps.
