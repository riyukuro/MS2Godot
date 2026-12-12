# First-use stutter census

What hitches the first time something is drawn or opened, how big it is, and what causes it. Measured with the
`MS2_FIRSTUSE` test hook (`game/scripts/FirstUseCensus.cs`, one row per frame: frame ms, step label, renderer pipeline
compilations by source, JIT-compiled methods, collections, managed allocation, objects, video memory) and
`tools/stall/firstuse-census.py` (spike = a frame over 2x the run's median and over 8 ms). The window steps come from
`MS2_FIRSTUSE_STEPS=windows|idle` in `game/ui/HudScene.FirstUse.cs`; effects come from the existing effect first-load check
(`res://tests/effect_first_load.tscn`, now `MS2_FXLOAD_SKILLS=105*` for every skill with that id prefix).

Setup of every run: RTX 3060, Vulkan, vsync off, 1280x720 on a virtual display, game data restore set, setup scene run
first (21 libraries precompiled), **Debug build** of the game assemblies. "Fresh" = a new user data folder (no pipeline cache);
"kept" = the same folder again. The median frame on this display is 17-22 ms (raster) and 54-85 ms (path tracing), so
differences under about 50 ms between two runs are noise; a real display runs 170-500 fps, see the last section.

## Result in one paragraph

Pipeline compiles are real but small and paid once per install: the first field of a fresh install compiles 108 pipelines
in its first frame, 1.6-2.0 s fresh against 50-65 ms with the cache kept; every other field, night and the 312 skill effects
of three jobs then add few or none. The hitches players meet every start are not pipelines: they are JIT (about 1,140
methods in the first frame of every start, 3-211 per window the first time one opens), building a window or an effect the
first time (CPU), and collections.

## Field loads (first frame after the field node is drawn, then 900 frames)

| field | run | first frame ms | pipelines first frame | pipelines after | worst later frame ms |
|---|---|---:|---:|---:|---:|
| Tria | fresh install | 1628 | 97 (71 surface, 21 specialization, 5 canvas) | 11 | 49-97 |
| Tria | kept | 64 | same 97 | 11 | 46 |
| Kerning | first visit, cache from Tria | 54 | 79 | 6 | 74 |
| Kerning | kept | 49 | 79 | 6 | 44 |
| Lith | first visit | 127 | 84 | 2 | 27 |
| Lith | kept | 58 | 84 | 2 | 101 |
| Perion | first visit | 30 | 9 | 0 | 60 |
| a dungeon (battlefield map) | first visit | 78 | 65 | 6 | 72 |
| a dungeon | kept | 94 | 65 | 6 | 111 |

The pipeline counter counts creations, and counts the same with the cache kept: with the cache the same 97 creations cost
tens of ms instead of 1.6 s. A second field costs only what its new materials add (Kerning 54 ms, Lith 127 ms), the
pipelines are shared across fields. The first frame of the process (frame 0, 440-690 ms, 1,143 JIT methods) is engine and
game start-up behind the loading screen and is the same fresh or kept. A fresh install also has 135 spike frames in the 300
frames after the field shows (17.0 s of frame time against 7.2 s kept): new materials keep compiling one specialization per
frame for a few seconds (frame 5: 113 ms, 1 surface + 1 specialization).

There is no Ellinia map in this data set; Lith stands in as the third town. Field effects (portal, rain, fireworks) were not
run on their own: the portals of Tria and Kerning are inside the numbers above, rain and fireworks are not measured.

## Day / night and path tracing (Tria, same user data folder as the day run)

| variant | run | first frame ms | pipelines | median frame ms | worst later ms |
|---|---|---:|---:|---:|---:|
| night | cache from day kept | 126 | 108 (the same as day) | 19.8 | 54 |
| night | repeat | 68 | 108 | 18.7 | 24 |
| path tracing | fresh install | 3082 | 152 (114 surface) | 53.7 | 131 |
| path tracing | kept | 553 | 152 | 57.3 | 268 |
| path tracing + night | cache kept | 582 | 152 | 85.3 | 191 |

Night adds no pipelines (only light and fog values change), so it costs nothing at first use. Path tracing adds 43
surface pipelines and its first frame stays at about 550 ms with the cache kept (raster 64 ms): the ray tracing shader and
acceleration structure builds of the field are not in the engine's pipeline cache and are paid at every field load
(behind the loading screen). Path tracing on needs the startup file read by a non-editor build or the project override
enabled; the editor binary ignores it, so these runs enabled the override locally and the change is not committed.

## Skill effects (every skill of Knight 101*, Wizard 103*, Archer/Ranger 105*, 312 effect files, one at a time, level 1)

| round | total play ms | worst frame ms | pipelines | textures loaded | frames over 50 ms |
|---|---:|---:|---:|---:|---:|
| first play, fresh install | 3370 | 399 | 132 (66 surface) | 610 | 34 |
| first play, cache kept | 3622 | 216 | 132 | 610 | 52 |
| repeat | 366 | 111 | 0 | 0 | 23 (kept run: 7) |
| after a field change | 339-515 | 63-71 | 0 | 0 | |
| first play after the game's own effect preload | 307 | 47 | 68 | 7 | |

Median first play is 3.4 ms; 55 effects take over 20 ms. The 37 effects that compile pipelines have a 82 ms mean worst
frame fresh (50 ms kept) against 34 ms for the rest. Worst fresh: Knight HolyStrike cast 399 ms (6 pipelines), CrossSwing
cast 330 ms (10 pipelines, 208 ms play call even kept: model and texture build, 13 textures), TornadoSlash 269 ms. The
cache kept removes the compile stall (HolyStrike 399 -> 24 ms) but not the build (CrossSwing 208 -> 207 ms play call).
The preload the live field load already runs (216 files in 0.9 s, behind the loading screen) takes the first round from
3.4-3.6 s to 0.3 s, so effects of the player's own book are covered; what is left are effects the preload does not list.

## UI windows (20 windows opened once, then again; `open` = the frame of the open call through 60 frames)

First open mean worst frame: 129 ms fresh, 133 ms kept; repeat: 58 ms. Per window (kept run): inventory 47, my info 129,
skill 46, quest 208, world map 141, shop 192, options 45, achievements 359, closet 269, ability 223, community 88, daily
mission 89, fishing book 154, cash shop 88, black market 28, club 199, change job 106, ranking 84, fame 65, emoticon 102 ms.
The fresh and kept runs disagree window by window by up to 250 ms in both directions (inventory 243 vs 47, achievements 130
vs 359): on this display those differences are frame noise, the means are what holds. Only 3 windows compile a pipeline (one
each: options, fishing book, change job). 993 methods are JIT-compiled across the first opens (world map 211, fishing book
120, my info 85) and none on the repeat.

## Causes, grouped

| cause | what it is | size | per |
|---|---|---|---|
| pipeline compile, fresh cache | renderer pipelines compiled in the first draw | 1.6 s Tria (3.1 s with path tracing) | once per install |
| pipeline compile, new material | new materials after the first field, new effect shaders | 20-130 ms a field, 25-400 ms an effect that is first played in the field | per new material, once per install |
| path tracing build | ray tracing shaders and acceleration structures | about 0.5 s | every field load, behind the loading screen |
| JIT | about 1,140 methods in the first frame of every start, 3-211 per window | 40-120 ms a window, ~450 ms at start | every start |
| first build of a window or effect | layouts, textures, models from the data (CPU) | 40-360 ms a window, 5-210 ms an effect | per start |
| collections | gen 0/2 in a window open (closet, ranking, quest) | 60-120 ms | random |

Not a cause: day/night (no pipelines), the second and later fields (shared pipelines).

## Fix sketch (nothing built beyond the instrumentation)

1. **Pipeline cache at install.** The cache file is the engine's (`vulkan/pipelines.*.cache`, 20.4 MB after the five fields,
   effects and windows; 22.3 MB with path tracing; the shader cache beside it is 9.5 MB). It is keyed to the GPU and
   driver, so it cannot be shipped, and the setup scene is headless (no rendering device), so setup cannot fill it. What
   can: a one-time warm-up pass in the first launch, behind the loading screen, that draws one model of each material
   family; the field load's own first draw already is that pass (97 pipelines, 1.6 s once). Cost: 0 setup seconds, 20 MB of
   disk, one 1.6-3.1 s loading screen on the first launch ever and after a driver update. Worth checking only that the
   loading screen is up when the first draw happens (frame 1 of the process is the compile frame; this was not verified).
   Also consider a smaller `rendering/rendering_device/pipeline_cache/save_chunk_size_mb` (default 3) so a killed game keeps
   what it compiled; not tested.
