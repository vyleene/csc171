# Kinfield

A civilization simulation where a genetic algorithm shapes human traits across overlapping generations.

## Multithreading

Terrain generation splits independent height and region calculations across CPU cores. Shoreline sweeps and province growth still run in order.

During play, each physics callback queues 1, 2 or 4 fixed steps. After the HUD and chunk updates, a Godot worker runs the queued steps in order while the main thread draws the last completed snapshot. If the worker is still busy next frame, the scene keeps that snapshot and queues catch-up work. The engine's physics catch-up limit bounds how long the scene defers a join. Live queries acquire the world through the scene; pausing, saving, placement and teardown drain outstanding steps first.

At 128 living humans, groups of pending route searches can use up to eight workers. Each search keeps its own visited cells and parents. If a tree changes walkability, later decisions discard stale searches. Large villages also split trust calculations and family compatibility checks across workers. Claims, elections, births and random draws still run in order. Catch-up physics steps skip redundant sprite updates.

## Saving and testing

For a read-only benchmark of the saved world, run `dotnet build` and then `godot --fixed-fps 60 --disable-vsync --script tests/frametime.gd`. Append `-- "path/to/save"` to use another snapshot. The benchmark restores the saved camera and speed, unpauses in memory, streams the view, warms up for 120 frames and times 900 frames of the world scene without the HUD. It waits for each simulation batch before the next physics callback so slower runs cannot skip presentations. Compare wall-clock percentiles and frames over 16.67 ms on the same machine, and check that tick counts and state hashes match. Add `--headless` before `--script` to exclude GPU rendering.

Save writes a single checksummed world snapshot to `user://world.kinfield`. Continue restores terrain, resources, populations, relationships, current activities, random streams and playback settings directly, without simulating past ticks. New saves use version 20. Version 19 saves still load; older versions lack exclusive partnerships and are incompatible. Dates not recorded for people already deceased in version 19 appear as unknown. Run `godot --headless --script tests/snapshot.gd` to check snapshot restoration and subsequent simulation.

After `dotnet build`, run `godot --headless --script tests/threading.gd` to check speed changes, pause, camera tracking, terrain and snapshot consistency. Run `godot --headless --script tests/population_perf.gd` for a 350-person benchmark at 4× speed. It measures simulation time without rendering and checks positions against the serial baseline after 750 frames. It then times the batch containing the first roads (batch ending at tick 6,584) and checks roads and farm gates against the serial layout.

After a Debug build, run `godot --headless --script tests/genetics.gd`. The [genetics checks](tests/GeneticsChecks.cs) exercise all trait thresholds and attribute effects, sample 100,000 founder/child pairs and compare tournament outcomes across 5,000 seeds per scenario. The [simulation test](tests/genetics.gd) checks displayed rules, fitness, births, placement and snapshot restoration in a seeded world.

## Human genetics

For proposed changes, see the [genetics and evolution roadmap](docs/genetics-roadmap.md). This section describes the current simulation.

Each human has 12 fixed genes in [chromosome order](agents/humans/HumanAttributes.cs), each from 0 to 100 and totaling exactly 600. Founders and placements start with seeded rolls centered on 50. At birth each gene independently comes from either parent with equal probability and has a 1/12 chance of a mutation of 1 to 10 points in either direction, clipped to the gene bounds. After rolling or inheriting, corrections are spread evenly over genes with available room, in seeded shuffled order. No additional budget penalty is needed.

The three groups share a single budget. Their totals can vary; there is no 200-point cap per group. The profile and family tree use this inheritance order:

| Group | Genes | What they influence |
|---|---|---|
| Physical | Strength, Endurance, Agility, Vitality | Heavy work and carrying capacity, fatigue, movement and manual work, health and healing |
| Mental | Intelligence, Perception, Memory, Curiosity | Complex work, detection range, retention of locations and hazards, exploration |
| Personality | Courage, Sociability, Empathy, Discipline | Risk tolerance, relationships, caring for others, willingness to work |

Perception determines what people notice, while Memory affects how long they remember it. For example, someone with high Perception and low Memory may spot a distant food source but soon forget its location. Sharing combines Empathy, Sociability and Discipline rather than using a separate cooperation gene.

### Age and environment

