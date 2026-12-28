# What many items on the ground cost

Hundreds of dropped items were a lasting drop of the frame rate, not only a hitch as they fell. Measured with `GpuCensus`
(`MS2_CENSUS_DROP_PHASES=300:1,0`): 300 items thrown in three lots in the start town, RTX 3060, 1920 x 1080, no path tracing. Frames drawn by the
usual two threads but not presented, on a virtual display; six runs of each build in turns, the median of the runs, in ms.

| phase | average | median | mean of the worst 1 % | mean of the worst 0.1 % |
|---|---|---|---|---|
| empty ground | 1.43 -> 1.42 | 1.40 -> 1.40 | 2.91 -> 2.89 | 3.11 -> 3.12 |
| falling, a grade without a glow | 5.04 -> 1.84 | 5.12 -> 1.83 | 51.3 -> 4.9 | 129 -> 14.0 |
| lying, a grade without a glow | 5.47 -> 1.89 | 5.40 -> 1.85 | 8.35 -> 3.93 | 11.8 -> 4.7 |
| taken away, a grade without a glow | 1.44 -> 1.44 | 1.39 -> 1.40 | 5.07 -> 3.44 | 31.2 -> 9.7 |
| falling, all grades | 7.31 -> 2.83 | 6.79 -> 2.93 | 62.9 -> 7.7 | 132 -> 9.8 |
| lying, all grades | 10.81 -> 3.76 | 10.19 -> 3.63 | 17.6 -> 9.1 | 18.4 -> 26.2 |
| taken away, all grades | 1.45 -> 1.43 | 1.40 -> 1.40 | 6.14 -> 3.14 | 40.1 -> 6.3 |

One value is worse, by the way it was measured: one frame of 37-54 ms, in the lying phase of five runs and the falling phase of one, and in the last phase
of the old build's runs. It is the first garbage collection after the load, which copies all the load made (one caught: 49.8 ms, of it a pause of 44.5 ms),
and it came sooner in the build that draws more frames. The game's own field load ends with that collection behind the loading screen; the census did
not, and now does. The next collection, with 300 items lying, stops the game for 6-9 ms with the runtime's own collector.

What was removed:

- **An item is one mesh** (`DropItemDraw`): the box's ten panels and the icon are one mesh with one material, drawn as an instance, in the order
  they had. Items of a grade without a glow add 5 draws, whatever their number. An item at rest lies and turns in the shader.
- **A rarity's effect runs once for many items** (`SharedEffects`): at most four of each effect run, one for the items that came to rest
  together, and an item draws that one's meshes and particles with instances of its own, so it keeps its own place in the back to front order.
  The pose, the bones and the turn to the camera are in the vertex shader; an item writes nothing while its effect runs. A step of 250
  effects took 2.6 ms, now 0.08 ms. Under path tracing every item has its own effect, for the tracer sees the mesh as it is stored.
- **A pixel of no opacity ends at the first map** (`block_clear`): most of a pillar's pixels are such.
- **The shared effects' shaders hold their switches as constants** (`FixSwitches`), and **an effect block no light reaches leaves out the
  lamps** (`EffectMesh.Unlit`): the pillars went through up to 24 lamps for every vertex.

What is left with all grades is what the pillars cover on the screen, 250 of them on one spot: no pass or step stands out. Less would change the look.

Checks: `shared_effects` (every rarity effect beside one of its own, colours, glow masks with `-- --masks 1`, and the bounds they are sorted by; at most 11
of 255 on edge pixels, on an NVIDIA and an AMD card), `drop_item_look`, `effect_clear_pixel` (no difference), `EffectLightCensusTests` (every block of the data).
