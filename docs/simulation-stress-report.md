# Kinfield simulation stress test

**December 11, 2026 — foliage rendering was the largest measured bottleneck.** Before optimization, with the entire 256×256 map forced to full detail, 600 humans and 712 animals ran at **15.7–18.2 FPS** across four runs. The simulation still advanced at about **60 physics ticks/sec**. The Godot process used the equivalent of roughly one logical CPU, or **8.2–8.4% of the machine's 12-logical-CPU capacity**.

## Human tick optimization

A phase profile found that social scans accounted for **56% of the slowest 5% of human ticks**. Perception averaged **1.86 ms/tick**, the biggest steady human cost. [Social scans](../agents/humans/HumanAgent.Social.cs) now record encounter membership on each existing relationship instead of maintaining two sets and sorting neighbors. [Threat perception](../world/entities/WorldHumans.cs) queries nearby buckets, still applying the same radius and processing sightings in the same order. Scan timing and behavior rules were unchanged.

| Metric, 600 humans and 712 animals, panning at 12 px/tile | Before | After |
|---|---:|---:|
| Mean FPS | 69.2 | 88.3 |
| Frame p95 / p99 | 22.62 / 33.03 ms | 17.13 / 20.85 ms |
| Frames over 16.7 ms | 234/1,385 (16.9%) | 99/1,766 (5.6%) |
| Mean human simulation per tick | 2.69 ms | 1.08 ms |
| Mean perception per tick | 1.86 ms | 0.36 ms |
| Social scan p99 per tick | 6.93 ms | 3.62 ms |

Both runs maintained about **60 physics ticks/sec**; uncapped process CPU stayed near one logical core. The 600-human fixed-tick test allocated **8.01 MiB** instead of **41.39 MiB** over 1,200 ticks. The 300- and 600-human seeded fingerprints matched before and after, including greetings, affinity, childhood friendships, and simulation state. Indexed threat queries also matched exhaustive queries, including their order at the detection radius. The panning p95 is now close to the 16.7 ms budget, but still above it.

## Frame pacing at full detail

Loaded foliage now skips rendering when its entire draw bounds are off-screen, without pausing animation or evicting the chunk. Bounds include actual plant scale, jitter, and canopy overhang. Renders with and without culling matched pixel-for-pixel at four camera positions in a foliage-only comparison with water animation excluded.

The following A/B runs use the same 256×256 world at 12 px/tile, with 600 humans and 712 animals. The pan follows a repeatable path across chunk boundaries. Each row compares one 20-second run without and with coarse culling.

| Camera | FPS off → on | Frame p95 off → on | Frames over 16.7 ms | Viewport CPU off → on |
|---|---:|---:|---:|---:|
| Stationary | 66.2 → 71.2 | 20.2 → 19.4 ms | 13.7% → 10.5% | 8.21 → 7.47 ms |
| Panning | 59.8 → 66.6 | 27.7 → 22.8 ms | 31.6% → 20.8% | 7.87 → 6.88 ms |

The panning p99 fell from **38.7 to 29.4 ms**; uncapped Godot CPU usage stayed near 8.3–8.4% of machine capacity. At the starting camera position, **3,807 of 13,835 loaded plants** were in entirely off-screen chunks. Draw-call counts barely changed, consistent with removing CPU processing for chunks that contributed no pixels.

Per-frame timing shows why culling alone did not reach a 16.7 ms p95. In the culled run, stationary slow frames averaged **9.38 ms** of instrumented physics work (simulation plus sprite updates) versus **4.67 ms** on frames within budget. While panning, slow frames averaged **8.87 ms vs. 4.93 ms** of physics work and **1.64 ms vs. 0.16 ms** in the camera/streaming callback. Multiple physics ticks occurred on **47 of 277** slow panning frames, so catch-up ticks explain only part of the tail.

A separate stationary agent profile timed 2,167 [human action selections](../agents/humans/HumanAgent.cs) across 1,200 ticks. Selection averaged **0.15 ms/tick** and made up only **6.5%** of time in the slowest 5% of human ticks. This does not include ongoing action work such as replanning a hunt. Wildlife sprite updates averaged **1.64 ms/tick**, compared with **0.21 ms/tick** preparing wildlife snapshots. To reduce the remaining tail, split the rest of the human tick into perception, ongoing actions, social/family work, and GC time before changing the AI. For wildlife, focus on sprite updates rather than snapshot packing for steady-state cost.

To repeat the panning case, pass the following user arguments to the [stress scene](../tests/SimulationStress.tscn), after Godot's `--` separator:

```text
size=256 humans=600 wildlife_rounds=20 bird_rounds=30 view=zoom zoom_tile_pixels=12 pan=1 cull=1 trace=res://.godot/pacing.csv
```

