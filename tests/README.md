# Kinfield headless stability checks

Run from the project root in PowerShell 7.2 or later. Use Godot 4.7.2 .NET with `godot_console` on PATH, .NET SDK 10.0.405 and Node 24. On a fresh checkout, run `dotnet build -c Debug -p:Optimize=true` and `godot_console --headless --import` once to populate the local asset cache.

| Purpose | Command |
| --- | --- |
| One two-hour seed, with full replay | `pwsh -File tests/stability.ps1 -Seed kinfield` |
| Same world with GA enabled | `pwsh -File tests/stability.ps1 -Seed kinfield -Genetics GA` |
| Ten development seeds and both map checks, verified against every reference field | `pwsh -File tests/stability.ps1 -Set Reference` |
| Eight compact founders (gameplay default) | `pwsh -File tests/stability.ps1 -Set Development` |
| Four compact founders with current jobs | `pwsh -File tests/stability.ps1 -Set Development -Founders 4` |
| Twelve compact founders | `pwsh -File tests/stability.ps1 -Set Development -Founders 12` |
| World Settings, genetics, family, housing, trait, characteristic, speed and wildlife checks | `pwsh -File tests/regression.ps1` |
| Include three sequential fresh stress and settled village processes | `pwsh -File tests/regression.ps1 -Benchmark` |
| Check matching founders and compute per-seed changes | `node tests/compare.cjs <control-directory> <candidate-directory>` |

The launcher builds optimized Debug and prints a new directory under `.godot/stability/`. Keep benchmarks isolated from other simulations. Adjust `-Jobs` to limit concurrent worlds. The reference test fails on a different lifecycle digest or any changed summary field. A completed experiment can fail the viability gates. Check `thresholds.json` for each independent ten-seed set. A failed execution leaves its log and available traces in the same directory.

Pass the same founder count, family policy and layout to `-Set Sizes`, `-Set Endurance` (four hours), or `-Set Validation`. Reserve validation until settings and thresholds are frozen. For the layout comparison run twelve founders with `-Families meetings` for both `-Layout compact` and `-Layout groups`. The historical `routes` policy also changes timing and departure behavior, so comparing it with `meetings` does not isolate meeting location.

Village jobs are enabled in normal gameplay and in the PowerShell runner. The Reference set uses the historical shared food slot automatically. Add `-LegacyWork` to reproduce earlier founder and housing experiments. `-Jobs` controls only how many simulations run in parallel. For direct EcosystemCheck scene invocations, pass `villageJobs=true` to use the new system. Construction snapshots include adult counts by primary job.

The `JobSamples` array in each diagnostic JSON groups adult person-seconds by primary `Job` and claimed `Task`, including travel to the work site. A null task means no village claim at that sample. To measure specialization, divide seconds where job and task match by all claimed seconds excluding shared `Hauling`. Check hunger and construction times alongside this share.

The [GA implementation plan](../docs/ga-implementation-plan.md) describes the four values of `-Genetics`. The default is `NonGA`. The reference set requires this mode. For direct scene runs pass `genetics=GA` and `villageJobs=true` to match the GA option in World Settings. Each diagnostic JSON records the selected mode in `Genetics`. The shared `CharacteristicVersion` identifies the seed streams used by all modes.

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
