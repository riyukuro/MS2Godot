# What many items on the ground cost

Hundreds of dropped items were a lasting drop of the frame rate, not only a hitch as they fell. Measured with `GpuCensus`
(`MS2_CENSUS_DROP_PHASES=300:1,0`): 300 items thrown in three lots in the start town, RTX 3060, 1920 x 1080, no path tracing. Frames drawn by the
usual two threads but not presented, on a virtual display; five runs of each build in turns, the median of the runs, in ms.

| phase | average | median | mean of the worst 1 % | mean of the worst 0.1 % |
|---|---|---|---|---|
| empty ground | 1.42 -> 1.42 | 1.40 -> 1.40 | 2.93 -> 2.93 | 3.27 -> 3.32 |
| falling, a grade without a glow | 5.12 -> 1.84 | 5.29 -> 1.83 | 55.1 -> 4.8 | 129 -> 13.9 |
| lying, a grade without a glow | 5.74 -> 1.89 | 5.52 -> 1.85 | 8.21 -> 3.94 | 10.6 -> 4.8 |
| taken away, a grade without a glow | 1.45 -> 1.43 | 1.40 -> 1.40 | 5.21 -> 3.10 | 32.0 -> 5.4 |
| falling, all grades | 7.38 -> 2.81 | 7.65 -> 2.93 | 51.1 -> 7.7 | 74.0 -> 10.1 |
| lying, all grades | 10.65 -> 3.75 | 10.09 -> 3.63 | 17.5 -> 7.6 | 18.1 -> 7.9 |
| taken away, all grades | 1.48 -> 1.43 | 1.40 -> 1.40 | 9.03 -> 3.23 | 70.4 -> 7.8 |

Both builds collect the garbage of the load before the first phase, as the game's own field load does behind the loading screen; without that the first
collection falls into a phase and is one frame of 37-54 ms. A collection of the young objects with the items lying stops the game for 7-8 ms (a grade
without a glow, before 21-22) and 9-13 ms (all grades, before 32-33), with the runtime's own collector. In one of the five runs one frame of the lying
phase took 18.2 ms outside of the items' step, without a collection or a pipeline; its cause is not known. As the first lot is thrown a frame takes 15-19 ms.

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