2. **Ubershader / specialization.** 21 specialization compiles sit in the first frame and 1-2 a frame for the next seconds
   on a fresh install (the 135 spike frames). Godot 4.8's ubershader path draws with the generic variant while the
   specialized one compiles; the counter shows them as specialization. A longer hold of the loading screen until
   `RenderingServer` reports no pipeline compilations pending (`PipelineCompilation` is already a not-ready bit in
   `PathTracer`) would put them behind the screen: about 2 s once per install, zero disk.
3. **JIT.** Makes no difference between fresh and kept, so it is not a cache question: ReadyToRun-compile the game's own
   assembly (the 21 libraries already are) and the window code. The census ran Debug game assemblies, so the Release number
   must be re-measured before this is built; the `MS2_R2R` hook exists. Expected effect: the 40-120 ms JIT part of a first
   window open and the ~450 ms of start-up.
4. **Windows.** What stays after JIT: the first build of a window (100-360 ms). A hidden pre-build of the common windows in
   idle frames after the field is shown moves it out of the click, at a RAM cost per window the perf lane should measure
   before choosing which windows.
5. **Effects.** Already preloaded behind the loading screen for the player's own book; leave. Only a class change or a
   party member's skill brings an effect the preload did not list.
6. **Path tracing.** The 0.5 s per field load is the engine's ray tracing build, not the pipeline cache; leave behind the
   loading screen, not fixable by a cache.

## On a real display

Xvnc takes 17-22 ms for a frame the real display draws in 2-6 ms, so every ratio to the median here (the spike count) is
inflated and the 135 fresh-install spike frames are mostly the same compiles seen as many slow frames. Numbers that do not
depend on the display: pipeline counts, JIT method counts, collections, effect play-call ms, window build ms
(CPU). Numbers that will differ: the frame-time medians, "worst later frame" under 100 ms, and the window first-open worst
frames (they include a slow frame of presenting the new window on Xvnc).
