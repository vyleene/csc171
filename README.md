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

### Save and continue

Open **Menu** in the lower left to pause the world. **Save game** updates one local save at `user://world.kinfield`. **Main menu** lets you save and return, leave without saving, or go back. Save before closing the game.

On the title screen, **Continue** restores your world, camera, followed person and playback settings. **New world** opens World Settings. Starting a new world keeps the previous save until you confirm replacing it.

Saves record the seed, map size, trait system, simulation steps and successful placements. Continue replays these steps in the background and verifies the population history. Older worlds take longer to restore. Cancelling leaves the save intact. Future changes to simulation rules may make older saves incompatible.

### World controls

Press **F1** or choose **Menu → Controls** for the in-game guide. The upper left shows the world year, elapsed simulation time, seed and trait system. Hover there for the full seed and map size. Gold dots on the overview and minimap mark people outdoors.

| Control | Action |
| --- | --- |
| **Space**, **1**, **2**, **4** | Pause or resume at the previous speed, or run at 1×, 2× or 4×. |
| **WASD**, **+**, **−**, **Home** | Pan, zoom or fit the whole map. |
| **M** | Toggle the minimap. Click or drag on it to move the camera. |
| **G**, **[**, **]** | Find and follow a living human, or cycle through people. Pan to stop following. |
| **I**, **F**, **C** | Inspect the person being followed, open the family tree or open the population ledger. |
| **P** | Choose a species, then click the marked tile or perch to place it. Middle-drag to pan while placing. Right-click or press **Esc** to choose again. |
| **H**, **Esc** | **H** toggles the HUD. **Esc** restores the HUD, cancels a tool, closes a panel or stops following. With none of those active, it opens the game menu. |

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

### Villages and diplomacy

Worlds start with eight unaffiliated adults, four female and four male. Newborns belong to their parents’ village. Humans placed manually join the nearest reachable village within 12 tiles, with extra walking distance allowed inside the village’s building area. Pairs looking to settle also try to join a village they can both reach. New villages and town halls must stay at least 20 tiles from other villages’ founding sites, stockpiles and planned or completed halls. This gives each village a 10-tile building radius.

When adults or elders from two villages greet each other within walking reach, both villages hold a joint election if each has an eligible leader. Each incumbent votes for themselves. Other adults and elders weigh personal trust, local ties, leadership performance and Diplomacy. Ties go to the stronger diplomat, then the higher leadership score, then the lower human ID.

The combined village keeps the more advanced town hall. The other site becomes a local stockpile with access to the shared inventory. Both communities retain their homes, fields, pastures and roads. Unfinished housing projects continue in sequence. The human profile identifies leaders, and hovering over a resident’s age shows their leader’s ID.

Villagers look for a hall site with room for a street in front and homes on both sides. On open ground, they favor houses three tiles apart along shared streets, with four tiles between rows. They leave the center lane open when possible and can use side entrances on cramped terrain. After a merger, housing favors the area where more residents need beds, and nearby builders get first chance at the work.

Farmers prefer starting fields five to seven tiles from the nearest hall or stockpile. Pastures favor the outskirts, with a path to the south gate when the terrain allows.

Once a village grows past 12 residents, farmers aim for one plot per three people, including children and elders. If food falls below one meal per resident and storage has room, other adults can help cover one farming slot per six residents. Their primary jobs stay the same.

In these larger villages, farmers favor nearby planting and weed before watering to secure an extra meal per crop. They can replant where they stand and harvest an adjacent plot before delivering food. When the village meets its food target, farmers keep tending and replanting existing plots and leave ripe crops in the field.

Very hungry villagers in these settlements favor closer food sources, including ripe crops and stored meals. Several villagers can collect or deposit food at the same store at once. Each transfer checks the available food and space on arrival.

Select a villager to see their primary job above their current action. Villages [assign jobs](./agents/humans/VillageJobs.cs) as adults join, grow up, retire, move or die. Skills, attributes and relevant traits help determine who fills an opening. Adults can cover other work when their specialty is unavailable. Eating, resting, avoiding threats and feeding dependents still take priority when urgent.

The table shows staffing when the village has completed housing and a resident needs medical care. Hover over a villager’s job to see its duties.

| Primary job | Duties | 5 adults | 10 adults | 20 adults |
| --- | --- | ---: | ---: | ---: |
| Hunter / Forager | Hunt prey and gather wild food | 1 | 2 | 4 |
| Crop Farmer | Till, plant, water, weed and harvest | 1 | 2 | 4 |
| Livestock Keeper | Establish pastures, tame and feed livestock, collect eggs and milk, harvest surplus animals | 1 | 1 | 2 |
| Resource Gatherer | Collect wood and stone and chop trees | 1 | 1 | 2 |
| Builder | Build and upgrade village structures | 1 | 2 | 4 |
| Provisioner | Restock pantries in occupied homes | 0 | 1 | 2 |
| Medic | Treat wounded villagers | 0 | 1 | 2 |

