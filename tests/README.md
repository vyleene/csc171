# Kinfield headless stability checks

Run from the project root in PowerShell 7.2 or later. Use Godot 4.7.2 .NET with `godot_console` on PATH, .NET SDK 10.0.405 and Node 24. On a fresh checkout, run `dotnet build -c Debug -p:Optimize=true` and `godot_console --headless --import` once to populate the local asset cache.

| Purpose | Command |
| --- | --- |
| One two-hour seed, with full replay | `pwsh -File tests/stability.ps1 -Seed kinfield` |
| Same world with GA enabled | `pwsh -File tests/stability.ps1 -Seed kinfield -Genetics GA` |
| Four modes with replay and comparison, 1,800 simulated seconds | `pwsh -File tests/ga.ps1 -Set Smoke -Seed 42` |
| Original and tuned fitness weighting on ten development seeds, 1,800 simulated seconds | `pwsh -File tests/ga.ps1 -Set Tuning` |
| Four matched development sets with replay and comparison | `pwsh -File tests/ga.ps1 -Set Development` |
| Ten development seeds and both map checks, verified against every reference field | `pwsh -File tests/stability.ps1 -Set Reference` |
| Eight compact founders (gameplay default) | `pwsh -File tests/stability.ps1 -Set Development` |
| Four compact founders with current jobs | `pwsh -File tests/stability.ps1 -Set Development -Founders 4` |
| Twelve compact founders | `pwsh -File tests/stability.ps1 -Set Development -Founders 12` |
| World Settings, HUD controls and navigation, saving and continuing, family tree, genetics, family, housing, trait, characteristic, speed and wildlife checks | `pwsh -File tests/regression.ps1` |
| Include three sequential fresh stress and settled village processes | `pwsh -File tests/regression.ps1 -Benchmark` |
| Check matching founders and compute per-seed changes | `node tests/compare.cjs <control-directory> <candidate-directory>` |

The launcher builds optimized Debug and prints a new directory under `.godot/stability/`. Keep benchmarks isolated from other simulations. Adjust `-Jobs` to limit concurrent worlds. The reference test fails on a different lifecycle digest or any changed summary field. A completed experiment can fail the viability gates. Check `thresholds.json` for each independent ten-seed set. A failed execution leaves its log and available traces in the same directory.

Pass the same founder count, family policy and layout to `-Set Sizes`, `-Set Endurance` (four hours), or `-Set Validation`. Reserve validation until settings and thresholds are frozen. For the layout comparison run twelve founders with `-Families meetings` for both `-Layout compact` and `-Layout groups`. The historical `routes` policy also changes timing and departure behavior, so comparing it with `meetings` does not isolate meeting location.

Village jobs are enabled in normal gameplay and in the PowerShell runner. The Reference set automatically uses the historical shared food slot, uniform practice gains, no Hunting practice and no Diplomacy gains from holding office. Add `-LegacyWork` to reproduce earlier founder and housing experiments. `-Jobs` controls only how many simulations run in parallel. For direct EcosystemCheck scene invocations, pass `villageJobs=true` to use the new system. Construction snapshots include residents, adult counts by primary job, total farm plots, growing crops and ripe crops.

The village job regression runs 30 adults and 30 elders for 240 simulated seconds with only crops and 84 starting meals. It checks harvest output, severe hunger, survival and food conservation. The fixture uses a fixed 0.1-second step. Generated worlds use the usual 60 Hz step and include wild food, livestock, families and terrain.

For distribution checks, compare `PantryMealsDelivered` (meals delivered by runners) with `PantryFood` (total food in homes at each construction snapshot). `SevereHunger` breaks down person-seconds at or above 95% hunger by life stage, action and whether the resident’s village had food in its shared store. `Stocked` does not guarantee that the resident could reach storage.

The Reference set and `-LegacyWork` also select the earlier 36-trait rules. Direct scene runs use 48 traits unless you pass `legacyTraits=true`. The regression suite checks both save versions, the chance distribution over 131,072 profiles, opposing pairs, high-bit inheritance, and all 48 catalog icons in Godot.

The `JobSamples` array in each diagnostic JSON groups adult person-seconds by primary `Job` and claimed `Task`, including travel to the work site. A null task means no village claim at that sample. To measure specialization, divide seconds where job and task match by all claimed seconds excluding shared `Hauling`. Check hunger and construction times alongside this share. `ServiceSeconds` breaks out time spent fetching provisions, stocking pantries, treating wounds, collecting eggs and milking cows. The regression suite checks roster changes, transfers, care interruptions, both livestock products and all 16 cells of each new SVG sheet through the Godot renderers.