Use `pan=0` for a stationary view, or `cull=0` for the A/B control. Set `profile_agents=1` for the separate decision and wildlife snapshot/sprite timers. The optional CSV records wall-clock frame intervals, physics tick counts, summed physics and camera/streaming times, and Godot's viewport timers at the end of each rendered frame. The instrumented CPU timers do not account for all engine work.

## After optimizing foliage

The [foliage renderer](../world/rendering/draw_props.gd) now keeps a lightweight canvas item at each original Y-sort anchor. Grass opacity is applied to the draw command so grass and other props can batch without changing their order. One scheduler per active chunk advances only the plants whose next sprite-sheet frame is due, at the original 0.5 FPS sway rate. Disabled and cached chunks still pause.

| Mixed-600 scenario | FPS before → after | Frame p95 before → after | Viewport CPU before → after | Draw calls before → after |
|---|---:|---:|---:|---:|
| 256² whole map, forced full detail | 15.8 → 27.8 | 88.6 → 43.8 ms | 32.9 → 20.9 ms | 7,520 → 2,487 |
| 256², normal full LOD (12 px/tile) | 44.0 → 65.1 | 36.4 → 21.6 ms | 11.1 → 8.3 ms | 2,397 → 1,178 |
| 128² whole map, forced full detail | 51.5 → 68.0 | 26.6 → 19.1 ms | 10.3 → 7.9 ms | 3,101 → 1,933 |

The primary 256² run still rendered all **24,752 props**, with **15,845 animated**. Cold chunk streaming fell from **3.68 to 2.21 s**, and CPU time per rendered frame fell from **63.1 to 36.1 ms**, even though average process utilization stayed near **8.4%** in these uncapped runs. The optimized whole-map repeat reached **25.4 FPS**, and the frozen-vegetation control reached **27.6 FPS**; freezing no longer showed a clear advantage. The normal full-detail view averaged over 60 FPS but still took more than 16.67 ms on **219 of 1,302 frames**. The forced whole-map case remains CPU-rendering limited (20.9 ms mean viewport CPU vs. 4.4 ms viewport GPU).

Rendered comparisons matched pixel-for-pixel across nine sampled chunks at full and simplified detail, with independent Y-sorted items mixed into the scene, and after advancing full-detail sway by one frame. Lifecycle checks verified that overview and parked chunks pause, cached chunks are reused, and regenerating releases the old foliage.

## Rendered results

Population numbers are spawn counts. Plants are loaded sprites with playing animations, not the total number of props; zoomed views include the streamer's off-screen padding. Frozen and hidden foliage are diagnostic controls, not full-quality configurations.

| Scenario | Humans | Ground animals + birds | Animated plants | Mean FPS | Frame p95 / p99 (ms) | Physics mean / p95 (ms) | Godot CPU (% of machine) |
|---|---:|---:|---:|---:|---:|---:|---:|
| 256² whole map, normal founders | 4 | 28 + 4 | 15,845 | 31.8 | 42.0 / 49.6 | 0.33 / 0.51 | 8.43% |
| 256² whole map, mixed 300 | 300 | 308 + 64 | 15,845 | 23.6 | 53.6 / 69.3 | 2.79 / 4.24 | 8.38% |
| 256² whole map, mixed 600 | 600 | 588 + 124 | 15,845 | **15.8** | **88.6 / 126.3** | **6.42 / 9.72** | **8.33%** |
| 256² mixed 600, plants frozen | 600 | 588 + 124 | 0 | 19.0 | 72.2 / 95.2 | 6.17 / 8.85 | 8.24% |
| 256² mixed 600, plants hidden | 600 | 588 + 124 | 0 | 54.1 | 27.9 / 34.4 | 6.66 / 9.14 | 8.42% |
| 256² mixed 600, normal full LOD (12 px/tile) | 600 | 588 + 124 | 8,805 | 44.0 | 36.4 / 46.5 | 6.41 / 9.09 | 8.32% |
| 256² mixed 600, maximum zoom | 600 | 588 + 124 | 2,422 | 196.2 | 10.9 / 15.2 | 6.70 / 9.18 | 8.16% |
| 128² whole map, mixed 600 | 600 | 588 + 124 | 3,830 | 51.5 | 26.6 / 32.9 | 6.19 / 8.98 | 8.35% |

The primary mixed-600 run's worst frame was **167.3 ms**. All 317 frames missed the 16.67 ms frame budget. Across its three repeats, frame p95 ranged from **65.6 to 85.7 ms**, with **5.92 to 6.44 ms** mean physics tick time. From spawn to the end of the primary run, the population remained at 600 humans and went from 712 to 710 live animals across 15 ground species and two bird species. Even the ordinary full-detail camera at 12 px/tile missed 60 FPS, despite drawing fewer chunks.