The sixth post in each group of ten switches from farming to provisioning once a home is complete. Provisioners keep one meal for themselves. In villages of up to 12 people they deliver up to two meals to empty pantries, leaving one meal per resident plus a spare in storage.

Larger villages restock pantries when one meal or less remains. Runners aim to leave one meal per occupant plus a spare, up to four meals. Households with hungry residents and empty pantries get priority, and other adults can help with urgent deliveries. Runners leave one meal per two residents in central storage, rounded up and capped at half the store’s capacity. In all villages, runners also protect the next hall upgrade when its housing requirements are met.

In these larger villages, adults and elders can collect food at 40% hunger, when they would start foraging. Once housing is available, they wait until 65% hunger to take the last meal for themselves. Children without food can collect a meal directly at 60% hunger. Adults prioritize sharing with nearby villagers at 80% hunger who have no food, after feeding their own hungry dependents.

When central reserves run low, adults below 65% hunger favor gathering or harvesting within six tiles. Caregivers fetching food for hungry dependents keep their usual priority. From 65% hunger, residents without food can also collect one spare meal from a home within eight tiles in the same village. They leave the household’s last meal untouched. Residents can still use their own pantry while a visitor or runner is on the way.

The eighth post switches from gathering materials to medicine when a resident falls below 85% health. The village reviews staffing every three simulation seconds during decisions and keeps the medic for 60 seconds after the last observed injury. Medics prioritize the most injured patient they can reach nearby. A treatment restores 10–20 HP depending on Empathy, with 30 seconds between treatments per patient. Hunger and danger can interrupt care.

At six beds a village with a stocked pasture can build a second one for another species. Mature, fed pasture hens and cows produce one batch at a time. Hens need 40 productive seconds for two food units and cows need 55 for three. Hunger, fatigue and danger pause production. Collecting eggs and milk preserves the animal and leaves incubating eggs alone. [Preview the new job animations](./docs/job-sprites.md).

Each trade has its own work slots. A small village keeps one slot open for every unstaffed trade. Specialists favor their own work even when only a few supplies are missing. Berry Nose helps a villager become a forager. Green Thumb, Rainmaker and Seed Saver favor farming, and Beast Friend favors livestock care.

A nearby builder gets first chance at a project if they can leave for the site. Other adults can step in when the builder is busy, tired, hungry or unable to reach it. All trades can deliver supplies. Villagers favor deliveries when food stores fall below one meal per resident or when they carry enough wood or stone to cover that material for the next building stage. Site and prey reservations still prevent duplicate work on a single target.

Settlements can build ahead when a potential family has fewer than three spare beds and the village has enough supplies. Births require three open tiles and at least one spare bed in completed housing. One spare bed permits a single child. Two permit singles and twins in a 5:4 ratio. With three or more, the chances are 50% singles, 40% twins and 10% triplets.

Adults can return to a meeting place during leisure time. A second greeting must happen in a separate encounter. Direct relatives, siblings, aunts or uncles with nieces or nephews, and first cousins cannot form a reproductive pair. An isolated adult can visit another village and move after meeting a compatible resident if food and housing are available. Dependent care and existing households take priority.

### Entity profiles

Each live species has its own file in [world/entities/profiles](./world/entities/profiles). Edit the species’ display name, preferred habitats, adult and juvenile size, or overrides for movement, needs, and lifecycle. Predators such as the [lion](./world/entities/profiles/LionProfile.cs) also declare which species they hunt and their hunt settings. Shared defaults and units are in [EntityProfile.cs](./world/entities/profiles/EntityProfile.cs): durations are in seconds, speeds in tiles per second, and art heights are relative to one tile. Rebuild and regenerate the world to apply changes. Preferred habitat controls spawning, ordinary roaming, and breeding; it does not make blocked terrain walkable.

### Named traits and attributes

With no placement tool selected, hover over a human to see their name. **Right-click a human** to see their profile, maximum HP, named traits, twelve attributes and nine learned skills. Hover over their name for the population ID or a trait or skill for its effect. Skill scores refresh every half second while the panel is open. Press **Esc** or right-click empty terrain to close the panel. When placing entities, right-click first cancels placement.

