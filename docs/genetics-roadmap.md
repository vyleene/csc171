# Genetics and evolution roadmap

**Status: proposed.** Start by making evolution visible. Then use the same measurements to test whether changes to the environment and behavior improve survival without erasing variation.

Kinfield already has [12 genes and 32 traits](../README.md#human-genetics), a shared 600-point budget, [60/40 tournament selection](../agents/humans/HumanFamilies.cs), uniform crossover and [mutation](../agents/humans/HumanGenetics.cs). The family tree already shows parental gene sources, generation averages and diversity. The proposals below build on that baseline. Example values are illustrative, not simulation results.

| Phase | Priority | Main question | Proposed work |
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

These are starting values for gameplay tests. Account for [existing age effects](../agents/humans/HumanNeeds.cs) on movement and hunger to avoid applying the same disadvantage twice. Do not rebalance effective scores to 600.

## Phase 3: Track lineages and test new behaviors

### Founder contributions

Report living descendants separately from inherited gene share. A person can descend from a founder without retaining any of that founder's 12 gene sources.

Trace each living person's gene back through the recorded parent choices at that position. Divide each founder's attributed positions by 12 times the living population. Count placements as separate origins. Mutations and budget adjustments change values, so describe this as **gene-source share**, not the percentage of unchanged DNA. Count each descendant once per founder even when multiple family paths connect them.

Track lost lineages, concentration of parenthood and population bottlenecks alongside diversity. A popular surname alone is not evidence of genetic dominance.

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
