# Kinfield

Kinfield is a WorldBox-inspired civilization simulator in development, built with Godot and C#. It explores how civilizations emerge from individual decisions. Humans have distinct personalities and aptitudes. The simulation combines Utility AI with finite-state machines (FSMs) for behavior.

## Run locally

1. Install the **.NET edition of Godot 4.7** and the **.NET 10 SDK**. The standard Godot editor cannot run the project's C# scripts.
2. In the Godot Project Manager, import [project.godot](./project.godot) and open the project.
3. Press **F5** to build and run [the main scene](./Main.tscn).

## Explore the world

- **Generate a map:** From the main menu, choose **Play**, then enter a number or phrase as the seed. Pick **Small** (128 × 128), **Default** (256 × 256), or **Large** (512 × 512) tiles and select **Load World**. **Randomize** fills in a seed without loading the world.
- **Reuse a world:** The same seed and size reproduce the same terrain. Each map has one main landmass with coves, bays, and gulfs, sometimes with a nearby islet or a sandy connection to a smaller landform.
- **Inspect the terrain:** Scroll over the map to zoom toward the pointer. Left- or middle-drag to pan when zoomed in. At a distance, the map uses a lightweight overview; zoom in to see individual plants, resources, and animated water.

### World pipeline

Seed → Terrain → Regions → Chunks → Render

- [Terrain](./world/terrain/TerrainKernel.cs) takes only a seed and map size. It shapes the mainland and its coastline, keeps inlets open to the sea without inland lakes, assigns region types, and computes elevation and terraces without loading region assets.
- [Regions](./world/regions/region_catalog.gd) define the tile and prop assets. The [tile planner](./world/regions/RegionTilePlanner.cs) resolves transitions and variants, and the [vegetation generator](./world/regions/vegetation/VegetationKernel.cs) places plants and resources in connected areas of each region type.
- [Chunks](./world/chunks/WorldChunks.cs) package tile and prop plans on demand. The [streamer](./world/chunks/chunks.gd) keeps nearby chunks ready for reuse, and the [renderer](./world/rendering/chunk_renderer.gd) owns the resulting nodes in the [world scene](./world/world.tscn), which the [main scene](./Main.tscn) extends.

## How the simulation works

Each generated map owns a [wildlife simulation](./world/entities/WorldAnimals.cs) that seeds its ground animals and birds from species profiles, terrain, and vegetation. The [world scene](./world/scene.gd) advances wildlife on physics ticks even when chunk streaming is idle.

1. **Utility AI chooses an action.** The [decision layer](./agents/animals/ground/GroundAnimalBehavior.Decisions.cs) builds reachable options and scores them from hunger, fatigue, and danger. The [utility selector](./ai/utility/UtilitySelector.cs) ranks the options, while commitment rules prevent needless switching.
2. **The [FSM](./ai/fsm/StateMachine.cs) executes the action.** The [ground action states](./agents/animals/ground/GroundAnimalBehavior.States.cs) own movement, feeding, rest, and hunt progress. An agent finishes its current safe tile step before switching course.
3. **Agents interact with the world.** The [ground population](./agents/animals/ground/GroundAnimalPopulation.cs) supplies nearby wildlife and shared forage, retires dead animals, and handles births and hatching. C# publishes [snapshots of animal state](./world/entities/AnimalRenderState.cs) to the [GDScript wildlife renderer](./world/entities/rendering/animal_renderer.gd), which owns sprite placement, layering, and animation.

Robins and songbirds use the same Utility AI and FSM primitives with a separate [perch population](./agents/animals/flying/FlyingAnimalPopulation.cs) and [flight controller](./agents/animals/flying/FlyingAnimalMotion.cs). They share the ground animals' physics clock and [life-history rules](./agents/animals/AnimalLife.cs).

### Ecosystem and lifecycle records

Open **Population** during play for live counts by species. **Arrived** counts founders and manually placed entities; **Born** counts live births and successful hatches. Use **Export lifecycle CSV** to save the current world's full history to the Godot user-data folder. The CSV gives each individual a world-local ID and records species, simulation time, tile, age, sex, parent IDs where applicable, and cause of death. An unhatched egg isn't counted as a living individual. Generating a world starts a new ledger, so export first if you want to keep the previous history.