Choose **World Settings → Trait system** when creating a world. **Non-GA** is the default. The first eligible pair has children with independently rolled attributes and traits. **GA** gives eligible pairs a higher chance when they are healthier, better fed and better rested. Every eligible pair has a chance, and no pair is more than four times as likely to be selected as another. Each child inherits a mix of both parents’ attributes and traits, with occasional mutations. Skills develop through practice in both modes. See the [GA implementation plan](./docs/ga-implementation-plan.md) for the rules and comparison tests.

The eight founders and any humans you place always roll their own [attributes](./agents/humans/HumanAttributes.cs). Fresh scores range from 0 to 100, centered on 50 with a standard deviation near 15.

- **Curiosity** encourages exploration and foraging. **Endurance** reduces fatigue from travel and hunting and contributes to leadership stamina.
- **Strength** speeds up physical work. **Intelligence** speeds up axe crafting and influences farming and construction choices.
- **Sociability** affects how quickly greetings build affinity. **Generosity** encourages sharing surplus food and contributing to the stockpile.
- **Courage** favors hunting and taming. **Diligence** favors productive work, including farming and livestock care.
- **Recall** sets how long resource locations stay in memory (90–150 simulation seconds). **Vitality** affects healing when well fed (0.15–0.25 HP per second) after the existing recovery delay.
- **Dexterity** changes the speed of planting, weeding, harvesting and axe crafting by up to 10 percentage points. **Empathy** changes when a villager offers surplus food to neighbors, from 52% hunger at maximum empathy to 68% at minimum. Dependent care keeps its original threshold.

### Family tree and generations

Each world uses an [ordered list of eleven male founder names](./agents/humans/HumanNames.cs). The default four men are Kenji Gloria, Lex Cabasag, Francis Gerondio and Calvyn Adeva. Manually placed men continue the list from Michael Novela through Sammy Ditanongun, then receive random names. Women and newborns never advance the list.

When two parents have their first child together, the game picks one of their surnames for all their children together. Both parents keep their own names. First names can repeat in a family after the pool runs out. Hover over a family card to check its population ID. Family rules use actual parent links regardless of surname.

Open **Family tree** beside the census or from a human's profile. Scroll vertically through every recorded generation of ancestors and descendants, and horizontally across wide families. Click any relative, including a deceased one, to center their tree. The highlighted card shows one trait or strength and names the parent it came from when known. **Latest birth** jumps to the newest child.

Choose **Show details** for the full comparison. **Hide details** returns to the same family. The game remembers your choice until you start a new world. In GA worlds, **Inheritance** shows the parents' fitness and selection probability at birth. A source such as `Father-3` means the child inherited the father's score and mutation reduced it by three points. A named trait marked `Reroll` came from a fresh trait draw.

**Generations** compares average attributes against G0 (founders and manually placed humans). A child is one generation above the higher of the two parental generations. The counts show living members out of everyone in that generation. Averages and trait frequencies include deceased members. Select a row to inspect that generation's newest member.

### Named trait rolls

Humans can have **any number of compatible traits**, including none, from a [catalog of 48](./agents/humans/HumanTraits.cs). Each roll starts at 9% for common, 6% for uncommon or 3% for rare. The relevant attribute score or average scales that chance from 0.25× to 1.75×. For example, Strength 90 and Vitality 90 give Big Guy a 9.6% chance when considered. Lucky always uses the neutral chance.

Open **Catalog** in a human's profile to browse every trait. A star marks traits the person carries. Select a badge to see its rarity, effect and any opposing trait. **Roll** is the chance for a fresh profile with that person's attributes, before exclusions. It does not predict inheritance. See the [icon sheets and artwork prompts](./docs/trait-icons.md).

Fresh profiles roll the original 24 traits first, then two groups of 12. Each group is shuffled and every compatible trait gets a roll. In GA births, opposite traits such as Big Guy and Tiny are inherited together as a single choice, which can also be empty. Long lists scroll within the profile's Traits tab.

Founders keep their original profile sequence. Manual placements and newborns draw their attributes and named traits from [separate random streams](./agents/humans/HumanCharacteristicSeeds.cs). Regenerating the same world resets both streams. A rejected placement or blocked birth consumes no profile draw. Continuing a version 1 save keeps its 36 traits and original effects, including after saving again. New worlds use all 48.

