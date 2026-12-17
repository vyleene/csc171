# Kinfield

A civilization simulation where a genetic algorithm shapes human attributes and traits across overlapping generations.

## Multithreading

Terrain generation splits independent height and region calculations across CPU cores. Shoreline sweeps and province growth still run in order.

During play, each physics callback queues 1, 2 or 4 fixed steps. After the HUD and chunk updates, a Godot worker runs the queued steps in order while the main thread draws the last completed snapshot. If the worker is still busy next frame, the scene keeps that snapshot and queues catch-up work. The engine's physics catch-up limit bounds how long the scene defers a join. Live queries acquire the world through the scene; pausing, saving, placement and teardown drain outstanding steps first.

At 128 living humans, groups of pending route searches can use up to eight workers. Each search keeps its own visited cells and parents. If a tree changes walkability, later decisions discard stale searches. Large villages also split trust calculations and family compatibility checks across workers. Claims, elections, births and random draws still run in order. Catch-up physics steps skip redundant sprite updates.

## Saving and testing

For a read-only benchmark of the saved world, run `dotnet build` and then `godot --fixed-fps 60 --disable-vsync --script tests/frametime.gd`. Append `-- "path/to/save"` to use another snapshot. The benchmark restores the saved camera and speed, unpauses in memory, streams the view, warms up for 120 frames and times 900 frames of the world scene without the HUD. It waits for each simulation batch before the next physics callback so slower runs cannot skip presentations. Compare wall-clock percentiles and frames over 16.67 ms on the same machine, and check that tick counts and state hashes match. Add `--headless` before `--script` to exclude GPU rendering.

Save writes a single checksummed world snapshot to `user://world.kinfield`. Continue restores terrain, resources, populations, relationships, current activities, random streams and playback settings directly, without simulating past ticks. New saves use version 29 to preserve temperature exposure. Version 28 loads without accumulated exposure. Versions 19–27 still load without cancer. Saves before version 27 start with no active infections or acquired immunity. Existing births keep their original inheritance records; future births use SBX. For versions 19 and 20, traits are recalculated from genes and yearly counts are reconstructed from available lifetimes. Version 19 lacks some historical dates, so those counts can be incomplete. Versions before 19 lack exclusive partnerships and are incompatible. Run `godot --headless --script tests/snapshot.gd` to check snapshot restoration and subsequent simulation.

After `dotnet build`, run `godot --headless --script tests/threading.gd` to check speed changes, pause, camera tracking, terrain and snapshot consistency. Run `godot --headless --script tests/population_perf.gd` for a 350-person benchmark at 4× speed. It measures simulation time without rendering and checks positions against the serial baseline after 750 frames. It then times the batch containing the first roads (batch ending at tick 8,104) and checks roads and farm gates against the serial layout.

After a Debug build, run `godot --headless --script tests/genetics.gd`. The [genetics checks](tests/GeneticsChecks.cs) exercise trait thresholds and attribute effects, sample 100,000 founder/child pairs and compare tournament outcomes across 5,000 seeds per scenario. The [simulation test](tests/genetics.gd) checks displayed rules, fitness, births, placement and snapshot restoration in a seeded world.

## Human genetics

See the [genetic algorithm](docs/genetic_algorithm.md) for the fitness, selection, crossover and mutation formulas.

Each human has 12 fixed genes in [chromosome order](agents/humans/HumanAttributes.cs), each from 0 to 100 and totaling exactly 600. Founders and placements start with seeded rolls centered on 50. At birth, [bounded simulated binary crossover](agents/humans/HumanGenetics.cs) (SBX, η = 2) uses both parents’ scores for each gene. A fair coin chooses the parent side (anchor); the sampled value may lie outside the parental interval but stays within 0–100. Equal inputs pass through unchanged. After rounding, each gene has a 1/12 chance of a mutation of 1 to 10 points in either direction, clipped to the gene bounds. After rolling or inheriting, corrections are spread evenly over genes with available room, in seeded shuffled order. No additional budget penalty is needed.

The three groups share a single budget. Their totals can vary; there is no 200-point cap per group. The profile and family tree use this inheritance order:

| Group | Genes | What they influence |
|---|---|---|
| Physical | Strength, Endurance, Agility, Vitality | Heavy work and carrying capacity, fatigue, movement and manual work, health and healing |
| Mental | Intelligence, Perception, Memory, Curiosity | Complex work, detection range, retention of locations and hazards, exploration |
| Personality | Courage, Sociability, Empathy, Discipline | Risk tolerance, relationships, caring for others, willingness to work |

Perception determines what people notice, while Memory affects how long they remember it. For example, someone with high Perception and low Memory may spot a distant food source but soon forget its location. Sharing combines Empathy, Sociability and Discipline rather than using a separate cooperation gene.

### Age and environment

Natural lifespan in years is **65 + 0.35 × Vitality + 0.15 × Endurance**, plus 5 years for Long-Lived or minus 5 for Short-Lived. It ranges from 60 to 120 years. Two scores of 50 give 90 years. Adulthood begins at 21; elderhood begins at two-thirds of each person's lifespan. Hunger and predators can still cause earlier death. Hover over age to see both thresholds. Existing saves recalculate them on load.

The [age multipliers](docs/archived/genetics-roadmap.md#age-dependent-performance) apply to work, travel, healing and perception, not inheritance, trait checks or the 600-point budget. Effective Agility replaces the old stage speed penalty. Hunger retains its existing age rates. Hover over age in a profile to compare inherited and effective scores.

| Environment | Effect |
|---|---|
| Tundra | Outdoors, hunger rises 5–25% faster depending on Vitality and Endurance. |
| Mountain | On walkable tiles sharing an edge with a peak, travel costs 10–35% more fatigue depending on Strength, Agility and Endurance. Peaks remain blocked. |
| Forest and birch woods | Resource searches lose four tiles and prey detection loses two. Remembered sites remain available. |
| Savanna | Only half the tile positions can supply human forage. Wildlife ignores this restriction. |
| Beach | Trees yield three wood instead of four. Gathering materials takes 5–25% longer depending on Intelligence and Curiosity. |
| Large village (13+ residents) | Pantry runs target two meals instead of up to four. Care starts below 92% health rather than 85%. Sociability, Empathy and Discipline reduce the extra coordination time. |

Hover over forest, birch woods, savanna or tundra to see the season, temperature and any active drought, famine or cold snap. Each season lasts nine simulation seconds, starting in spring. Forest and birch woods share a temperate climate. Savanna is hotter and tundra colder. Outside the 6–26 °C comfort range, outdoor hunger rises another 0.5% per degree. Cold also limits wild forage.

Summer drought risk is 45% in savanna, 22% in woodlands and 12% in tundra. Drought adds 5 °C, leaves about 45% of forage patches usable and costs one meal per unwatered harvest. Half of droughts lead to autumn famine: about 20% of patches remain usable and harvests lose two meals, even when watered. Wild food limits affect humans and grazing animals alike. Stored meals are safe. The world seed and year determine events, including after loading.

Run `godot --headless --script tests/adaptation.gd -- kinfield valley` after a Debug build for matched 20-year simulations. To isolate one pressure, put e.g. `--pressure=Forest` before the seeds (choices: Tundra, Mountain, Forest, Savanna, Beach, Village, All). Both arms share seasonal food availability and start with identical populations and age effects.

The [experiment](tests/AdaptationChecks.cs) reports exposure time, founder outcomes by trait and starting gene score, and cohort means. Work counts successful positive-value actions. Distinct tiles, time near threats, time visiting and HP lost are proxies for exploration, risk, social commitments and injury. Travel ratios use total distance; home distance uses time with a completed home. Groups overlap. Check exposure and cohort sizes before interpreting differences; a single pair cannot establish adaptation.

### Injury and recovery

Humans and animals are healthy at full HP, hurt above 50%, wounded at 50% or less, and critical at 25% or less. Zero HP is fatal. Below half health, humans and ground animals gradually slow down, to 85% speed at quarter health and approaching 70% near zero. Hover over the HP bar in a human profile to see injury status, movement penalties and recovery.

Combat pauses natural healing for 4–12 seconds based on the fraction of maximum HP lost. A hit worth 25% of maximum HP pauses healing for 8 seconds. A later hit cannot shorten the remaining pause. Medics can still treat living patients during this period.

Humans need hunger below 40% and safety to heal. Moving halves recovery, outdoor rest doubles it, and resting inside a home triples it. At half HP or less, fed humans seek nearby shelter or rest in place. Hunger and danger take priority. Animals recover below 50% hunger and heal twice as fast at rest. Starvation damages HP without restarting the combat delay.

**Disease and immunity.** Outdoors, humans can catch a cold or fever. After four seconds of incubation, symptoms slow movement, drain HP and can spread to others within two tiles. Higher age-adjusted Vitality improves resistance; starvation and exhaustion lower it. Recovery grants three years of immunity to that disease only. Fresh combat wounds can also become infected, independently of contagious illness.

Fed humans seek rest for fever or infected wounds. Rest speeds recovery by 50%. Village treatment clears wound infections and halves remaining symptoms. Hover over the health status in a human profile for resistance, symptoms and immunity timers in simulation seconds.

**Cancer.** At each new year, every living human has a 0.02% (1 in 5,000) chance of developing cancer, regardless of age, shelter or immunity. It is neither contagious nor curable. Movement speed, work rate, attack damage and natural healing decline steadily toward 25% of normal. Unless another cause intervenes, the person dies exactly ten years after diagnosis. Hover over their health status to see the remaining time.

**Temperature exposure.** Continuous outdoor cold becomes fatal after 24 simulation seconds at −10 °C, 15 seconds at −20 °C and 8.5 seconds at −30 °C or below. Each tundra winter has a 2% chance of a cold snap (−34 °C instead of −24 °C). An ordinary nine-second winter is survivable from zero exposure. During a cold snap, humans need a break from the cold or the Cold Adapted trait, which slows buildup by 35%.

Heat becomes fatal after 12 seconds at 35 °C or above, or 8 seconds at 40 °C or above. Heat Adapted slows heat buildup by 20%. Moving between equally hazardous tiles does not reset exposure.

At 25% exposure, heat exhaustion or chills prompt humans to seek a home or milder terrain. At 60%, the condition progresses to heatstroke or hypothermia. Movement slows as exposure rises; 100% is fatal. Mild weather removes 25 percentage points per second, and shelter removes 50. Hover over the health status to see the time left at the current temperature.

### Wolves, weapons and mining

For a health trial, run `godot --headless --script tests/field_trial.gd -- 2282445362 250 --health` after a Debug build. Each row gives the year-end human population and cumulative births, deaths and causes. Death totals use the permanent roster. The final condition counts are distinct people observed at half-second intervals, so a brief condition can be missed and a person can appear in multiple categories. The trial does not use or overwrite a saved world.

Run `godot --headless --script tests/field_trial.gd -- 2282445362 150` after a Debug build for a repeatable 256×256 world with 22 founders and no placements. The last step is just before the next displayed year. The trial samples every half-second, reports cumulative successful/resolved actions and equipment changes, and never overwrites a save. A resolved action is not necessarily a hit or kill: an escort can reach a colleague without attacking. Short-lived events between observations or at death can be missed.

Hunters prefer wild stags (7 meals), does (6) and gazelles (5), then rabbits (2). Free-roaming chickens, cattle, sheep and pigs are fallback prey. When taming or pasture construction is available, workers favor that over hunting livestock unless hunger is urgent. Penned animals are managed separately and predators are never hunted for food.

Wolves inhabit woodland and tundra. Mature wolves consider humans at 58% hunger even when wildlife is available. Nearby wolves can join a hunt. Only hungry, healthy wolves approach the outer fields; even then they avoid the four-tile core. Wolves retreat from armed groups before contact. Repelled packs withdraw and respect the larger settlement boundary for 45 seconds. Wolves prefer isolated, unarmed prey and avoid groups until 85% hunger. Buildings still protect anyone indoors. New worlds seed wolves; existing saves can add them through animal placement.

Wolves and lions follow distant game trails in short legs, share kills with nearby packmates and can seek distant mates. Well-fed wolves and black bears may have two young if the habitat has space. Wolves can eat forage during shortages. Black bears start near forage where available. Fed predators patrol a home range and defend it at close quarters. Extinction is still possible; there are no automatic respawns.

Only hunter/foragers and resource gatherers make personal combat gear. Hunters with Perception at least as high as Strength make bows (2 wood, unlimited arrows); others and gatherers make spears (1 wood, 1 stone). Unarmed people flee predators. Equipped adults still consider health, fatigue, hunger and fear. Ranged attacks check the intervening terrain. Hover over a job or the followed person's action to see warnings and recovery.

| Weapon | Reach (tiles) | Damage at neutral scores, rested and healthy | Main attributes |
|---|---:|---:|---|
| Sword | 1.5 | 53 | Strength, Agility, Courage |
| Spear | 2.5 | 43 | Strength, Agility, Courage |
| Bow | 4 | 38 | Perception, Agility, Discipline |

Brawny/Delicate adjust melee damage, Observant/Oblivious adjust bow damage, and Nimble/Clumsy affect both. Injury and fatigue reduce damage. Newly spawned wolves have 72 HP, lions 120, black bears 132, brown bears 160 and polar bears 176.

**Before contact:** Sociability and Cooperative/Independent influence which prey and work sites people prefer. Armed foragers can track wild game beyond normal sight using Perception and Memory. A willing hunter can recruit one nearby partner. Escorts follow moving colleagues and can contribute a strike within their own weapon range at a fatigue cost, with one prey claim and one food award. Urgent needs override company preferences.

**During contact:** Lions consider exposed people at 66% hunger; bears prefer wildlife unless desperate. Healthy adult bears can make a short defensive charge at close range; wolves and lions can do so once hungry enough to hunt. A warning charge ends after one strike or four seconds. Manually placed predators enter as adults. Within a village buffer they flee or make one short charge at an exposed resident, depending on nearby defenders. Normal hunts cannot enter protected areas. Humans hold fire against passing predators beyond 1.5 tiles, but can engage a pursuit at full weapon range.

**Warnings and recovery:** Witnesses can warn nearby people. Protective or courageous, empathetic armed adults can follow a call, update their intercept on new sightings and switch to combat on arrival. They must see the predator to strike. A pursued or wounded person may regroup near shelter, avoids hunting temporarily and favors company. Wounds take longer to recover from than close calls; courage, fear and anxiety affect the delay.

Gatherers make a stone pickaxe (1 wood, 2 stone) and work from a neighboring tile. Stone mines copper and iron, copper also mines gold, iron also mines diamond, and diamond is fastest. Each higher tier adds 35% of the base mining rate. Each depleted deposit yields one load, delivered to storage or the smithy.

When local deposits run out, a fed village with a hall can send a gatherer from a depot. Surveys search 34–54 steps according to Perception. An empty settlement's ore can be retrieved from up to 112 steps away; the carrier rechecks that it is still unoccupied before taking one load. Expeditions draw round-trip meals from storage, leave at least four meals behind, rest along the way and physically return their cargo. Death returns equipment to village stock, and upgrades return the replaced tool or weapon for another eligible worker.

A Tier 3 town hall unlocks the Tier 1 blacksmith. Builders need 12 stone, 4 wood and 2 loads of copper or iron in any combination. The village waits for the ore before reserving a lot and spends it when installing the forge, using copper first. Houses and town halls still cost only wood and stone.

The finished workshop converts the seventh adult post into a blacksmith. Only that worker can forge ore at the shop. One copper, iron or diamond load makes the corresponding pickaxe; one iron or a copper plus a gold makes a sword. Workers visit the shop to collect upgrades. Swords replace spears, not bows.

### Occupations and decisions

Villages assign jobs by [attribute aptitude](agents/humans/HumanAttributes.cs), not by inherited professions. Each weighted score runs from 0 to 100. A score of 50 gives normal work speed; each point above or below 50 changes it by 0.5 percentage points.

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

Trees cleared for construction disappear permanently. Other cuts have a 50% chance to leave a stump. A stump sprouts on its own after one year if the tile is free, and the tree matures 50 years after cutting. Roads and buildings do not give neighboring trees decorative protection.

Every three years a village can plant one tree on sparse forest or birch woodland within six tiles beyond its boundary. Adults use farming aptitude, modified by diligence and strategic thinking, to decide whether to plant. They need no axe. New saplings take 50 years to mature. If nobody can plant, the opportunity stays open until a successful planting starts the next three-year interval.

### Fitness and reproduction

The [fitness score](agents/humans/HumanGenetics.cs) weights age (40%, capped at 90 years), lifetime net efficiency (40%), and current condition (20%, geometric mean of health, fullness and energy). Survival to date is used because parents are still alive at selection.

Adults become exclusive partners when they settle together to start an independent family or have their first child together. Only death ends a partnership. The survivor can pair again, and existing children keep their original parents.

[Parent selection](agents/humans/HumanFamilies.cs) uses a probabilistic binary tournament within each village. Bonded adults must be within four tiles of each other and pass the kinship, health, cooldown and housing checks. If no pair qualifies, there is no birth. A sole eligible pair wins automatically. Otherwise, two distinct pairs are drawn uniformly without replacement. Each pair's fitness is the geometric mean of its parents' scores. The fitter pair wins 60% of the time regardless of the gap; ties are 50/50. These odds apply to the two contestants, not the whole village.

Completed production earns one point per resource unit. Services such as building, healing, tending crops and delivering food earn weighted credits; ordinary inventory transfers earn none. Each personal meal costs one point. Net points are divided by observed years plus one to smooth early results. For annual rate **r**, efficiency is **0.5 + 0.5 × r / (4 + |r|)**, so zero net production is neutral and four net points per year score 0.75.

Press **C** to view current residents.

Choose a portrait in the bottom bar, then click the map to place that human or animal. Click the portrait again, right-click, or press **Esc** to cancel placement.

Right-click a human to see their attributes and family tree side by side. Hover over an attribute for its origin. For SBX births, the parent label identifies the sampled side, not an exact copy. Lineage anchor share traces those choices, not fractional genetic contributions. Click any family member to open their profile and rebuild the tree around them, with all relationship labels relative to that person. Use **Back** to revisit earlier profiles with their previous zoom and pan. Closing the window clears this history. The tree shows grandparents, parents, aunts, uncles and first cousins on both sides, plus siblings, direct co-parents and children. Maternal relatives appear on the left and paternal relatives on the right. A relative on both sides appears once. Hover over a child to see both parents' names. Deceased relatives keep a read-only profile with their identity, ancestry, traits and genes, but no active tasks, routes or needs. Hover over their age to see birth and death years and cause of death. The tree opens on the inspected person and their immediate family. Use **−** to reveal extended relatives, **+** to zoom in, and drag to pan without changing the inspected person.

The standalone Evolution panel is no longer part of the HUD. Run `godot --headless --script tests/evolution.gd` to check yearly sampling, lineage statistics and the profile-to-family-tree flow. The [archived roadmap](docs/archived/genetics-roadmap.md#founder-contributions) explains founder contributions.

Run `godot --headless --script tests/genetics.gd` for genetics regression checks. Append `-- --candidates` to include the historical eight-trait proposal. Alternate selection and inheritance rules are debug-only and scoped to the benchmark world; they do not change gameplay defaults or saved inheritance records.

## Human traits

The [catalog](agents/humans/HumanTraits.cs) contains 64 traits in 32 opposing pairs. Both gene thresholds must hold after balancing. A person can express neither side of a pair, but never both. There is no random trait roll, preset job, or direct fitness bonus. Social traits use the existing genes, not a fourth chromosome group.

Right-click a human and hover over a badge for its effect, requirements and opposite. When there are more than eight traits, click the **+N** badge for the full list. Each sheet below is ordered left to right, top to bottom.

The seeded sample of 100,000 founders averaged 3.642 traits per person; 7,295 had none. These are observations, not quotas. Work preferences apply to discretionary decisions, not emergency food priorities.

### Physical traits

![Physical trait icons](assets/ui/hud/traits_1_4x4.svg)

| Trait | Rule | Effect |
|---|---|---|
| Brawny | Strength >= 65 and Endurance >= 55 | Carries 2 extra food, 2 extra wood and 1 extra stone. Heavy work is 10% faster; hunger rises 8% faster. |
| Delicate | Strength <= 35 and Endurance <= 45 | Carries 2 fewer units each of food and wood. Heavy work is 10% slower; hunger rises 8% slower. |
| Nimble | Agility >= 64 and Perception >= 56 | Moves 12% faster and does fine work 10% faster. |
| Clumsy | Agility <= 36 and Perception <= 44 | Moves 12% slower and does fine work 10% slower. |
| Energetic | Endurance >= 65 and Agility >= 55 | Gains 15% less fatigue from activity but gets hungry 6% faster. |
| Lethargic | Endurance <= 35 and Agility <= 45 | Gains 15% more fatigue from activity but gets hungry 15% slower while resting. |
| Robust | Vitality >= 65 and Strength >= 55 | Gains 12 maximum HP and takes 10% less predator damage. |
| Fragile | Vitality <= 35 and Strength <= 45 | Loses 12 maximum HP and takes 10% more predator damage. |
| Fast Healer | Vitality >= 63 and Discipline >= 57 | Heals 35% faster while well fed. |
| Slow Healer | Vitality <= 37 and Discipline <= 43 | Heals 35% slower while well fed. |
| Light Eater | Strength <= 43 and Discipline >= 64 | Gets 20% more relief per meal and waits longer before eating. |
| Gluttonous | Strength >= 57 and Discipline <= 36 | Gets 20% less relief per meal and eats sooner. |
| Cold Adapted | Endurance >= 62 and Vitality <= 41 | Uses 15% less food outdoors in tundra but 15% more in savanna. |
| Heat Adapted | Endurance <= 38 and Vitality >= 59 | Uses 15% less food outdoors in savanna but 15% more in tundra. |
| Long-Lived | Vitality >= 69 and Endurance >= 53 | Adds 5 years to natural lifespan and delays elderhood. |
| Short-Lived | Vitality <= 31 and Endurance <= 47 | Subtracts 5 years from natural lifespan and brings elderhood forward. |

### Mental traits

![Mental trait icons](assets/ui/hud/traits_2_4x4.svg)

| Trait | Rule | Effect |
|---|---|---|
| Ingenious | Intelligence >= 66 and Curiosity >= 54 | Crafts and builds 18% faster. |
| Simple-Minded | Intelligence <= 34 and Curiosity <= 46 | Prefers gathering over crafting and building. |
| Observant | Perception >= 64 and Intelligence >= 55 | Searches 3 steps farther for resources and spots prey 1 tile farther away. |
| Oblivious | Perception <= 36 and Intelligence <= 45 | Searches 3 fewer steps for resources and spots prey 1 tile later. |
| Retentive | Memory >= 65 and Perception >= 55 | Remembers sites, hazards and blocked routes 40% longer. |
| Forgetful | Memory <= 35 and Perception <= 45 | Remembers sites, hazards and blocked routes 30% less time. |
| Inquisitive | Curiosity >= 64 and Perception >= 55 | Strongly favors unexplored areas when roaming. |
| Uncurious | Curiosity <= 36 and Perception <= 45 | Favors familiar areas when roaming. |
| Strategic | Intelligence >= 62 and Memory >= 58 | Prioritizes planting, tending crops and stocking pantries for later. |
| Impulsive | Intelligence <= 38 and Curiosity >= 59 | Prefers immediately available resources over future harvests. |
| Focused | Discipline >= 64 and Memory >= 55 | Favors continuing the last productive activity. |
| Distractible | Discipline <= 36 and Curiosity >= 58 | Favors switching activities instead of repeating work. |
| Adaptable | Perception >= 61 and Memory <= 41 | Switches tasks more readily after an interruption. |
| Rigid | Perception <= 39 and Memory >= 59 | Favors returning to interrupted tasks. |
| Creative | Curiosity >= 61 and Agility >= 56 | Tries different work after a failure. |
| Conventional | Curiosity <= 39 and Agility <= 44 | Prefers the last successful type of work after a failure. |

### Personality traits

![Personality trait icons](assets/ui/hud/traits_3_4x4.svg)

| Trait | Rule | Effect |
|---|---|---|
| Fearless | Courage >= 66 and Perception <= 43 | Tolerates closer wildlife and defends at lower health. |
| Fearful | Courage <= 34 and Perception >= 57 | Avoids confrontation and gives wildlife a wider berth. |
| Diligent | Discipline >= 64 and Endurance >= 55 | Gives optional work 15% higher priority. |
| Lazy | Discipline <= 36 and Endurance <= 45 | Gives optional work 15% less priority and favors leisure. |
| Patient | Discipline >= 62 and Agility <= 41 | Accepts longer journeys to work sites. |
| Impatient | Discipline <= 38 and Agility >= 59 | Prefers nearby work over long trips. |
| Ambitious | Courage >= 64 and Discipline >= 56 | Seeks complex work and gains a leadership advantage. |
| Content | Courage <= 36 and Discipline <= 44 | Prefers routine work and is less likely to lead. |
| Optimistic | Courage >= 63 and Vitality >= 57 | Remains willing to take on work after setbacks. |
| Pessimistic | Courage <= 37 and Vitality <= 43 | Becomes reluctant to work after setbacks. |
| Calm | Courage >= 63 and Memory >= 57 | Stays on task under moderate hunger or fatigue and reacts later to passing threats. |
| Anxious | Courage <= 37 and Memory >= 59 | Rests earlier and reacts sooner to passing threats. |
| Persistent | Discipline >= 63 and Courage <= 42 | Retries failed activities and remembers interrupted gathering goals longer. |
| Easily Discouraged | Discipline <= 37 and Courage >= 58 | Avoids retrying failed activities and drops interrupted gathering goals sooner. |
| Adventurous | Curiosity >= 65 and Courage >= 55 | Explores up to 20 steps even after settling. |
| Homebody | Curiosity <= 35 and Courage <= 45 | Roams at most 5 steps during leisure and favors home. |

### Social traits

![Social trait icons](assets/ui/hud/traits_4_4x4.svg)

| Trait | Rule | Effect |
|---|---|---|
| Extroverted | Sociability >= 65 and Curiosity >= 55 | Looks for social visits every 4 seconds. |
| Introverted | Sociability <= 35 and Curiosity <= 45 | Looks for social visits every 9 seconds. |
| Generous | Empathy >= 64 and Sociability >= 55 | Favors sharing food and depositing supplies. |
| Greedy | Empathy <= 36 and Sociability <= 45 | Favors keeping supplies over voluntary sharing and deposits. |
| Compassionate | Empathy >= 64 and Perception >= 55 | Gives treating wounds and helping hungry neighbors higher priority. |
| Indifferent | Empathy <= 36 and Perception <= 45 | Gives treating wounds and helping hungry neighbors lower priority. |
| Cooperative | Sociability >= 63 and Discipline >= 57 | Prefers work sites with others nearby. |
| Independent | Sociability <= 37 and Intelligence >= 59 | Prefers working away from others. |
| Charismatic | Sociability >= 66 and Courage >= 54 | Gains 25% more trust on first greetings and has a leadership advantage. |
| Awkward | Sociability <= 34 and Courage <= 46 | Gains 25% less trust on first greetings and is less likely to lead. |
| Loyal | Empathy >= 63 and Memory >= 57 | Builds trust faster with familiar people and favors helping friends. |
| Fickle | Empathy <= 37 and Memory <= 43 | Builds trust more slowly with familiar people and favors new contacts. |
| Protective | Courage >= 63 and Empathy >= 57 | More willing to defend when children or vulnerable villagers are nearby. |
| Self-Preserving | Courage <= 37 and Empathy <= 43 | Retreats rather than defending when health is below 85%. |
| Nurturing | Empathy >= 64 and Discipline >= 56 | Offers food to dependents earlier and prioritizes their care. |
| Neglectful | Empathy <= 36 and Discipline <= 44 | Waits longer before offering extra food to dependents. Emergency care still takes priority. |