The [GA implementation plan](../docs/ga-implementation-plan.md) describes the four experiment modes and the historical `LinearGA` control. The default is `NonGA`. The reference set requires this mode. For direct scene runs pass `genetics=GA` and `villageJobs=true` to match the GA option in World Settings. Each diagnostic JSON records the selected mode in `Genetics`. The shared `CharacteristicVersion` identifies the seed streams used by all modes.

## Comparing genetic modes

`ga.ps1` runs the modes sequentially. Each observer enumerates eligible pairs and predicts the parents from a separate copy of the selection stream. It checks the prediction against the birth ledger. The JSON `Selections` array records the parents, pair count, selection probability, pair fitness and mean eligible fitness for each litter. A null draw means the decision required no random choice.

The last directory contains `ga-inputs.json` with the source paths. To regenerate the four-mode reports from current traces, run `node tests/ga-report.cjs <NonGA-dir> <RandomSelection-dir> <Inheritance-dir> <GA-dir>`. The report checks matching configurations, builds, founders, arrival locations and placement profiles.

The tuning set runs only `LinearGA` and `GA`. Regenerate these reports with `node tests/ga-report.cjs <LinearGA-dir> <GA-dir>`. The additional `ga-weights.csv` uses the original candidate scores and draw for each litter with a choice. Gain is expected pair fitness under each rule minus the uniform mean. Effective share is `1 / (pair count × sum of squared probabilities)`, with 1 for uniform selection. The last two columns flag changes from a uniform draw on those same candidates. The other reports use each simulation's actual births.

- `ga-worlds.csv` includes every world. Hunger share is the fraction of living samples with severe hunger. Choice share is the fraction of litters with multiple eligible pairs. Fitness advantage is the mean selected pair fitness minus the eligible mean within each multiple-choice litter, averaged equally across those litters. A blank means no observations. Replay seconds measure elapsed time in the simulation loop with family observers off. Use an isolated machine with fixed concurrency for timing comparisons.
- `ga-changes.csv` gives candidate minus control by seed for pair ordering, inheritance, fitness weighting and the overall GA effect. Share changes use fractions, so 0.01 means one percentage point.
- `ga-cohorts.csv` separates all profiles at each depth from those alive at the end. Each founder column counts people descended from that founder in initial roster order, including the founder at depth zero. One person can represent several lines. Attribute columns give means and population standard deviations. Named traits give carrier fractions. Empty survivor cohorts retain a zero count and blank statistics.

## Reading the data

Each trace is named by map width and zero-based index in the manifest. The lifecycle CSV is UTF-8 without a BOM and uses CRLF. Each JSON includes starting profiles, an isolated placement probe, village construction, invitations and visitor travel, and every family decision. The runner regenerates the world between the placement probe and the natural run and again before replay. Exhaustive pair enumeration uses the gameplay test for eligibility and never commits a birth. Replay compares every ordered event and profile.

- `summary.csv` follows the supplied reference. The columns from AdultPairs to FeasiblePairs count the first stage at which zero pairs remain. FeasiblePairs in this table means blocked tiles. Passed counts successful litters. The raw JSON instead records how many pairs remain after each stage. Last birth is rounded to the nearest second. Extinction is the first whole-second census with no survivors. afterFounders and recent count children, while descendantOnly and multiple count litters.
- `opportunities.csv` counts distinct pairs per barrier. A pair can encounter several barriers at different times. Post-founder checks count distinct decision times with at least one living human. onlyApart includes compatible adults without a shared settlement. First feasibility following a move is a temporal association.
- `milestones.csv` uses snapshots at 1,404, 3,600 and 7,200 seconds, plus 14,400 for endurance. Ready is a read-only query at the snapshot. Each founder with at least one living descendant counts once.
- `adults.csv` reports delays in simulated seconds from observed adulthood. Encounters and homes are sampled once per second, including existing greetings or assignments at adulthood. Blank values indicate an unobserved milestone. First child is taken from the ledger.
- `jobs.csv` summarizes `JobSamples` for each seed and primary job. The columns give seconds spent on the primary trade, covering another trade, hauling and without a claim. The file appears only when the run includes employed adults.
- `intervals.csv` reports births, deaths, living and hungry person-seconds per half hour. Alive and retained dead are end-of-interval counts. Endurance logs include group and family phase timing on replay, excluding observer scans, and managed heap samples. Heap samples include the harness.
- `changes.csv` is candidate minus control. Compare food pressure as hungry samples divided by living samples for each run. Keep zero-birth and extinct worlds in all totals.

See the [acceptance criteria](../docs/simulation-stabilization-plan.md) before promoting any settings.
