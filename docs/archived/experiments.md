# Evaluating Kinfield's Genetic Algorithm

**Proposed paper title:** Application of a Genetic Algorithm for Dynamic Trait Inheritance in an Agent-Based Civilization Simulation

The study evaluates how Kinfield selects parents and passes attributes to offspring. The first experiment checks whether the genetic operators behave as specified. The second tests whether favoring fitter parents changes population fitness. The third examines how mutation affects genetic diversity. Environmental adaptation is an optional extension, not a prerequisite for evaluating the algorithm.

| Experiment | Question | Primary measurement | Status |
|---|---|---|---|
| 1. Operator validation | Do the genetic operators follow their rules? | Observed versus specified rates and constraint violations | Existing automated checks |
| 2. Parent selection | Does favoring fitter pairs change population fitness? | Paired difference in mean fitness at year 150 | Proposed main experiment |
| 3. Mutation rate | How much variation persists at different mutation rates? | Within-generation genetic diversity | [Completed: 40 worlds](./mutation.md) |
| 4. SBX distribution index | Does changing η preserve more diversity without reducing performance? | Paired G9 retention difference vs η = 10 | [Results](./mutation.md#sbx-distribution-index-sensitivity) |

The values below are design settings and theoretical expectations, not measured results.

## 1. Genetic Operator Validation

Use the existing [genetics checks](../tests/GeneticsChecks.cs) to evaluate inheritance over 100,000 offspring and parent selection over 5,000 tournaments per scenario. From the project root, run the following with a Godot .NET installation:

~~~powershell
dotnet build -c Debug
godot --headless --script tests/genetics.gd
~~~

| Measurement | Expected value | Acceptance criterion |
|---|---:|---|
| Paternal SBX anchor at each gene | 50% | Within 1 percentage point |
| Maternal SBX anchor at each gene | 50% | Complement of the paternal rate |
| Mutation attempts at each gene | 1/12 ≈ 8.33% | Within 0.5 percentage points |
| Positive steps among mutation attempts | 50% | Within 1 percentage point |
| Fitter pair wins a two-pair tournament | 60% | Within 2.5 percentage points |
| First pair wins when fitness is tied | 50% | Within 2.5 percentage points |
| Final chromosome | 12 integers in [0, 100] totaling 600 | No violations |

Use the recorded anchor, pre-mutation SBX score and mutation step rather than comparing final scores. Parents may have identical scores, and clipping or budget repair can mask a mutation. Conversely, repair can change a score even when mutation did not occur. Check trait expression against the final balanced scores.

**Report:** Present the theoretical and observed rates side by side, with sample sizes and pass/fail outcomes. Report constraint violations as counts. Passing these checks establishes that the tested rules work as specified, not that they improve gameplay.

## 2. Fitness-Based Selection Versus Random Selection

**Research question:** Does a 60% preference for the fitter pair increase mean population fitness compared with choosing randomly among eligible pairs?

Use the same eligibility checks and draw two distinct eligible pairs uniformly in both conditions. Change only the probability that the fitter contestant wins. At 50%, each eligible pair has the same overall chance of selection. At 60%, a fitter contestant has a modest advantage. In both conditions, ties are fair, a sole eligible pair wins automatically, and no eligible pair means no birth.

| Setting | Random selection (control) | Fitness-based selection (default) |
|---|---:|---:|
| Fitter contestant wins | 50% | 60% |
| Mutation probability per gene | 1/12 | 1/12 |
| Crossover | Bounded SBX (η = 10) | Bounded SBX (η = 10) |
| Starting population | 22 | 22 |
| Duration | 150 simulated years | 150 simulated years |
| Matched world seeds | 10 | 10 |

**Primary outcome:** At year 150, calculate the mean individual fitness of living agents in each world. For seed $s$, let $F_{s,60}$ and $F_{s,50}$ denote these means under the two selection rules. For $N$ seeds with surviving populations in both conditions, calculate

$$
D_s=F_{s,60}-F_{s,50},\qquad
\bar{D}=\frac{1}{N}\sum_{s=1}^{N}D_s.
$$

A positive difference favors fitness-based selection. Report the individual paired differences, their mean, and the number of complete pairs. If no pairs survive in both conditions, report the comparison as unavailable.

**Secondary outcomes:** Record yearly population size, mean age, and mean fitness. At the end of each run, report genetic diversity by generation, mean direct children per founder including childless founders, and the fraction of worlds with at least one survivor. Record how often two or more pairs qualify: if most births have only one eligible pair, the selection rules have little opportunity to differ.

Fitness includes age, so a higher mean may reflect an older population rather than better inherited attributes. Interpret fitness alongside age, births, and survival. Retain extinct worlds in survival and population counts; an empty world has zero residents but no defined mean fitness.

**Report:** Plot yearly mean fitness and population size by condition. Show the number of surviving worlds contributing to each fitness estimate. Include a paired dot plot or table of the year-150 outcomes for all ten seeds.

## 3. Mutation Rate and Genetic Diversity

The separate [mutation magnitude study](./mutation.md#mutation-magnitude-at-a-fixed-112-rate) compared five step caps across 50 worlds with the rate held at 1/12.

**Research question:** How does the per-gene mutation probability affect variation among offspring when the selection rule stays fixed?

**[Completed study and raw data](./mutation.md).** Four rates × ten matched seeds (`ga-01` through `ga-10`) × 250 years = **40 worlds, 10,000 simulated years**. The protocol below used fresh SBX controls and retained the year-150 checkpoint for Experiment 2.

Hold fixed: 128 × 128 worlds, 22 founders, current 64 traits and attribute-dependent lifespans, bounded SBX (η = 10) for all 12 genes, 60/40 binary tournaments, geometric pair fitness, and the [40/40/20 baseline](./fitness.md) with the fixed 90-year reference. Keep signed 1–10 point steps, clipping to 0–100 and 600-point repair unchanged. Only the per-gene probability $p$ varies; the expected number of attempts per child is $12p$.

| Configuration | Probability per gene | Expected attempts per child |
|---|---:|---:|
| No mutation | 0 | 0 |
| Low | 1/24 ≈ 4.17% | 0.5 |
| Default | 1/12 ≈ 8.33% | 1 |
| High | 1/6 ≈ 16.67% | 2 |

**Run preparation**

1. Add a debug-only per-world rate override. First replay the default without changing any random draws. The existing mutation branch consumes extra random numbers on a hit, so simply changing the rate also changes later anchor draws and budget shuffling. For a controlled sensitivity test, precompute the default draw schedule for each birth seed, retain its anchor bits, mutation uniforms, default steps and repair state, and use a separate seeded stream for any extra steps at the higher rate. This keeps the default replay exact and nests lower-rate attempts within higher rates for identical parents and seeds. Actual matings may still diverge over time.
2. With 100,000 fixed parent pairs per rate, check the observed attempt rate, sign balance, step bounds, clipped values, budget and deterministic replay. Require no attempts at zero. For matched inputs verify identical pre-mutation SBX scores across rates. Record attempts, nonzero changes after clipping, and repair adjustments separately.
3. Use the [fitness runner](../tests/fitness.gd) as the starting point. Advance 270,000 fixed steps at 30 Hz per world. Log births and deaths, yearly population and trait counts, and 25-year cohort and fitness checkpoints. Verify identical founders and initial worlds within each seed. Record extinctions rather than silently dropping them.

**Primary outcome:** Measure genetic diversity separately for each genealogical generation, including deceased members. For a generation $g$ containing $n_g$ agents, let $x_{ij}$ be agent $i$'s score for gene $j$ and $\bar{x}_{gj}$ the cohort mean for that gene. Diversity is the average of the 12 population standard deviations:

$$
H_g=\frac{1}{12}\sum_{j=1}^{12}
\sqrt{\frac{1}{n_g}\sum_{i=1}^{n_g}(x_{ij}-\bar{x}_{gj})^2}.
$$

**Primary comparison:** At year 250 compute G9 retention, $100 H_9/H_1$, separately for each world. G9 was well populated across the [history experiments](./fitness.md). Compare each rate with 1/12 within seed in percentage points, then report the ten paired differences, their mean, median and paired 95% interval. Report all available G9 results and repeat with pairs having at least 30 G9 members in both worlds. Report cohort sizes and missing pairs. Do not replace missing cohorts with zero or select a different generation after seeing results. Show G1–G10 trajectories as secondary evidence.

**Secondary outcomes:** Track mean fitness, yearly trait prevalence among living agents, and newly expressed traits per child. Count a trait as newly expressed when the child has it and neither parent does. Even the no-mutation condition can produce new trait combinations through crossover and budget repair.

**Decision:** Plot mean diversity by generation and show the contributing seed count. Compare survival, births, living population, common fitness averaged over years 150–250, and net output per adult-year alongside retention. Keep 1/12 if gains are seed-dependent or accompanied by poorer survival or sustained productivity. Confirm promising alternatives on fresh seeds before switching. Test mutation magnitude separately, not in this sweep.

## 4. SBX distribution index sensitivity

**[Completed sweep](./mutation.md#sbx-distribution-index-sensitivity).** The protocol below compares five bounded SBX settings at a fixed mutation rate and magnitude. The primary question is whether changing η improves G9 diversity retention over η = 10. A secondary question is how much crossover variation survives integer rounding and the 600-point repair.

| η | Power (η + 1) | Purpose |
|---:|---:|---|
| 2 | 3 | Test broad sampling, including excursions outside the parental interval |
| 5 | 6 | Test moderate broadening |
| 10 | 11 | Reproduce the gameplay default |
| 20 | 21 | Test tighter sampling near the selected parent |
| 50 | 51 | Check how often rounding produces exact parental scores |

These are expected sampling behaviors, not predicted population rankings. Lower η allows larger deviations in either direction. Bounds can limit outward steps, and higher η is not identical to uniform crossover. Keep both parent scores, the chosen anchor and the rounded SBX output separate from the final score.

### Matched design

Run **50 worlds**: five settings × `ga-01` through `ga-10`, 250 years each (12,500 simulated years). Regenerate every control. Match 128 × 128 terrain, 22 founder chromosomes, positions and supplies within each seed. Use 270,000 steps per world at 30 Hz. Keep the current lifespan model, 64 traits, environmental settings, 60/40 binary tournament, geometric pair score and [40/40/20 fitness](./fitness.md) with the fixed 90-year reference.

Apply SBX to all 12 genes with the same bounds, rounding and repair. Keep mutation at 1/12 per gene with signed uniform steps of 1–10. The [20-point result](./mutation.md) is promising, but adopting it in only some runs would confound the comparison. Do not change gameplay settings during the sweep.

### Implementation and checks before running

1. Add a debug-only per-world η override to the [inheritance path](../agents/humans/HumanGenetics.cs). Replace the fixed power 11 with η + 1 in both the boundary correction and inverse transform. Keep the current random streams and draw order. Extend the [mutation runner](../tests/mutation.gd) and [summary checker](../tests/measure_mutation.gd) to record and validate η under distinct filenames.
2. Replay 100,000 identical synthetic parent pairs and birth seeds at each η. Verify unchanged anchor masks, mutation locations, signs, sizes and repair shuffle for matched inputs. Assert equal parental scores pass through unchanged before mutation, bounded integer outputs, deterministic replay and final totals of 600. Compare η = 10 bit-for-bit against the current operator. Check both bounds, equal parents and reflected inputs.
3. For unequal parental scores, report mean absolute distance from the selected anchor, fraction rounding to either parent, fraction outside the parental interval, and frequency of scores at 0 or 100 **before mutation**. Report mean absolute budget correction separately. Stratify by parental gap (1–5, 6–20, 21+) so similar parents do not mask the effect of η.
4. Check the ten η = 10 worlds against the [archived 10-point controls](./mutation-magnitude-data.zip) for yearly outcomes, cohort summaries and year-150 parent links. Investigate mismatches before pooling results. If the simulation has changed, document the revision and use fresh matched controls rather than mixing versions.

### Outcomes and decision

- **Primary:** At year 250, compute G9 retention as 100 × G9 diversity / G1 diversity using the definition in Experiment 3. For each alternative, subtract the control within seed. Report all paired differences in percentage points, mean, median, paired 95% t interval and higher/equal/lower counts. Include all available G9 pairs; repeat for cohorts with at least 30 members on both sides. Report missing cohorts and extinctions explicitly. Do not switch generations after seeing results.
- **Secondary:** Plot mean G1–G10 diversity with contributing world counts. Record annual living population, fitness and trait prevalence, 25-year cohort summaries, births, deaths, survival, newly expressed traits per birth, mean common fitness over years 150–250 and net output per adult-year over the final 100 years. Use the same definitions as the mutation study.
- **Decision:** Treat the four comparisons as exploratory, not four independent confirmations. Retain η = 10 if gains depend on a few seeds, disappear in the cohort-size check or come with poorer survival or sustained productivity. Shortlist at most one alternative with a positive mean and median retention difference and gains in a majority of paired seeds. If several qualify, prefer the largest median gain and report the trade-offs.
- **Optional confirmation, not part of the 50 runs:** On ten fresh seeds (`ga-11`–`ga-20`), cross η = 10 and the shortlisted η with mutation caps of 10 and 20 (40 worlds). Compare the η effect at each cap and the within-seed difference between those effects. If no η is shortlisted, compare only the two caps at η = 10 (20 worlds). Confirm on fresh seeds before changing defaults.

## Shared Procedure and Run Budget for Experiments 2–3

1. Run Experiment 1 before collecting population outcomes. Record the source revision, local changes, Godot and .NET versions, configuration, and raw output.
2. Use seeds `ga-01` through `ga-10`. For each seed, regenerate the same 128 × 128 world and verify that founder chromosomes, positions, and starting supplies match across conditions. Keep environmental settings, age effects, trait rules, and the 600-point budget unchanged. Do not add agents or intervene during a run.
3. Sample the living population at the same yearly boundary in every run. At year 150, save cohort summaries, births, deaths, and parent-child records. Continue the mutation runs to year 250. If a world goes extinct earlier, record the extinction year and keep its population at zero thereafter.
4. Treat each seed as one replicate. Compare conditions within seeds before averaging across seeds. Agents in one world share resources and ancestry, so they are not independent replicates. With ten seeds, present the findings as exploratory and show variation across worlds.

The two population experiments share the default configuration. Reusing the year-150 samples of the ten default mutation runs gives **five distinct configurations and 50 simulations**: 40 runs of 250 years and ten random-selection controls of 150 years.

**Implementation status:** The [selection rule](../agents/humans/HumanFamilies.cs) defaults to 0.60. The [debug runner](../tests/diversity.gd) supports 50–100% in ten-point increments. The [250-year SBX pilot](./selection.md) used three matched seeds, not the ten-seed design in Experiment 2. The [mutation runner](../tests/mutation.gd) varies rates only in debug worlds; gameplay remains at 1/12. The [adaptation runner](../tests/adaptation.gd) varies environmental pressure separately.