## Baseline bottleneck analysis

1. **Reduce foliage draw overhead without changing depth order.** Freezing foliage kept all 24,752 props drawn and improved mean frame time from **63.1 to 52.8 ms**. The hidden-plants control brought mean frame time down to **18.5 ms**, viewport CPU draw time from **31.2 to 8.6 ms**, and draw calls from **7,529 to 1,625** compared with frozen foliage. The full animated case measured **32.9 ms CPU / 13.5 ms GPU** in the viewport; the rendering path went over budget before the simulation could be the primary limit. The prop catalog already uses one backing texture on this machine, so simply building an atlas again is not the next step. Inspect batch breaks in the [prop renderer](../world/rendering/draw_props.gd) and test batchable ground cover separately from plants that must Y-sort against agents. Treat the frozen/hidden deltas as controlled estimates, not an exact additive breakdown.
2. **Reduce per-plant animation and node work.** Animation alone cost roughly **10 ms/frame** in the whole-map A/B comparison while mean draw-call counts stayed nearly unchanged. The current path creates one [AnimatedSprite2D per swaying plant](../world/rendering/draw_props.gd#L47). Test shader- or batch-driven sway for dense vegetation, keeping the same art and draw ordering.
3. **Profile human decisions and wildlife sprite sync next.** The primary mixed-600 tick averaged **2.71 ms human simulation**, **1.10 ms wildlife simulation**, **1.94 ms wildlife snapshot + sprite sync**, and **0.66 ms human snapshot + sprite sync**. Human simulation went from **0.95 to 2.71 ms** from mixed 300 to mixed 600. The [world adapter](../world/entities/WorldHumans.cs) gives each human the global wildlife sightings lists, and [human decisions](../agents/humans/HumanAgent.Decisions.cs) also perform reachable-cell searches. These are candidates for finer profiling, not measured method-level attributions. On the wildlife side, [snapshot packing](../world/entities/AnimalRenderState.cs) allocates fresh arrays each tick; split packing from sprite updates in a profiler before optimizing either.
4. **Watch cold full-detail streaming.** In the primary mixed-600 run, initial map setup took **745 ms**, extra spawning and first sprite sync **58 ms**, and the full-map chunk queue drained in another **3.68 s**. The same queue drained in **118 ms** at maximum zoom. These are setup and streaming wall times, not frame-time components.

## Method and reproduction

- Windows, Intel Core i5-12450H (12 logical CPUs), NVIDIA GeForce RTX 4050 Laptop GPU, Godot **4.7.2 .NET** Compatibility / OpenGL 3.3 (NVIDIA 596.36), standard Debug C# build, window at **1280×720**, VSync off, no frame cap. Seed: `kinfield`.
- The benchmark instantiates the production scene, populates the real simulation, streams the chunks, warms up for five seconds, then samples for 20 seconds in each fresh process. Whole-map mode deliberately forces the normal full-detail terrain and vegetation at fit-to-map zoom; ordinary gameplay uses a lighter LOD there. Zoom mode follows the production LOD thresholds while the same world-wide agent population keeps updating.
- Frame times are wall-clock frame intervals. Physics times cover the four instrumented simulation and sprite-sync stages, not all engine physics work. Viewport CPU/GPU values are Godot's render timers and should not be added to each other or to the frame interval. CPU = Godot process CPU time / wall time, divided by 12 for the machine-capacity number; it is not total system CPU use or a per-thread trace. The run exercises the mixed simulation under load, not long-running population evolution or every agent behavior.
- Early sweep rows originally logged the requested size rather than the generated size. Godot's spinbox kept its default 256×256 until the harness explicitly set the editor text. The affected rows are labeled by actual size, confirmed by camera fit and the 324 loaded 16×16 chunks (16×16 on-map chunks plus a one-chunk border). The harness now validates generated dimensions before sampling.

From the project directory, with Godot .NET on your path (use `godot_console` on Windows to see stdout). The flags below reproduce the historical uncapped OpenGL runs; normal Windows launches use Forward+ Vulkan with a 60 FPS cap.

```sh
dotnet build
godot --resolution 1280x720 --disable-vsync --max-fps 0 --rendering-method gl_compatibility --rendering-driver opengl3 res://tests/SimulationStress.tscn -- size=256 humans=600 wildlife_rounds=20 bird_rounds=30
```

Use `humans=300 wildlife_rounds=10 bird_rounds=15` for the medium load. Omit population options for normal founders. Add `foliage=frozen` or `foliage=hidden` for the controls, or `view=zoom zoom_tile_pixels=12` for a normal full-detail camera view. The scene prints a `STRESS_RESULT` JSON record and exits. See the [recorded metrics](./simulation-stress-results.jsonl) for all runs and timing percentiles.
