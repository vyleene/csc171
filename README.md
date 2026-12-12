# Kinfield

Kinfield is a WorldBox-inspired civilization simulator in development, built with Godot and C#. It explores how civilizations might emerge from the decisions of individual agents and how inherited traits might change across generations. The design combines an agent-based model with Utility AI and finite-state machines (FSMs) for behavior, and a planned genetic algorithm for trait evolution.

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

1. **Utility AI chooses an action.** The [decision layer](./agents/animals/ground/GroundAnimalBehavior.Decisions.cs) builds reachable options and scores them from hunger, fatigue, and danger. The [utility selector](./agents/Utility/UtilitySelector.cs) ranks the options, while commitment rules prevent needless switching.
2. **The FSM executes the action.** The [ground action states](./agents/animals/ground/GroundAnimalBehavior.States.cs) own movement, feeding, rest, and hunt progress. An agent finishes its current safe tile step before switching course.
3. **Agents interact with the world.** The [ground population](./agents/animals/ground/GroundAnimalPopulation.cs) supplies nearby wildlife and shared forage, retires dead animals, and handles births and hatching. C# publishes [snapshots of animal state](./world/entities/AnimalRenderState.cs) to the [GDScript wildlife renderer](./world/entities/rendering/animal_renderer.gd), which owns sprite placement, layering, and animation.

Robins and songbirds use the same Utility AI and FSM primitives with a separate [perch population](./agents/animals/flying/FlyingAnimalPopulation.cs) and [flight controller](./agents/animals/flying/FlyingAnimalMotion.cs). They share the ground animals' physics clock and [life-history rules](./agents/animals/AnimalLife.cs).

### Entity profiles

Each live species has its own file in [world/entities/profiles](./world/entities/profiles). Edit the species’ display name, preferred habitats, adult and juvenile size, or overrides for movement, needs, and lifecycle. Predators such as the [lion](./world/entities/profiles/LionProfile.cs) also declare which species they hunt and their hunt settings. Shared defaults and units are in [EntityProfile.cs](./world/entities/profiles/EntityProfile.cs): durations are in seconds, speeds in tiles per second, and art heights are relative to one tile. Rebuild and regenerate the world to apply changes. Preferred habitat controls spawning, ordinary roaming, and breeding; it does not make blocked terrain walkable.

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

- Build on the world model to simulate human settlements and civilizations.
- Add a **genetic algorithm** so offspring inherit traits that can vary through recombination and mutation. Over generations, selection can change which traits are common in the population. This is separate from Utility AI, which chooses what an individual agent does in the current step.
