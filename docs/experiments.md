# Evaluating Kinfield's Genetic Algorithm

**Proposed paper title:** Application of a Genetic Algorithm for Dynamic Trait Inheritance in an Agent-Based Civilization Simulation

The study evaluates how Kinfield selects parents and passes attributes to offspring. The first experiment checks whether the genetic operators behave as specified. The second tests whether favoring fitter parents changes population fitness. The third examines how mutation affects genetic diversity. Environmental adaptation is an optional extension, not a prerequisite for evaluating the algorithm.

| Experiment | Question | Primary measurement | Status |
|---|---|---|---|
| 1. Operator validation | Do the genetic operators follow their rules? | Observed versus specified rates and constraint violations | Existing automated checks |
| 2. Parent selection | Does favoring fitter pairs change population fitness? | Paired difference in mean fitness at year 150 | Proposed main experiment |
| 3. Mutation rate | How much variation persists at different mutation rates? | Within-generation genetic diversity | Proposed parameter study |

The values below are design settings and theoretical expectations, not measured results.

## 1. Genetic Operator Validation

Use the existing [genetics checks](../tests/GeneticsChecks.cs) to evaluate inheritance over 100,000 offspring and parent selection over 5,000 tournaments per scenario. From the project root, run the following with a Godot .NET installation:

~~~powershell
dotnet build -c Debug
godot --headless --script tests/genetics.gd
~~~

| Measurement | Expected value | Acceptance criterion |
|---|---:|---|
| Paternal source at each gene | 50% | Within 1 percentage point |
| Maternal source at each gene | 50% | Complement of the paternal rate |
| Mutation attempts at each gene | 1/12 ≈ 8.33% | Within 0.5 percentage points |
| Positive steps among mutation attempts | 50% | Within 1 percentage point |
| Fitter pair wins a two-pair tournament | 60% | Within 2.5 percentage points |
| First pair wins when fitness is tied | 50% | Within 2.5 percentage points |
| Final chromosome | 12 integers in [0, 100] totaling 600 | No violations |

Use the recorded parent source and mutation step rather than comparing final scores. Parents may have identical scores, and clipping or budget repair can mask a mutation. Conversely, repair can change a score even when mutation did not occur. Check trait expression against the final balanced scores.

**Report:** Present the theoretical and observed rates side by side, with sample sizes and pass/fail outcomes. Report constraint violations as counts. Passing these checks establishes that the tested rules work as specified, not that they improve gameplay.

## 2. Fitness-Based Selection Versus Random Selection

**Research question:** Does a 60% preference for the fitter pair increase mean population fitness compared with choosing randomly among eligible pairs?

Use the same eligibility checks and draw two distinct eligible pairs uniformly in both conditions. Change only the probability that the fitter contestant wins. At 50%, each eligible pair has the same overall chance of selection. At 60%, a fitter contestant has a modest advantage. In both conditions, ties are fair, a sole eligible pair wins automatically, and no eligible pair means no birth.

| Setting | Random selection (control) | Fitness-based selection (default) |
|---|---:|---:|
| Fitter contestant wins | 50% | 60% |
| Mutation probability per gene | 1/12 | 1/12 |
| Crossover | Uniform | Uniform |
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

**Research question:** How does the per-gene mutation probability affect variation among offspring when the selection rule stays fixed?

Use the same worlds and observation period as Experiment 2. Keep the fitter contestant's win probability at 60%. For a chromosome with 12 genes and independent mutation probability $p$, the expected number of mutation attempts per child is $12p$.

| Configuration | Probability per gene | Expected attempts per child |
|---|---:|---:|
| No mutation | 0 | 0 |
| Low | 1/24 ≈ 4.17% | 0.5 |
| Default | 1/12 ≈ 8.33% | 1 |
| High | 1/6 ≈ 16.67% | 2 |

**Primary outcome:** Measure genetic diversity separately for each genealogical generation, including deceased members. For a generation $g$ containing $n_g$ agents, let $x_{ij}$ be agent $i$'s score for gene $j$ and $\bar{x}_{gj}$ the cohort mean for that gene. Diversity is the average of the 12 population standard deviations:

$$
H_g=\frac{1}{12}\sum_{j=1}^{12}
\sqrt{\frac{1}{n_g}\sum_{i=1}^{n_g}(x_{ij}-\bar{x}_{gj})^2}.
$$

Compare each rate with the default for the same seed and generation. Report cohort sizes and the number of worlds reaching each generation. A missing generation has no estimate. A one-member cohort has zero measured diversity but cannot establish convergence. Use G1 as the starting baseline, not as evidence of a mutation effect.

**Secondary outcomes:** Track mean fitness, yearly trait prevalence among living agents, and newly expressed traits per child. Count a trait as newly expressed when the child has it and neither parent does. Even the no-mutation condition can produce new trait combinations through crossover and budget repair.

**Report:** Plot mean diversity against generation with one line per mutation rate. Show the contributing seed count at each generation. Compare diversity with fitness before drawing conclusions about the default rate; greater variation alone does not establish a better configuration.

## Shared Procedure and Run Budget

1. Run Experiment 1 before collecting population outcomes. Record the source revision, local changes, Godot and .NET versions, configuration, and raw output.
2. Use seeds `ga-01` through `ga-10`. For each seed, regenerate the same 128 × 128 world and verify that founder chromosomes, positions, and starting supplies match across conditions. Keep environmental settings, age effects, trait rules, and the 600-point budget unchanged. Do not add agents or intervene during a run.
3. Sample the living population at the same yearly boundary in every run. At year 150, save cohort summaries, births, deaths, and parent-child records. If a world goes extinct earlier, record the extinction year and keep its population at zero thereafter.
4. Treat each seed as one replicate. Compare conditions within seeds before averaging across seeds. Agents in one world share resources and ancestry, so they are not independent replicates. With ten seeds, present the findings as exploratory and show variation across worlds.

The two population experiments share the default configuration. Reusing those ten runs gives **five distinct configurations and 50 simulations**, rather than 60. If time is limited, prioritize Experiments 1 and 2; the main comparison requires only 20 simulations.

**Implementation status:** The current [selection rule](../agents/humans/HumanFamilies.cs) fixes the fitter-pair probability at 0.60, and the [inheritance routine](../agents/humans/HumanGenetics.cs) fixes mutation at 1/12. Experiments 2 and 3 require configurable rates and a runner that records the outcomes above. The existing [adaptation runner](../tests/adaptation.gd) varies environmental pressure for 20 years; it does not perform these comparisons.