Ground wildlife starts in staggered-age breeding pairs, with founder numbers and natural breeding limits based on available habitat. Deer share one limit across does and stags; incubating eggs reserve a space. Predators stop targeting depleted prey populations, foxes can forage when prey is scarce, and lions remain dependent on hunting. Grazed patches regrow at different rates by biome. Birds breed within the limits of their groves, and human founders start near reachable food where possible. Extinction remains possible; the game doesn't automatically reintroduce lost species.

Villagers can fence a pasture and tame nearby cows, sheep, pigs, or chickens. Livestock graze and breed inside the pasture, and villagers can feed them from their surplus. Villagers harvest mature animals for food while keeping at least one mature animal of each sex when available. Livestock harvests are recorded separately from wild hunts.

In matched 30-minute headless runs at 30 ticks/s, surviving species increased from **10 to 18** on `animals-small` (128²), **6 to 17** on `kinfield` (256²), and **8 to 15** on `animals-mainland` (512²). The small map's final population also fell from **346 to 196** despite starting with more founders.

The [recorded lifecycles](./docs/ecosystem-lifecycle.csv) are separate runs at the normal **60 ticks/s**, with one row per event. IDs are unique within each seed/size run.

| Seed | Map | Species alive / introduced | Individuals alive | Births and hatches | Deaths |
|---|---:|---:|---:|---:|---:|
| `animals-small` | 128² | 18 / 18 | 206 | 437 | 331 |
| `kinfield` | 256² | 18 / 18 | 278 | 461 | 289 |
| `animals-mainland` | 512² | 16 / 16 | 313 | 519 | 306 |

In a longer 60-minute `kinfield` run, 14 of 18 introduced species remained. Black bears, lions, snow foxes, and humans died out in that run, so the 30-minute survival results do not imply a permanent equilibrium.

To replay a run and check the ledger against the live agents:

```sh
dotnet build
godot --headless res://tests/EcosystemCheck.tscn -- seed=kinfield size=256 seconds=1800 hz=60 csv=ecosystem.csv
```

For the [population experiments](./tests/fixtures/population-non-ga-v4/README.md), add `diagnostics=population.json verify=true`. This records profiles, family decisions, construction and moves, then runs the same world again without the observer to check for divergence. The [population plan](./docs/human-population-and-reproduction-plan.md) compares founder counts, housing and family rules. Use `families=meetings` for the [coordinated visit experiment](./tests/fixtures/population-non-ga-v4-meetings/README.md). Gameplay retains `families=exchange`.

To compare [three nearby groups of four founders](./tests/fixtures/population-non-ga-v4-groups/README.md) with one compact start, use `families=meetings founders=12` and choose `layout=groups` or `layout=compact`. These headless options leave the gameplay defaults unchanged.

For the [village travel experiment](./tests/fixtures/population-non-ga-v4-routes/README.md), keep the same twelve founders and layout and switch to `families=routes`. This tests nearer meeting sites and departure timing. Diagnostic JSON includes each traveler's activity, needs and route length, plus adult locations at three checkpoints.

Worlds start with four humans. Settlements can build ahead when a potential family has fewer than three spare beds and the village has enough supplies. Births require three open tiles and at least one spare bed in completed housing. One spare bed permits a single child. Two permit singles and twins in a 5:4 ratio. With three or more, the chances are 50% singles, 40% twins and 10% triplets.

Adults can return to a meeting place during leisure time. A second greeting must happen in a separate encounter. Direct relatives, siblings, aunts or uncles with nieces or nephews, and first cousins cannot form a reproductive pair. An isolated adult can visit another village and move after meeting a compatible resident if food and housing are available. Dependent care and existing households take priority.

### Entity profiles

Each live species has its own file in [world/entities/profiles](./world/entities/profiles). Edit the species’ display name, preferred habitats, adult and juvenile size, or overrides for movement, needs, and lifecycle. Predators such as the [lion](./world/entities/profiles/LionProfile.cs) also declare which species they hunt and their hunt settings. Shared defaults and units are in [EntityProfile.cs](./world/entities/profiles/EntityProfile.cs): durations are in seconds, speeds in tiles per second, and art heights are relative to one tile. Rebuild and regenerate the world to apply changes. Preferred habitat controls spawning, ordinary roaming, and breeding; it does not make blocked terrain walkable.