| Traits | Effects |
| --- | --- |
| Big Guy / Tiny | +25% sprite size and +20 HP / −20% size and −15 HP. Tiny also uses 10% less energy per tile. Both use the same tile footprint. |
| Lightning Fast / Sluggish | +40% / −25% walking, running and pursuit speed. Sluggish uses 15% less energy per tile. Travel savings multiply with Tiny and Tireless. |
| Iron Body / Frail | −25% predator damage / −25 maximum HP. HP changes add to a base of 100. |
| Glutton / Small Appetite | +35% / −25% hunger growth. Eating also restores 8 percentage points of energy for Glutton. |
| Brave / Coward | Can defend at 55% health instead of 65% / flees sooner and avoids fighting. |
| Kindhearted / Greedy | +30% voluntary food sharing priority / −35% sharing and −20% discretionary deposit priority. |
| Workaholic / Lazy | +15% discretionary work priority / −15% work and +15% leisure priority. |
| Adventurous / Homebody | Leisure search reaches 20 steps / searches within five steps and favors the human's assigned home. Family visits have their own range. |
| Tireless | 40% less exertion fatigue. |
| Regenerative | Double normal healing after the recovery delay. |
| Genius | 50% more skill experience. |
| Natural Leader | Adds 0.12 to an eligible adult’s leadership score. Leading other residents brings Diplomacy to at least 30 and grants three practice gains per year in office. |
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

### Specialties and preferences

The first six traits below also improve the villager's chances of getting a matching job. A villager can use the trait when covering another job. Speed bonuses affect the work itself and leave travel time unchanged.

| Trait | Rarity | Effect |
| --- | --- | --- |
| Woodworker | Uncommon | Collects wood, chops trees and crafts axes 25% faster. |
| Prospector | Uncommon | Searches up to 26 steps for stone instead of 18 and gathers it 15% faster. |
| Master Builder | Rare | Builds and upgrades structures and builds pastures 25% faster. |
| Quartermaster | Uncommon | Handles stockpile transfers, home transfers and pantry runs 25% faster. Capacity and reserve rules still apply. |
| Herbalist | Rare | Restores 5 additional HP after completing treatment. The patient's cooldown still applies. |
| Tracker | Uncommon | Looks for prey within eight tiles instead of six. Hunting costs 20% less energy at contact, stacking with Hunting skill. |
| Deep Sleeper / Camper | Common | Recovers energy 25% faster in the preferred setting and 10% slower elsewhere. Deep Sleepers prefer home and Campers prefer outdoors. Catnapper multiplies outdoor recovery. |
| Outgoing / Reserved | Common | Outgoing gains 30% more affinity on first greetings. Reserved gains 20% less at first and 30% more in later encounters. |
| Quick Study / Late Bloomer | Uncommon | Gains 25% more practice below 30 points or from 30 onward, respectively. The game checks each skill before practice. Genius multiplies the bonus. |

### Learned skills

[Skills](./agents/humans/HumanSkills.cs) start at zero for every human, including newborns. A successful action normally earns 2–4 points based on Intelligence and Diligence, or 3 for a neutral learner. Less frequent tasks earn extra practice as shown below. Genius multiplies practice by 1.5. Partial points accumulate up to 100. Failed and interrupted tasks earn nothing.

Every primary job considers relevant skills when a post opens. Work skills improve speed by up to 15%. Hunting reduces exertion at contact by up to 15% and leaves pursuit and animation timing unchanged. Diplomacy breaks ties in local leadership scores before ID and increases support in joint elections.

| Skill | Practice |
| --- | --- |
| Gathering | Forage for food or collect stone |
| Woodcraft | Gather wood, chop trees or craft axes |
| Farming | Till, plant, water, weed or harvest |
| Construction | Complete a building or upgrade stage or build a pasture (2×) |
| Husbandry | Tame livestock (2×), feed or harvest livestock, milk cows or collect eggs |
| Diplomacy | Lead other residents, greet someone from another village within walking reach or negotiate a merger |
| Hunting | Complete a successful hunt (3×) |
| Provisioning | Fetch surplus provisions or stock a home pantry (2× on delivery) |
| Medicine | Treat a wounded resident (3×) |

When a leader first has another resident to lead, their Diplomacy rises to at least 10, or 30 with Natural Leader. Re-election preserves higher scores and never stacks this award. Leaders earn practice every 18 simulation seconds in office (twice per year), or every 12 seconds with Natural Leader. An isolated village can train a diplomat without meeting another settlement. A lone resident earns no practice from office.

Work speed bonuses from attributes, traits and skills multiply. A human with Beast Friend and 100 Husbandry handles livestock at 1.25 × 1.15 = 1.4375 times the base rate. Taming gets this bonus once the handler reaches the animal. Farmers also account for their work speed when deciding whether they can water or weed before a crop ripens.

Base attributes adjust eligible task scores by at most 25%. Named traits can further modify discretionary decisions. A fed, rested guardian gives an eligible hungry dependent without food priority over voluntary sharing and optional work. Emergency food and escape rules still apply.

## Planned development

- Expand human villages into larger civilizations.
- Compare population stability and trait diversity across multiple generations with GA on and off.
