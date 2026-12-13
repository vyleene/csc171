# Kinfield chat handoff

Temporary snapshot · 13 December 2026 · branch `master` · HEAD `7075b87`

Kinfield is a Godot 4.7.2 .NET simulation. Humans use Utility AI for decisions, form villages, take jobs, raise children and age. The project goal in this chat was to sustain enough generations and eligible parent choices to study a genetic algorithm (GA).

**Current state.** Eight founders and village jobs are the gameplay defaults. GA is implemented and opt-in through **World Settings → Trait system → GA**. Non-GA is selected by default. The most recent discussion was about the fitness function. No change to fitness was requested. The user asked for this handoff so another chat can continue.

## Decisions and evidence

1. **Stabilize reproduction.** The historical four-founder reference at `3fc6501` had 0/10 reproductively viable worlds at two hours. Maximum lineage depth was two. Only 9/67 litters had multiple eligible pairs. Old age accounted for 136 of 137 human deaths. Kinship, dependent limits, housing and proximity frequently blocked births. The evidence did not isolate a shortage of animals or crops as the cause of hunger.
2. **Scale village work.** Adults specialize as hunter/forager, crop farmer, livestock keeper, resource gatherer or builder. Staffing adjusts as membership changes. Ten adults target 2/3/1/2/2 in that order. Adults can cover other trades and haul supplies. Urgent needs and dependent care take priority. See `agents/humans/VillageJobs.cs` and `README.md`.
3. **Set eight founders as the default.** The user chose four female and four male founders after quick comparisons. Commit `23a34c5` contains the stabilization work. Preserve the existing family safeguards and keep comparisons reproducible.
4. **Proceed with GA.** The user explicitly moved on to GA before completing the original plan's full validation and freeze. Commit `7075b87` (“GA planning”) includes working code, settings, tests and documentation. Long-run validation of the current configuration remains open.

### Village job trials before GA

One simulated hour each on 256 × 256 maps, seeds `42`, `kinfield` and `harvest`. Severe hunger is the share of living human samples with hunger ≥ 0.95, sampled each simulated second and pooled across seeds.

| Founders | Job version | Viable worlds | Mean final population | Severe hunger |
| ---: | --- | ---: | ---: | ---: |
| 4 | Updated | 0/3 | 9.3 | 0.092% |
| 8 | Disabled | 3/3 | 49.7 | 0.284% |
| 8 | Earlier | 2/3 | 49.3 | 0.158% |
| 8 | Updated | 3/3 | 58.7 | 0.128% |

With eight founders, updated jobs improved pooled hunger and final population versus disabled jobs. Hunger increased on `kinfield`, so the effect varied by seed. The local source is `.godot/stability/quick-jobs-173506043/job-versions.csv`. Files under `.godot/` are ignored and may be absent elsewhere.

## GA mechanics and fitness

Each new world keeps its mode for its lifetime. The settings path is `ui/world_settings.gd` → `ui/world_setup.gd` → `ui/main.gd` → `world/chunks/WorldChunks.cs` → `world/entities/WorldHumans.cs` → `HumanEnvironment` → `HumanFamilies`. Both threaded and fallback generation use the setting. The original two-argument `Generate` defaults to Non-GA.

The GA operates at ordinary village births with overlapping generations. In `agents/humans/HumanGenetics.cs` and `agents/humans/HumanFamilies.cs` the current fitness function is

```text
fitness(person) = 1 + (health_fraction + (1 - hunger) + (1 - fatigue)) / 3
weight(pair)    = (fitness(mother) + fitness(father)) / 2
P(pair)         = weight(pair) / sum(weights of eligible pairs in this village)
```

Inputs range from 0 to 1 and contribute equally. Fitness ranges from 1 to 2 in theory. Selection pressure is modest because eligible adults already need health ≥ 0.75, fatigue < 0.60 and hunger < 0.60 (< 0.68 in villages of four or fewer). Existing checks also cover threats, ancestry, bonds, distance, dependents, cooldowns, beds, homes and birth tiles. One eligible pair wins automatically. With multiple candidates GA uses a weighted random draw. Each village can have at most one litter per check.

Fitness measures current condition. Job output, lifetime hunger, resource efficiency and offspring survival were discussed as possible future measures. None are currently scored.

- Each of 12 attributes comes independently from either parent with equal probability. Each has a 5% chance of a ±1–10 point adjustment, clamped to 0–100.
- Each named trait or opposing pair inherits one parent's state, including absence. Each has a 2% chance to reroll from a fresh profile using the child's attributes. A reroll can leave the state unchanged.
- Founders and manually placed humans always get fresh profiles. Children start with fresh skills, memories and inventory. Jobs are assigned by the village. Selection and inheritance randomness are separated from placement and behavior.

## GA smoke test

Seed `42`, 256 × 256, eight founders, jobs enabled, 1,800 simulated seconds at 60 Hz. Only A and D appear in World Settings.

| Mode | Eligible pair choice | Child profile | Final humans | Multi-choice litters | Severe hunger |
| --- | --- | --- | ---: | ---: | ---: |
| A · `NonGA` | First | Fresh | 35 | 5/17 | 15/38,837 (0.039%) |
| B · `RandomSelection` | Uniform | Fresh | 34 | 4/16 | 24/37,757 (0.064%) |
| C · `Inheritance` | Uniform | Inherited | 34 | 9/19 | 23/36,739 (0.063%) |
| D · `GA` | Fitness weighted | Inherited | 34 | 9/19 | 23/36,739 (0.063%) |

All four reached depth two, had zero human deaths and replayed exactly. A reproduced the pre-change baseline. C and D produced the same event ledger on this seed. A controlled test confirmed weighting can change parent choice. The settings and regression checks passed. **The smoke test does not establish an evolutionary or survival benefit.**

## Where to continue

Read `docs/ga-implementation-plan.md`, `docs/simulation-stabilization-plan.md` and `tests/README.md`. The original stability plan records historical targets. Its initial instruction to defer GA was superseded by the user's decision to proceed.

If evaluating fitness, compare C against D first to isolate weighting. B versus A measures pair ordering, C versus B measures inheritance, and D versus A measures the full gameplay change. Keep seed, size, founder count, jobs, settings and duration matched. Include extinct worlds and single-choice litters. Track hunger, deprivation, viability, lineage diversity, depth, trait frequencies and runtime.

Run from the repo root with PowerShell 7.2+, Godot .NET on PATH as `godot_console`, .NET SDK 10.0.405 and Node 24. These are optional next experiments.

```powershell
pwsh -File tests/regression.ps1
foreach ($mode in 'NonGA','RandomSelection','Inheritance','GA') {
    pwsh -File tests/stability.ps1 -Set Development -Genetics $mode
    if ($LASTEXITCODE) { throw "Failed run for $mode" }
}
```

The launcher enables village jobs and prints each results directory. Direct `EcosystemCheck.tscn` runs need `villageJobs=true` explicitly. Use `node tests/compare.cjs <control-directory> <candidate-directory>` for paired ten-seed sets. Save each `changes.csv` before reusing a candidate directory.

Proposed two-hour targets per ten-seed set are ≥8 viable worlds, maximum depth ≥6, ≥40% of litters with multiple eligible pairs, zero bed overflow and 10/10 exact replays. Viability requires a recent reproductive opportunity within the final 756 seconds and a compatible adult pair remaining in the same village. Reserve held-out validation for fixed parameters and check map sizes and four-hour endurance before claiming stability.