### Crop care

Adult villagers who volunteer for food work can water growing wheat and pull weeds. Watering advances maturity by up to four seconds. Weeding increases the harvest from two to three portions. Each bonus applies once per planting. Unattended wheat still ripens after 18 seconds. Farmers prefer planting and filling out the first four plots before tending crops when there is room to expand.

![Watering and weeding animations](./docs/farm-work.gif)

### Named traits and attributes

With no placement tool selected, **right-click a human** to see their population ID, maximum HP, named traits, twelve attributes and five learned skills. Hover over a name for its effect. Skill scores refresh every half second while the panel is open. Press **Esc** or right-click empty terrain to close the panel. When placing entities, right-click first cancels placement.

Founders, placed humans and newborns each roll their own [attributes](./agents/humans/HumanAttributes.cs) from a separate seeded random stream. Scores range from 0 to 100, centered on 50 with a standard deviation near 15. Parents pass down no scores. The current system uses no genetic algorithm.

- **Curiosity** encourages exploration and foraging. **Endurance** reduces fatigue from travel and hunting and contributes to leadership stamina.
- **Strength** speeds up physical work. **Intelligence** speeds up axe crafting and influences farming and construction choices.
- **Sociability** affects how quickly greetings build affinity. **Generosity** encourages sharing surplus food and contributing to the stockpile.
- **Courage** favors hunting and taming. **Diligence** favors productive work, including farming and livestock care.
- **Recall** sets how long resource locations stay in memory (90–150 simulation seconds). **Vitality** affects healing when well fed (0.15–0.25 HP per second) after the existing recovery delay.
- **Dexterity** changes the speed of planting, weeding, harvesting and axe crafting by up to 10 percentage points. **Empathy** changes when a villager offers surplus food to neighbors, from 52% hunger at maximum empathy to 68% at minimum. Dependent care keeps its original threshold.

### Named trait rolls

Humans can have **any number of compatible traits**, including none, from a [catalog of 36](./agents/humans/HumanTraits.cs). Each roll starts at 9% for common, 6% for uncommon or 3% for rare. The relevant attribute score or average scales that chance from 0.25× to 1.75×. For example, Strength 90 and Vitality 90 give Big Guy a 9.6% chance when considered. Lucky always uses the neutral chance.

The original 24 traits roll first, followed by the 12 additions below. Each group is shuffled and every compatible trait gets a roll. Opposite traits exclude each other. The same seed and attributes reproduce the same traits. No parent scores, traits or skills are inherited. Long lists scroll within the profile's Traits tab.

Founders keep their original profile sequence. Manual placements and newborns draw their attributes and named traits from [separate random streams](./agents/humans/HumanCharacteristicSeeds.cs). Regenerating the same world resets both streams. A rejected placement or blocked birth consumes no profile draw.

| Traits | Effects |
| --- | --- |
| Big Guy / Tiny | +25% sprite size and +20 HP / −20% size and −15 HP. Both use the same tile footprint. |
| Lightning Fast / Sluggish | +40% / −25% walking, running and pursuit speed. Movement animations match the pace. |
| Iron Body / Frail | −25% predator damage / −25 maximum HP. HP changes add to a base of 100. |
| Glutton / Small Appetite | +35% / −25% hunger growth. |
| Brave / Coward | Can defend at 55% health instead of 65% / flees sooner and avoids fighting. |
| Kindhearted / Greedy | +30% voluntary food sharing priority / −35% sharing and −20% discretionary deposit priority. |
| Workaholic / Lazy | +15% discretionary work priority / −15% work and +15% leisure priority. |
| Adventurous / Homebody | Leisure search reaches 20 steps / searches within five steps and favors the human's assigned home. Family visits have their own range. |
| Tireless | 40% less exertion fatigue. |
| Regenerative | Double normal healing after the recovery delay. |
| Genius | 50% more skill experience. |
| Natural Leader | Adds 0.12 to the leadership score of eligible adults. |
| Green Thumb | 25% faster crop work. |
| Beast Friend | 25% faster livestock handling. |
| Long-Lived | Maximum age increases from 90 to 117 years. |
| Lucky | Successful food, wood or stone gathering has a 20% chance of one extra item if it fits. |

