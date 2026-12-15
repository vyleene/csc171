# Kinfield

A civilization simulation game using genetic algorithm for trait system.

## Multithreading

Terrain generation splits independent height and region calculations across CPU cores. Shoreline sweeps and province growth still run in order.

During play, each physics callback queues 1, 2 or 4 fixed steps. After the HUD and chunk updates, a Godot worker runs the queued steps in order while the main thread draws the last completed snapshot. If the worker is still busy next frame, the scene keeps that snapshot and queues catch-up work. The engine's physics catch-up limit bounds how long the scene defers a join. Live queries acquire the world through the scene; pausing, saving, placement and teardown drain outstanding steps first.

At 128 living humans, groups of pending route searches can use up to eight workers. Each search keeps its own visited cells and parents. If a tree changes walkability, later decisions discard stale searches. Large villages also split trust calculations and family compatibility checks across workers. Claims, elections, births and random draws still run in order. Catch-up physics steps skip redundant sprite updates.

## Saving and testing

Save writes a single checksummed world snapshot to `user://world.kinfield`. Continue restores terrain, resources, populations, relationships, current activities, random streams and playback settings directly, without simulating past ticks. Version 12 replay saves are incompatible. Run `godot --headless --script tests/snapshot.gd` to check snapshot restoration and subsequent simulation.

After `dotnet build`, run `godot --headless --script tests/threading.gd` to check speed changes, pause, camera tracking, terrain and snapshot consistency. Run `godot --headless --script tests/population_perf.gd` for a 350-person benchmark at 4× speed. It measures simulation time without rendering and checks positions against the serial baseline after 750 frames. It then times the batch containing the first town hall opening (tick 5,549) and checks the roads and farm gates against the original layout.

## Human traits

Humans can have multiple traits, but opposite traits cannot occur together. The [trait catalog](agents/humans/HumanTraits.cs) defines all 48 traits.

| # | Trait | Rarity | Effect |
|---:|---|---|---|
| 1 | Big Guy | Uncommon | Grows 25% larger and gains 20 maximum HP. Still occupies one tile. |
| 2 | Tiny | Uncommon | Stands 20% smaller and loses 15 maximum HP. Walking adds 10% less fatigue per tile. |
| 3 | Lightning Fast | Rare | Moves 40% faster when walking, fleeing or chasing prey. |
| 4 | Sluggish | Common | Moves 25% slower when walking, fleeing or chasing prey. Walking adds 15% less fatigue per tile. |
| 5 | Iron Body | Rare | Takes 25% less damage from predators. Hunger damage is unchanged. |
| 6 | Frail | Uncommon | Loses 25 maximum HP. This stacks with changes from body size. |
| 7 | Tireless | Rare | Uses 40% less energy for travel, hunting, taming and defense. |
| 8 | Glutton | Common | Hunger rises 35% faster at every age. Eating also restores up to 8 energy points. |
| 9 | Small Appetite | Uncommon | Hunger rises 25% more slowly at every age. |
| 10 | Regenerative | Rare | Heals twice as fast above 60% fullness, after 8 seconds without a hit. |
| 11 | Brave | Common | Can defend against predators at 55% health instead of 65% as an adult. |
| 12 | Coward | Common | Avoids fighting and reacts to passing predators one tile sooner as an adult. |
| 13 | Kindhearted | Common | Gives voluntary food offers 30% more priority. Dependent care comes first. |
| 14 | Greedy | Common | Reduces priority for voluntary offers by 35% and routine central deposits by 20%. |
| 15 | Workaholic | Uncommon | Gives optional work 15% more priority while fed and rested. |
| 16 | Lazy | Common | Gives optional work 15% less priority and leisure roaming 15% more. |
| 17 | Adventurous | Common | Explores up to 20 steps during leisure, even after joining a village. |
| 18 | Homebody | Common | Roams up to 5 steps during leisure and favors their own home. |
| 19 | Genius | Rare | Gains 50% more practice in every skill. Lessons from mentors are unchanged. |
| 20 | Natural Leader | Rare | Adds 0.12 to leadership. Leading others grants at least 30 Diplomacy and 3 practice gains per year. |
| 21 | Green Thumb | Uncommon | Works 25% faster on crops and tree planting. |
| 22 | Beast Friend | Uncommon | Tames, feeds and harvests livestock, milks cows and collects eggs 25% faster. |
| 23 | Long-Lived | Rare | Can live to 117 years instead of 90. Elderhood still begins at 60. |
| 24 | Lucky | Rare | Gathering wild food, wood or stone has a 20% chance to yield one extra if it fits. |
| 25 | Second Chance | Rare | Survives the first fatal predator hit with 1 HP. Cannot prevent starvation. |
| 26 | Mentor | Rare | Teaches up to 1 point of their best skill per greeting, up to their own level. |
| 27 | Storyteller | Uncommon | Greetings restore 8 energy points to each listener, at most once per listener every 10 seconds. |
| 28 | Seed Saver | Uncommon | Immediately replants weeded plots after harvest. New crops need fresh care. |
| 29 | Rainmaker | Rare | Also waters unclaimed village plots one tile north, south, east and west. |
| 30 | Berry Nose | Uncommon | Searches up to 26 steps for wild food instead of 18. |
| 31 | Pack Rat | Uncommon | Carries 12 food, 12 wood and 5 stone. Exceeding normal limits costs 20% more travel energy. |
| 32 | Catnapper | Common | Naps outdoors for 1.5 seconds instead of 3 and recovers energy 50% faster. |
| 33 | Team Player | Uncommon | Works 20% faster with someone within 3 tiles at the start of skilled work, 10% slower alone. |
| 34 | Lone Wolf | Uncommon | Works 20% faster alone, 10% slower with someone within 3 tiles at the start of skilled work. |
| 35 | Living Map | Rare | Shares one recent location each for food, wood and stone per greeting, preserving sighting ages. |
| 36 | Scatterbrain | Common | Forgets resource sites after an outdoor nap. Keeps memories of danger and blocked paths. |
| 37 | Woodworker | Uncommon | Gathers wood, chops trees and crafts axes 25% faster. |
| 38 | Prospector | Uncommon | Searches 26 steps for stone instead of 18 and gathers it 15% faster. |
| 39 | Master Builder | Rare | Builds and upgrades structures and pastures 25% faster. |
| 40 | Quartermaster | Uncommon | Moves supplies at stockpiles, homes and pantries 25% faster. |
| 41 | Herbalist | Rare | Each completed treatment restores 5 extra HP to the patient. |
| 42 | Tracker | Uncommon | Spots prey up to 8 tiles away instead of 6. Hunting takes 20% less effort at contact. |
| 43 | Deep Sleeper | Common | Recovers energy 25% faster at home and 10% slower outdoors. |
| 44 | Camper | Common | Recovers energy 25% faster outdoors and 10% slower at home. |
| 45 | Outgoing | Common | Their trust in each person grows 30% faster on the first greeting. |
| 46 | Reserved | Common | Their trust in others grows 20% less on first greetings and 30% more on later ones. |
| 47 | Quick Study | Uncommon | Gains 25% more practice when starting below 30 in a skill. |
| 48 | Late Bloomer | Uncommon | Gains 25% more practice once a skill reaches 30. |