The [age multipliers](docs/genetics-roadmap.md#age-dependent-performance) apply to work, travel, healing and perception, not inheritance, trait checks or the 600-point budget. Effective Agility replaces the old stage speed penalty. Hunger retains its existing age rates. Hover over age in a profile to compare inherited and effective scores.

| Environment | Effect |
|---|---|
| Tundra | Outdoors, hunger rises 5–25% faster depending on Vitality and Endurance. |
| Mountain | On walkable tiles sharing an edge with a peak, travel costs 10–35% more fatigue depending on Strength, Agility and Endurance. Peaks remain blocked. |
| Forest and birch woods | Resource searches lose four tiles and prey detection loses two. Remembered sites remain available. |
| Savanna | Only half the tile positions can supply human forage. Wildlife still grazes normally. |
| Beach | Trees yield three wood instead of four. Gathering materials takes 5–25% longer depending on Intelligence and Curiosity. |
| Large village (13+ residents) | Pantry runs target two meals instead of up to four. Care starts below 92% health rather than 85%. Sociability, Empathy and Discipline reduce the extra coordination time. |

Run `godot --headless --script tests/adaptation.gd -- kinfield valley` after a Debug build for matched 20-year simulations. To isolate one pressure, put e.g. `--pressure=Forest` before the seeds (choices: Tundra, Mountain, Forest, Savanna, Beach, Village, All). The control disables environmental effects only. Both arms use identical starting populations, age effects and trait trade-offs.

The [experiment](tests/AdaptationChecks.cs) reports exposure time, founder outcomes by trait and starting gene score, and cohort means. Work counts successful positive-value actions. Distinct tiles, time near threats, time visiting and HP lost are proxies for exploration, risk, social commitments and injury. Travel ratios use total distance; home distance uses time with a completed home. Groups overlap. Check exposure and cohort sizes before interpreting differences; a single pair cannot establish adaptation.

### Occupations and decisions

Villages assign jobs by [attribute aptitude](agents/humans/HumanAttributes.cs), not by inherited professions. Each weighted score runs from 0 to 100. A score of 50 gives normal work speed; each point above or below 50 changes it by 0.5 percentage points before trait modifiers.

| Work | Aptitude |
|---|---|
| Foraging | 35% Perception, 25% Memory, 20% Agility, 20% Courage |
| Farming | 40% Discipline, 30% Endurance, 30% Agility |
| Livestock | 40% Empathy, 30% Discipline, 30% Courage |
| Materials | 30% Strength, 25% Endurance, 25% Perception, 20% Memory |
| Construction | 40% Strength, 35% Intelligence, 25% Discipline |
| Provisioning and hauling | 40% Endurance, 30% Empathy, 30% Discipline |
| Medicine | 40% Intelligence, 30% Empathy, 30% Perception |

Hunters and gatherers share a post. Hunting speed uses the mean of Perception, Agility and Courage; crafting uses Intelligence and Agility equally. Leadership elections weigh Sociability, Intelligence and Courage alongside performance, trust and village needs.

Farmers choose between tasks based on needs, village demand and available plots. Watering affects one plot. Harvesting leaves tilled soil, even after weeding. A farmer may choose to replant immediately, but planting remains a separate timed action that competes with delivering the harvest.

### Fitness and reproduction

The [fitness score](agents/humans/HumanGenetics.cs) weights age (40%, capped at 90 years), lifetime net efficiency (40%), and current condition (20%, geometric mean of health, fullness and energy). Survival to date is used because parents are still alive at selection.

Adults become exclusive partners when they settle together to start an independent family or have their first child together. Only death ends a partnership. The survivor can pair again, and existing children keep their original parents.

[Parent selection](agents/humans/HumanFamilies.cs) uses a probabilistic binary tournament within each village. Bonded adults must be within four tiles of each other and pass the kinship, health, cooldown and housing checks. If no pair qualifies, there is no birth. A sole eligible pair wins automatically. Otherwise, two distinct pairs are drawn uniformly without replacement. Each pair's fitness is the geometric mean of its parents' scores. The fitter pair wins 60% of the time regardless of the gap; ties are 50/50. These odds apply to the two contestants, not the whole village.

Completed production earns one point per resource unit. Services such as building, healing, tending crops and delivering food earn weighted credits; ordinary inventory transfers earn none. Each personal meal costs one point. Net points are divided by observed years plus one to smooth early results. For annual rate **r**, efficiency is **0.5 + 0.5 × r / (4 + |r|)**, so zero net production is neutral and four net points per year score 0.75.

Press **C** to view current residents.

Choose a portrait in the bottom bar, then click the map to place that human or animal. Click the portrait again, right-click, or press **Esc** to cancel placement.

Right-click a human to see their attributes and family tree side by side. Hover over a trait badge for its requirements and effects, or an attribute for its origin. Clicking a blood relative updates the profile and highlight without moving the tree. Clicking someone unrelated by blood to the tree's root opens their own family tree instead. Partner cards show the other parents of children and later descendants. Hover over a child to see both parents' names. Deceased relatives keep a read-only profile with their identity, ancestry, traits and genes, but no active tasks, routes or needs. Hover over their age to see birth and death years and cause of death. Use **+** and **−** to zoom, and drag to pan without changing the inspected person.

The standalone Evolution panel is no longer part of the HUD. Run `godot --headless --script tests/evolution.gd` to check yearly sampling, lineage statistics and the profile-to-family-tree flow. The [roadmap](docs/genetics-roadmap.md#founder-contributions) explains founder contributions and the eight experimental candidates.

## Human traits

A human expresses every rule satisfied by their final genes. Opposite rules cannot overlap. Physical, Mental and Personality describe what a trait affects. Frequency depends on the population's genes, not a fixed label or a random roll. The [trait catalog](agents/humans/HumanTraits.cs) defines 32 traits. Each rule below requires every listed condition.

### Physical traits

| Trait | Rule | Effect |
|---|---|---|
| Strong | Strength >= 69 | Carries 2 extra food, 2 extra wood and 1 extra stone. Gains hunger 8% faster. |
| Weak | Strength <= 31 | Has a smaller build and carries 2 fewer units each of food and wood. |
| Swift | Agility >= 69 | Moves 20% faster but gains 10% more fatigue per tile. |
| Sluggish | Agility <= 31 | Moves 15% slower but gains 10% less fatigue per tile. |
| Tireless | Endurance >= 85 | Uses 30% less energy for travel and exertion. |
| Frail | Vitality <= 31 | Reduces maximum health by 15 HP. |
| Iron Body | Vitality >= 74 and Endurance >= 65 | Takes 25% less damage from predators. |
| Long-Lived | Vitality >= 85 | Can live to 117 years instead of 90. |
| Athletic | Strength >= 58 and Agility >= 58 and Endurance >= 55 | Uses 15% less energy when walking. |
| Hardy | Vitality >= 65 and Endurance >= 60 | Heals 50% faster while well fed. |

### Mental traits

| Trait | Rule | Effect |
|---|---|---|
| Genius | Intelligence >= 85 | Crafts and builds 20% faster. |
| Observant | Perception >= 69 | Searches 3 steps farther for resources. |
| Oblivious | Perception <= 31 | Searches 3 fewer steps for resources. |
| Photographic Memory | Memory >= 85 | Remembers resource sites 50% longer. |
| Forgetful | Memory <= 31 | Remembers resource sites 30% less time. |
| Adventurous | Curiosity >= 69 | Explores up to 20 steps during leisure, even after settling. |
| Homebody | Curiosity <= 31 | Roams up to 5 steps during leisure and favors home. |
| Resourceful | Intelligence >= 65 and Perception >= 60 | Gathers food, wood and stone 15% faster. |
| Methodical | Intelligence >= 65 and Discipline >= 60 | Crafts, builds, plants and treats wounds 10% faster. |
| Keen Senses | Perception >= 70 and Memory >= 55 | Spots prey 1 tile farther away and reacts to passing predators half a tile sooner. |

### Personality traits

| Trait | Rule | Effect |
|---|---|---|
| Brave | Courage >= 69 | Can defend at 55% health rather than 65% as an adult. |
| Coward | Courage <= 31 | Avoids fighting and reacts to passing predators a tile sooner as an adult. |
| Kindhearted | Empathy >= 69 | Gives voluntary food offers 30% higher priority. |
| Selfish | Empathy <= 31 | Reduces voluntary food offer priority by 35% and routine stockpile deposit priority by 20%. |
| Workaholic | Discipline >= 69 | Prioritizes optional work 15% more while fed and rested. |
| Lazy | Discipline <= 31 | Prioritizes optional work 15% less while fed and rested and leisure roaming 15% more. |
| Outgoing | Sociability >= 69 | Seeks social visits every 4 seconds and gains 30% more trust on first greetings. |
| Reserved | Sociability <= 31 | Checks for visits every 8 seconds. Gains 20% less trust on first greetings and 30% more thereafter. |
| Team Player | Sociability >= 65 and Empathy >= 60 | Prefers shared work sites. Works 20% faster with someone within 3 tiles and 10% slower alone. |
| Lone Wolf | Sociability <= 35 and Courage >= 60 | Prefers quiet work sites. Works 20% faster alone and 10% slower with someone within 3 tiles. |
| Natural Leader | Sociability >= 70 and Intelligence >= 60 and Courage >= 55 | Adds 0.12 to the village leadership score. |
| Compassionate | Empathy >= 65 and Discipline >= 60 | Gives treating wounded villagers 25% higher priority. |