### Additional traits

| Trait | Rarity | Effect |
| --- | --- | --- |
| Second Chance | Rare | Survives the first fatal predator hit at 1 HP after damage reduction. The profile shows when it has been used. |
| Mentor | Rare | Each greeting teaches up to one point of the mentor's strongest skill, capped at the mentor's own level. |
| Storyteller | Uncommon | A greeting gives the listener 8 percentage points of energy. The listener can benefit once every 10 seconds, even in a crowd. |
| Seed Saver | Uncommon | Replants a weeded plot immediately after a successful harvest. The new crop needs fresh care. |
| Rainmaker | Rare | Watering also reaches unclaimed growing crops directly north, south, east and west in the same village. The farmer earns practice once. |
| Berry Nose | Uncommon | Searches up to 26 steps for wild food. The usual search covers 18 steps. |
| Pack Rat | Uncommon | Carries up to 12 food, 12 wood and 5 stone. Exceeding any normal limit (8, 8, 3) increases travel fatigue by 20% until unloaded. |
| Catnapper | Common | Outdoor rests last 1.5 seconds and restore energy 50% faster. Each nap restores less energy overall. |
| Team Player / Lone Wolf | Uncommon | Team Players work 20% faster with another human within three tiles and 10% slower alone. Lone Wolves prefer solitude with the same bonus and penalty reversed. Company is checked when skilled work begins. |
| Living Map | Rare | Shares up to one food, wood and stone location per greeting. The listener remembers how old each sighting is and keeps newer observations. |
| Scatterbrain | Common | Completing an outdoor rest clears resource memories. Shelter sleep preserves them. Threats and blocked paths stay in memory. |

### Learned skills

[Skills](./agents/humans/HumanSkills.cs) start at zero for every human, including newborns. Completing a relevant action earns 2–4 points according to Intelligence and Diligence. A neutral learner earns 3 points. Partial points accumulate. Each skill caps at 100, giving up to 15% faster work in that field. Travel, emergency decisions and pursuit timing stay independent of skill.

| Skill | Practice |
| --- | --- |
| Gathering | Forage for food or collect stone |
| Woodcraft | Gather wood, chop trees or craft axes |
| Farming | Till, plant, water, weed or harvest |
| Construction | Build structures or pastures |
| Husbandry | Tame, feed or harvest livestock |

Work speed bonuses from attributes, traits and skills multiply. A human with Beast Friend and 100 Husbandry handles livestock at 1.25 × 1.15 = 1.4375 times the base rate. Taming gets this bonus once the handler reaches the animal. Farmers also account for their work speed when deciding whether they can water or weed before a crop ripens.

Base attributes adjust eligible task scores by at most 25%. Named traits can further modify discretionary decisions. A fed, rested guardian gives an eligible hungry dependent without food priority over voluntary sharing and optional work. Emergency food and escape rules still apply.

After building, run `godot --headless res://tests/HumanSimulationCheck.tscn` to check human behavior. The [trait checks](./tests/HumanTraitChecks.cs) sample 131,072 seeded humans, report the distribution of trait counts, and test effects in controlled scenarios.

### Human simulation stress test

From the project directory, build the C# assembly and run the headless test scene:

```sh
dotnet build
godot --headless res://tests/HumanStressCheck.tscn
```

The test spawns 300 and 600 humans on the same seeded map. After warmup, it reports mean and 95th-percentile human simulation tick time, managed allocations, and a final-state fingerprint. Wildlife advances between measurements; rendering and world generation are not timed.

To measure the CPU cost of preparing human render state and updating sprites separately, run:

```sh
godot --headless res://tests/HumanStressCheck.tscn -- --render
```

This mode runs the production sprite renderer and checks the sprite count, positions, facing, and animation frames. It does not measure GPU drawing or frame rate.

## Planned development

- Expand human villages into larger civilizations.
- Add a **genetic algorithm** so offspring inherit traits that can vary through recombination and mutation. Over generations, selection can change which traits are common in the population. This is separate from Utility AI, which chooses what an individual agent does in the current step.
