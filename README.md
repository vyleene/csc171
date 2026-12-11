# Kinfield

Kinfield is a WorldBox-inspired civilization simulator in development, built with Godot and C#. It explores how civilizations might emerge from the decisions of individual agents and how inherited traits might change across generations. The design combines an agent-based model with Utility AI and finite-state machines (FSMs) for behavior, and a planned genetic algorithm for trait evolution.

## Run locally

1. Install the **.NET edition of Godot 4.7** and the **.NET 10 SDK**. The standard Godot editor cannot run the project's C# scripts.
2. In the Godot Project Manager, import [project.godot](./project.godot) and open the project.
3. Press **F5** to build and run [the main scene](./Main.tscn).

## Explore the world

- **Generate a map:** Each seed creates one main landmass with coves, bays, and gulfs. Some coastlines have a sandy connection to a smaller landform or a small detached patch close to shore. Set the width and height independently from 32 to 512 tiles (default: 256 × 256).
- **Reuse a world:** Enter a number or phrase as the seed, then click **Generate** or press **Enter**. The same seed and dimensions reproduce the same terrain. **Randomize** generates a new seed using the current dimensions.
- **Inspect the terrain:** Scroll over the map to zoom toward the pointer. Left- or middle-drag to pan when zoomed in. At a distance, the map uses a lightweight overview; zoom in to see individual plants, resources, and animated water.

### World pipeline

Seed → Terrain → Regions → Chunks → Render

- [Terrain](./world/terrain/TerrainKernel.cs) takes only a seed and map size. It shapes the mainland and its coastline, keeps inlets open to the sea without inland lakes, assigns region types, and computes elevation and terraces without loading region assets.
- [Regions](./world/regions/region_catalog.gd) define the tile and prop assets. The [tile planner](./world/regions/RegionTilePlanner.cs) resolves transitions and variants, and the [vegetation generator](./world/regions/vegetation/VegetationKernel.cs) places plants and resources in connected areas of each region type.
- [Chunks](./world/chunks/WorldChunks.cs) package tile and prop plans on demand. The [streamer](./world/chunks/chunks.gd) keeps nearby chunks ready for reuse, and the [renderer](./world/rendering/chunk_renderer.gd) owns the resulting nodes under `WorldRender` in the [main scene](./Main.tscn).

## How the simulation works

The [C# agent model](./simulation/AgentModel.cs) is a standalone prototype, not yet connected to the map. Humans gather and eat; animals forage and feed. Both draw from a shared food supply.

1. **Utility AI chooses an action.** Each [agent](./simulation/Agent.cs) scores its options using its energy and the available food. The [utility selector](./ai/Utility/UtilitySelector.cs) picks the highest positive score or keeps the current action if none qualifies.
2. **The FSM carries out the action.** The [state machine](./ai/Fsm/StateMachine.cs) switches to the chosen behavior and runs it for the current step. Collecting food costs energy; eating restores it.
3. **The model settles the step.** All agents make decisions from the same food supply. If demand exceeds supply, food is divided in proportion to each agent's request. Newly collected food becomes available on the next step.

## Planned development

- Connect agents to the generated terrain and model how their interactions give rise to settlements and civilizations.
- Add a **genetic algorithm** so offspring inherit traits that can vary through recombination and mutation. Over generations, selection can change which traits are common in the population. This is separate from Utility AI, which chooses what an individual agent does in the current step.
