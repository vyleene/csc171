# Genetics and evolution roadmap

**Status: Phases 1–3 implemented.** Open Evolution with **E** and the family tree with **F**. Phase 3 adds the Lineages tab and tests eight candidates without changing the live catalog. See [age and environment](../README.md#age-and-environment) for the active rules and matched simulation commands.

Kinfield has [12 genes and 32 traits](../README.md#human-genetics), a shared 600-point budget, [60/40 tournament selection](../agents/humans/HumanFamilies.cs), uniform crossover and [mutation](../agents/humans/HumanGenetics.cs). The examples in Phase 1 are illustrative. The checks in Phases 2 and 3 report measured results.

| Phase | Priority | Main question | Work |
|---|---|---|---|
| 1 | Very high | What changed, and how was it inherited? | Live trait prevalence, Evolution panel, family comparisons |
| 2 | High | When does a characteristic help or hurt? | Environmental pressures, trait trade-offs, age effects |
| 3 | Medium | Which lineages and behaviors persist? | Founder tracking, optional behavioral traits |

## Phase 1: Make evolution visible

### Show prevalence in the trait catalog

Show how many living humans express each trait, including traits with no current carriers. Compare that percentage with the original founding population, not a fixed rarity label.

> **Strong · Physical**  
> Strength ≥ 69  
> Living population: 24 of 156 (15.38%)  
> Original founders: 2 of 22 (9.09%)  
> Change: +6.29 percentage points

Use the original founders even after they die. Later placements count toward the living population but not the founder baseline. If either denominator is zero, show “No data” for that percentage and omit the change. Calculate the difference before rounding.

### Add an Evolution panel to the HUD

Keep two views separate: **Population** answers “Who is alive now?” and **Generations** answers “What did each cohort inherit?” A birth, death or placement can change the first view without changing any individual's genes.

| View | Measures | Suggested display |
|---|---|---|
| Population | Living count, latest generation, mean fitness, mean traits per person, share with no traits | Summary with the simulation year |
| Population | Most and least frequent expressed traits, plus traits with zero carriers | Sortable catalog with counts and percentages |
| History | Mean fitness and selected trait prevalence among living humans | Yearly line charts with population size |
| Generations | Cohort size, living count, diversity and all 12 gene means | Generation trends and changes from G1 |

Reuse the [family statistics](../world/entities/WorldHumans.cs): diversity is the mean of the 12 gene-wise population standard deviations. Generation summaries include deceased members, and G1 includes placements. Label this difference from the founder-only baseline. Show cohort sizes beside diversity: one newborn has zero within-cohort variation, which does not establish convergence.

Sample history at a consistent simulation interval rather than per rendered frame. Preserve samples through save and restore. Check that pausing, changing speed or reopening the panel does not duplicate samples.

### Explain inheritance in the family tree

Keep the existing maternal and paternal indicators. Show the inherited value, mutation, clipping, budget adjustment and final score separately. For example, an inherited 82 with a +5 mutation and a −2 budget adjustment ends at 85.

Compare the child's expressed traits with both parents. Mark traits present in neither parent as **newly expressed**, and show which requirement prevented a parental trait from appearing in the child. Do not label a newly expressed trait as a mutation unless the gene record supports that explanation.

For example, [Athletic](../README.md#physical-traits) requires Strength ≥ 58, Agility ≥ 58 and Endurance ≥ 55. A mother with 72/45/60 and a father with 43/70/56 both miss one requirement. A child with 72/70/56 can express Athletic through crossover alone. These are three scores from each chromosome; the remaining nine still share the global budget.

## Phase 2: Make adaptation depend on circumstances

### Environmental selection pressure

Change the cost or difficulty of an action, not the fitness formula. For example, if mountain travel costs more energy, higher Endurance may let villagers make more trips before resting. Measure whether that translates into better health, net contribution and reproductive success. Do not award fitness simply for having high Endurance in a mountain region.

| Environment | Proposed challenge | Attributes to observe |
|---|---|---|
| Tundra | Higher energy costs in the cold | Vitality, Endurance |
| Mountain | More tiring travel | Strength, Agility, Endurance |
| Forest | Shorter sight lines | Perception, Memory |
| Savanna | Longer trips between food sources | Endurance, Perception |
| Beach | Scarce building materials | Intelligence, Curiosity |
| Large village | More deliveries and competing care needs | Sociability, Empathy, Discipline |

These are hypotheses, not predetermined winners. Compare equivalent populations with the pressure enabled and disabled before attributing a change in gene frequencies to adaptation.

### Trait trade-offs

Test both benefits and costs. Some costs already follow from the [existing behaviors](../README.md#human-traits); measure those before adding another penalty.

| Traits | Trade-off to evaluate |
|---|---|
| Strong | More carrying capacity versus greater food needs |
| Swift / Sluggish | Travel time versus fatigue per tile |
| Adventurous / Homebody | Discovery versus exposure to danger and distance from shelter |
| Workaholic / Lazy | Completed work versus time spent resting |
| Outgoing / Reserved | New relationships versus interruptions to work |
| Brave / Coward | Protecting others versus personal injury risk |

### Age-dependent performance

Keep inherited genes and trait checks fixed. Apply age modifiers only when calculating a capability for an action. For example, a child with Strength 90 would use 49.5 for heavy work at a 0.55 multiplier, but still pass on the original 90 before mutation and balancing.

| Attribute | Child | Adult | Elder |
|---|---:|---:|---:|
| Strength | 0.55 | 1.00 | 0.75 |
| Endurance | 0.75 | 1.00 | 0.80 |
| Agility | 0.90 | 1.00 | 0.70 |
| Vitality | 0.85 | 1.00 | 0.75 |
| Intelligence | 0.75 | 1.00 | 1.00 |
| Perception | 0.90 | 1.00 | 0.85 |
| Memory, Curiosity and all personality genes | 1.00 | 1.00 | 1.00 |

These multipliers are used for [action capabilities](../agents/humans/HumanAttributes.cs). Agility replaces the former stage movement penalty; [age-specific hunger rates](../agents/humans/HumanNeeds.cs) still apply once. Effective scores are not rebalanced to 600.

### Phase 2 simulation checks

These are historical results from the [paired experiment](../tests/adaptation.gd), not targets. Each run used 22 identical founders within a pair, five extra starting meals (no longer provided), a 128 × 128 map and 20 years at 30 ticks per second. Values show control → pressure enabled. Age effects and trait costs were active in both runs.

| Seed | Pressure | Mean founder net contribution | G2 size | G2 diversity |
|---|---|---:|---:|---:|
| kinfield | All | 31.07 → 34.70 | 15 → 12 | 13.46 → 12.78 |
| valley | All | 33.52 → 31.55 | 6 → 7 | 12.40 → 12.63 |
| grassland2 | Savanna only | 32.61 → 30.05 | 8 → 8 | 12.79 → 12.76 |

All founders survived with full health at the endpoint. The first two seeds moved in opposite directions for births and net contribution. These small cohorts do not establish adaptation. The third pair isolates forage spacing: use `godot --headless --script tests/adaptation.gd -- --pressure=Savanna grassland2` to reproduce it.

## Phase 3: Track lineages and test new behaviors

### Founder contributions

Report living descendants separately from inherited gene share. A person can descend from a founder without retaining any of that founder's 12 gene sources.

Trace each living person's gene back through the recorded parent choices at that position. Divide each founder's attributed positions by 12 times the living population. Count placements as separate origins. Mutations and budget adjustments change values, so describe this as **gene-source share**, not the percentage of unchanged DNA. Count each descendant once per founder even when multiple family paths connect them.

Track lost lineages, concentration of parenthood and population bottlenecks alongside diversity. A popular surname alone is not evidence of genetic dominance.

**Evolution → Lineages** derives the report from the saved roster, crossover masks and yearly samples. The living origin contributes its own 12 positions but is not its own descendant. A line is lost when the origin and all descendants are dead. A line can lose its last gene source before it loses its last descendant.

The panel reports diversity across living people and the largest percentage fall from a prior annual population peak to a later annual low. Shorter dips between samples are not recorded. For all births, including deceased children, let each parent's share be their number of children divided by twice the number of births. The effective parent count is one divided by the sum of the squared shares. It equals the actual parent count for equal contributions and falls as parenthood concentrates. It is not an estimate of effective population size.

### Candidate traits

Keep the current 32 until a candidate produces a distinct, observable decision or performance difference. Test each proposed rule against existing traits, including opposites, and measure its frequency before adoption.

| Candidate | Category | Proposed rule | Behavior to test |
|---|---|---|---|
| Resilient | Physical | Vitality ≥ 70, Discipline ≥ 60 | Maintains productivity under moderate fatigue |
| Clumsy | Physical | Agility ≤ 30, Perception ≤ 45 | Takes longer on precision tasks |
| Strategic | Mental | Intelligence ≥ 70, Memory ≥ 65 | Plans for future shortages |
| Distracted | Mental | Curiosity ≥ 70, Discipline ≤ 35 | Switches away from optional tasks more readily |
| Cautious | Personality | Perception ≥ 65, Courage ≤ 40 | Avoids routes near remembered danger |
| Reckless | Personality | Courage ≥ 70, Perception ≤ 35 | Gives less weight to environmental risk |
| Independent | Personality | Intelligence ≥ 65, Sociability ≤ 35 | Prefers meeting personal needs without village support |
| Dependable | Personality | Discipline ≥ 70, Empathy ≥ 60 | Prioritizes unfinished village responsibilities |

### Phase 3 checks

Run `godot --headless --script tests/genetics.gd` after a Debug build. The [candidate checks](../tests/GeneticsChecks.Candidates.cs) use founder seeds 0–99,999, check both boundaries of each rule, and compare matches with all 32 traits and their opposites. Overlap is the fraction of candidate carriers who also express the listed trait. The last column compares the same threshold chromosome with just the prototype effect off and on, in a controlled scenario.

| Candidate | Frequency | Largest overlap | Control → prototype |
|---|---:|---|---|
| Resilient | 1.818% | Workaholic 631/1,818 | Rest → gather wood at 65% fatigue |
| Clumsy | 2.810% | Sluggish 100% | Crafting took 32 → 40 ticks |
| Strategic | 1.057% | Reserved 191/1,057 | Roam → gather before hunger crosses the threshold |
| Distracted | 1.727% | Adventurous 100% | Continue gathering wood → switch to roaming |
| Cautious | 4.732% | Observant 3,055/4,732 | Closest approach to remembered danger: 5.00 → 6.32 tiles |
| Reckless | 1.762% | Brave 100% | Closest approach: 5.00 → 2.83 tiles |
| Independent | 3.036% | Reserved 1,980/3,036 | Withdraw shared food → gather personally |
| Dependable | 1.736% | Workaholic 100% | Gather → resume construction |

These fixtures demonstrate possible differences, not how often they would matter in a full world. Clumsy, Distracted, Reckless and Dependable are subsets of existing traits. Adding them would stack effects on those carriers. No candidate is enabled in normal play.
