# First-use stutter census

What hitches the first time something is drawn or opened, how big it is, and what causes it. Measured with the
`MS2_FIRSTUSE` test hook (`game/scripts/FirstUseCensus.cs`, one row per frame: frame ms, step label, renderer pipeline
compilations by source, JIT-compiled methods and their main-thread JIT ms, collections, managed allocation, objects, video memory) and
`tools/stall/firstuse-census.py` (spike = a frame over 2x the run's median and over 8 ms). The window steps come from
`MS2_FIRSTUSE_STEPS=windows|idle` in `game/ui/HudScene.FirstUse.cs` (it also prints the open call's own ms); effects come from the existing effect first-load check
(`res://tests/effect_first_load.tscn`, now `MS2_FXLOAD_SKILLS=105*` for every skill with that id prefix).

Setup of every run: RTX 3060, Vulkan, vsync off, 1280x720 on a virtual display, game data restore set, setup scene run
first (21 libraries precompiled), **Debug build** of the game assemblies. "Fresh" = a new user data folder (no pipeline cache);
"kept" = the same folder again. The median frame on this display is 17-22 ms (raster) and 54-85 ms (path tracing), so
differences under about 50 ms between two runs are noise; a real display runs 170-500 fps, see the last section.

## Result in one paragraph

Pipeline compiles are real but small and paid once per install: the first field of a fresh install compiles 97 pipelines
in its first frame (108 over the run), 1.6-2.0 s fresh against 50-65 ms with the cache kept; every other field, night and the 312 skill effects
of three jobs then add few or none. The hitches players meet every start are not pipelines: they are JIT (about 1,140
methods and 100-240 ms of main-thread JIT in the first frame of every start; 3-224 methods and 1-27 ms per window the first
time one opens, 110-160 ms over all 20), building a window or an effect the first time (CPU), and collections.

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
game start-up behind the loading screen and is the same fresh or kept. One fresh run (the first window run) had 135 spike
frames in the 300 frames after the field shows (17.0 s of frame time against 7.2 s kept); 130 of them have no pipeline
compile (the 97 compiles are in frames 0-1, 11 more in frames 2-300). Two later fresh runs of the same scene had 4 and 6
spikes in the same 300 frames (7.7 s and 9.1 s), and the fresh Tria field run 4 (8.6 s), so the 135 are not a property of a
fresh install. Their cause was not found (JIT, collections and pipelines do not hold; the display or the machine's load on
that run are the open candidates).

There is no Ellinia map in this data set; Lith stands in as the third town. Field effects (portal, rain, fireworks) were not
run on their own: the portals of Tria and Kerning are inside the numbers above, rain and fireworks are not measured.

## Day / night and path tracing (Tria, same user data folder as the day run)

| variant | run | first frame ms | pipelines | median frame ms | worst later ms |
|---|---|---:|---:|---:|---:|
| night | cache from day kept | 126 | 97 first frame, 108 over the run (the same as day) | 19.8 | 54 |
| night | repeat | 68 | 97 first frame, 108 run | 18.7 | 24 |
| path tracing | fresh install (new user data folder, setup first) | 5688 | 152 (116 surface; 141 in the first frame) | 53.9 | 207 |
| path tracing | kept | 518 | 152 | 60.5 | 156 |
| path tracing | shader cache from earlier runs (a folder an earlier batch had filled; not a fresh install) | 3082 | 152 | 53.7 | 131 |
| path tracing + night | cache kept | 582 | 152 | 85.3 | 191 |

Night adds no pipelines (only light and fog values change), so it costs nothing at first use. Path tracing adds 43
surface pipelines and its first frame stays at about 520-550 ms with the cache kept (raster 64 ms): the ray tracing shader and
acceleration structure builds of the field are not in the engine's pipeline cache and are paid at every field load
(behind the loading screen). Path tracing on needs the startup file read by a non-editor build or the project override
enabled: the editor binary ignores it unless the project override for the editor is set. The runs set it; this change does not.

## Skill effects (every skill of Knight 101*, Wizard 103*, Archer/Ranger 105*, 312 effect files, one at a time, level 1)

| round | total play ms | worst frame ms | pipelines | textures loaded | frames over 50 ms |
|---|---:|---:|---:|---:|---:|
| first play, fresh install | 3370 | 399 | 132 (66 surface) | 610 | 34 |
| first play, cache kept | 3622 | 216 | 132 | 610 | 52 |
| repeat | 366 | 111 | 0 | 0 | 23 (kept run: 7) |
| after a field change | 339-515 | 63-71 | 0 | 0 | |
| first play after the game's own effect preload, fresh install | 341 | 99 | 68 | 7 | 55 (all effects 0 over 20 ms play call) |
| first play after the game's own effect preload, cache kept | 307 | 47 | 68 | 7 | 0 |

Median first play is 3.4 ms; 55 effects take over 20 ms. The 37 effects that compile pipelines have a 82 ms mean worst
frame fresh (50 ms kept) against 34 ms for the rest. Worst fresh: Knight HolyStrike cast 399 ms (6 pipelines), CrossSwing
cast 330 ms (10 pipelines, 208 ms play call even kept: model and texture build, 13 textures), TornadoSlash 269 ms. The
cache kept removes the compile stall (HolyStrike 399 -> 24 ms) but not the build (CrossSwing 208 -> 207 ms play call).
The preload the live field load already runs (216 files in 0.9 s, behind the loading screen) takes the first round from
3.4-3.6 s to 0.3-0.34 s with the cache kept and on a fresh install alike: it covers the CPU build (models and textures).
It loads files and draws nothing, so the 68 pipeline compiles still happen at first play (the same count fresh and kept).
On the fresh install the preload row's worst frame is 99 ms against 47 kept, and the effects that compile pipelines show
no worse a worst frame than the rest here (27 ms mean for 38 with pipelines, 33 ms for the other 274; the display's own
noise is that size); the compile cost of a first cast on a fresh install is therefore not isolated by this run. What is
left are effects the preload does not list.

## UI windows (20 windows opened once, then again; `open` = the frame of the open call through 60 frames)

Three fresh runs and two kept runs; the last two fresh and the second kept run carry JIT ms (`jit_us`) and the open call's own ms.
First open mean worst frame: 129 ms fresh (first run), 54 ms fresh (second), 133 and 101 ms kept; repeat: 42-58 ms. The runs
disagree window by window by up to 250 ms in both directions (inventory 243 vs 47 ms worst frame in the first pair): on
this display those differences are frame noise and the machine's load, the means are what holds, and even the means move
by 2x between runs.

| window | open call ms fresh / kept | JIT ms fresh / kept | JIT methods |
|---|---:|---:|---:|
| inventory | 86 / 86 | 7.5 / 9.4 | 43 |
| my info | 34 / 60 | 12.5 / 17.5 | 90 |
| skill | 17 / 18 | 4.6 / 4.8 | 56 |
| quest | 13 / 41 | 2.8 / 5.4 | 19 |
| world map | 45 / 177 | 18.3 / 26.6 | 224 |
| shop | 111 / 193 | 7.1 / 12.6 | 69 |
| options | 19 / 41 | 4.6 / 10.5 | 60 |
| achievements | 92 / 197 | 4.1 / 12.9 | 29 |
| closet | 49 / 16 | 1.5 / 2.1 | 4 |
| ability | 10 / 26 | 1.6 / 1.0 | 8 |
| community | 16 / 29 | 2.8 / 2.5 | 21 |
| daily mission | 15 / 30 | 2.5 / 1.8 | 15 |
| fishing book | 30 / 98 | 9.5 / 11.6 | 125 |
| cash shop | 40 / 30 | 2.2 / 5.4 | 17 |
| black market | 1 / 1 | 0.8 / 1.1 | 3 |
| club | 12 / 41 | 1.3 / 2.6 | 5 |
| change job | 16 / 52 | 9.8 / 14.0 | 67 |
| ranking | 30 / 150 | 4.5 / 6.3 | 67 |
| fame | 17 / 70 | 7.6 / 8.7 | 61 |
| emoticon | 14 / 20 | 2.7 / 2.4 | 30 |

The open call is the CPU build of the window on the main thread: 0.8-111 ms fresh (mean 33), 1-197 ms kept (mean 69, the
machine was busier); the repeat open is 20 ms mean in both. JIT inside the first opens totals 108 ms fresh and 159 ms kept
over 20 windows (1,010-1,013 methods), 2-4 ms on the repeat (14-16 methods; the first two runs counted 12 on the repeat
and 977-981 first). Only 3 windows compile a pipeline (one each: options, fishing book, change job).

The black market's search offers item names from a table of the data. Global data has no such table, so the names are
collected from the item files: once per install, in the background and at low priority (0.7 s for 2,172 names out of 37,065
files), and kept as a 9 KB file that a later start reads in 1.4 ms. The search works without the offers until then.

## Causes, grouped

| cause | what it is | size | per |
|---|---|---|---|
| pipeline compile, fresh cache | renderer pipelines compiled in the first draw | 1.6 s Tria (5.7 s with path tracing) | once per install |
| pipeline compile, new material | new materials after the first field, new effect shaders | 20-130 ms a field, 25-400 ms an effect that is first played in the field | per new material, once per install |
| path tracing build | ray tracing shaders and acceleration structures | about 0.5 s | every field load, behind the loading screen |
| JIT | about 1,140 methods in the first frame of every start, 3-224 per window the first time | 100-240 ms at start (main thread), 1-27 ms a window | every start |
| first build of a window or effect | layouts, textures, models from the data (CPU) | 1-200 ms a window open call (mean 33-69), 5-210 ms an effect | per start |
| collections | gen 0/2 in a window open (closet, ranking, quest) | 60-120 ms | random |

Not a cause: day/night (no pipelines), the second and later fields (shared pipelines).

## Fix sketch (as planned before the fixes; what was built is in the next section)

1. **Warm the pipeline cache in setup.** The cache file is the engine's (`vulkan/pipelines.*.cache`, 20.4 MB after the five
   fields, effects and windows; 22.3 MB with path tracing; the shader cache beside it is 9.5 MB). It is keyed to the GPU
   and driver, so it cannot be shipped, but it can be built on the machine that plays: for players the setup scene is the
   project's main scene, a `Control` in the game window on the player's own GPU (the census harness ran it with
   `--headless`, which is why its rows show the compile in the first launch instead). While the setup step builds the UI
   code, draw one model of each material family and the effect shader families (the 66 surface pipelines the 312 effects
   add) in a `SubViewport`, then wait on the engine's not-ready bit (`pipeline_hash_map_rd_compilations_in_flight > 0`,
   in `servers/rendering/renderer_rd/renderer_scene_render_rd.cpp`, exposed as `PathTracer.PipelineCompilation`) with the
   bounds of sketch 2. The first launch is then the same as the repeat open. The warm-up must end with the cache saved
   (the engine writes it in chunks while compiling and at exit: check that a game closed during the warm-up keeps what it
   compiled, and consider a smaller `rendering/rendering_device/pipeline_cache/save_chunk_size_mb`, default 3; not
   tested). The loading-screen hold of sketch 2 stays only as the fallback for a cache that was invalidated (driver update,
   new GPU). Cost: setup seconds (1.6-5.7 s of compile on this card, paid once), 20-22 MB of disk. **Not measured**: no
   run drew the warm-up in setup; the numbers above are the first launch's compile frame, which this would move.
2. **Hold the loading screen until the compiles settle (fallback, and the wait for sketch 1).** 97 pipelines (21
   specialization) compile in frames 0-1 and 11 more in frames 2-300 of a fresh Tria. Godot 4.8's ubershader path draws
   with the generic variant while the specialized one compiles. Keep the loading screen up until `RenderingServer` reports
   no pipeline compilations pending. The bit only goes up when something draws, and any draw can start a new
   specialization (animated materials, particles, the day cycle), so a plain wait-until-idle can hold forever; and if the
   loading screen stops the field's viewport from drawing it never starts compiling. So: keep the field viewport drawing
   under the loading screen; release after 10 consecutive frames with the bit clear, or after a hard cap of 5 s (300
   frames), whichever comes first; log when the cap fired; query the bit once per frame and only while the screen is up
   (it is a render-thread round trip). Expected: about 2 s once per install on this card, zero disk.
3. **JIT.** Makes no difference between fresh and kept, so it is not a cache question: ReadyToRun-compile the game's own
   assembly (the 21 libraries already are) and the window code. The census ran Debug game assemblies, so the Release number
   must be re-measured before this is built; the `MS2_R2R` hook exists. Measured main-thread JIT: 100-240 ms in the first
   frame of the process, 108-159 ms over the first opens of 20 windows (largest: world map 18-27 ms, my info 12-18 ms), so
   the gain is real at start and small per window.
4. **Windows.** What stays after JIT: the first build of a window (the open call, mean 33-69 ms, up to 200 ms: achievements,
   shop, world map, ranking). A hidden pre-build of the common windows in idle frames after the field is shown moves it
   out of the click, at a RAM cost per window: measure the RAM per window before choosing which windows.
5. **Effects.** The preload the live field load already runs covers the CPU build of the player's own book (3.4 s -> 0.34 s
   fresh). The effect shader families belong in the warm-up of sketch 1: the preload loads files and draws nothing, so the
   68 compiles stay at first play. Only a class change or a party member's skill brings an effect the preload did not list.
6. **Path tracing.** The 0.5 s per field load is the engine's ray tracing build, not the pipeline cache; leave behind the
   loading screen, not fixable by a cache. The first launch compile is larger (5.7 s fresh on this card): this is the
   case for the setup warm-up, with path tracing on the warm-up must run with it on.

## After the fixes

Same card and display; Tria, 900 frames, `first field frame` = the frame after the field node is first drawn.

| case | before | after | what moved |
|---|---|---|---|
| fresh install, first field frame (raster) | 1,745 ms | 90 ms (kept folder: 73 ms) | the compile, to setup |
| fresh install, first field frame (path tracing) | 4,758 ms | 599 ms (kept folder: 566-616 ms) | the compile, to setup |
| setup, once per install | - | 12-17 s raster, about 33 s with path tracing, pipeline cache 19.7 MB | warm-up |
| fresh cache without the warm-up (driver update, new GPU): loading screen | field shown while its first frames compile (1.6-2.0 s) | held 1.6 s (25 of 36 frames compiling), then shown | the compile, behind the loading screen |
| kept cache: loading screen | - | not held | - |
| Release export, 20 window first opens, main-thread JIT methods | 665-681 | 592-597 | JIT work, into the export's image |
| Release export, first 300 field frames, main-thread JIT methods | 236 | 200-206 | JIT work, into the export's image |

1. **Setup warm-up** (`game/scripts/PipelineWarmup.cs`). Setup loads the start field in the play scene (`res://ui/hud.tscn`)
   under a cover with the sound muted, waits for the load and for the compiles to settle, and goes on to the game. It
   runs once per GPU, driver, engine build and shader sources (a hash made at build over the shader files and the C#
   files with shader code, `game/msbuild/ShaderSources.cs`), and once more for each multisampling and path tracing
   setting on them (one line each in `user://pipeline-warmup.txt`). The cover takes the input and shows the time so
   far; while the window is minimized nothing is drawn, so nothing compiles, and the wait starts over. The
   pipeline cache save chunk is at its least while it runs, and six tiny compute pipelines at the end make the engine
   write the last compiles, so a game killed after setup keeps them. With path tracing on, the warm-up runs with it on
   and covers sketch 6's first launch. The same-camera shots of the field before and after match.
2. **Loading screen hold** (`game/scripts/PipelineWait.cs`). The fallback for a cache the warm-up has not filled: the
   loading screen stays up while the field draws under it, until 10 frames without a compile or the cap (300 frames,
   5 s), as sketch 2.
3. **JIT.** In the Release export the game's own methods already come from ReadyToRun images; what the JIT still compiled
   at a window's first open was the framework's generics over framework types (`Dictionary<int, long>`,
   `SortedDictionary`, `ConcurrentDictionary`, Linq over the game's lambdas) that the libraries call: their own images
   cannot hold that code. The ten `Ms2.*` libraries joined the export's composite image, which held some of them:
   main-thread JIT over the 20 first opens went down to
   about 60-90 ms in all and at most about 25 ms a window (world map, fame); the repeat opens JIT 12-16 methods (2-3 ms).
   A crowd of 30 dressed players coming into view still waited for a few hundred methods, 18 and 42 ms in one frame. Now each
   assembly has its own image, compiled as one version bubble with everything the export ships and with these generics in it
   (`Ms2AppBubble` in `game/MS2Godot.csproj`, why not in one image is told there): over the first crowds of 3, 1, 5, 15 and 30 players
   the JIT compiles 115 methods in place of about 575 (36 ms in all; 170-295 ms before).
   Code of the libraries that the game's own never names is named in `game/scripts/PrecompiledGenerics.cs`, for the image to hold it;
   the default comparers of structs and enums are made by reflection and no image holds them: a worker runs them there once while
   the first field loads (a session's first level ups compiled about 90 methods).
   What stays: generics made from types only known at run time, from the per-install UI code, and from code outside the
   game's. Package cost: 33 MB more installed. The generics are in the game's own image alone: with a copy in
   each library's image it was 82 MB, and saved the main thread 10 ms over all those crowds and 11 ms over the first opens of 20 windows
   (45 in place of 34 ms). Tried again over whole sessions (login, field change, boss, drops, bag; two pairs): in four minutes of play the
   main thread compiled for 21 and 26 ms in place of 47 and 39, at launch for 144 and 131 in place of 179 and 285, spread over 14 s; the
   worst 50 ms of play held 1.6 and 5.1 ms of it in place of 8.3 and 6.0. For 52 MB more installed (16 MB in the package) that is still left out.
4. **Pipelines for a target nothing draws into** (engine patch 0064). With `rendering/transparency/saturate_each_blend` the
   see-through draws go into an 8-bit target, but the engine also compiled each of them for the 16-bit target of the scene.
   Only the viewports with that setting off (glow, heat shimmer, HDR output) use those. The patch compiles them only for the
   layers these viewports see, whether they are drawn yet or not, so their first frame still finds them ready.
   First starts with cold caches, the engine without and with it in turn, eight pairs on two data sets: 213 pipelines
   became 179, and the shader compiler's CPU time fell by 10 to 27 s of 80 to 110 s in every pair. The wait itself
   (7 to 16 s on 32 threads) moved by less than it differs between two runs.
   A surface that moves to a layer of such a view later gets its pipelines at the move; one that is missing all the same is made at
   the draw, which waits for it, so a picture is late and never wrong (`res://tests/alpha_stand_ins.tscn`). HDR output switched on
   in play turns the 8-bit pass of the main view off: every see-through surface of the field then gets its second pipeline in that
   frame, once (about 0.3 s more for 48 new ones); switched on before, they are made behind the loading screen.
   Patch 0106 does the same for the opaque surfaces: a view drawn in the colours of the screen (docs/render-thread.md) gets their
   8-bit pipelines, any other view the 16-bit ones, and only a surface seen by both kinds of view has both.
5. **Not built**: the window pre-build (sketch 4; the open call's own build, 30-175 ms in a window's worst frame, is
   now the larger part of a first open), and the effect shader families in the warm-up (sketch 5; the warm-up field
   draws the start town's effects, not the 312 skill effects).

## Small files read ahead of play

The game's thread still reads a few kilobytes at a time from small files in play: an npc's emotions, a reward's row, a window's layout
at its first open. An SSD sleeps after a tenth of a second without work, and the next read then takes 5 to 15 ms, on some drives 18
to 60. So a thread of its own (`game/scripts/FileCacheStart.cs`) reads these files once at the start and once more at each
field's load, and keeps nothing: `Xml.m2d`, the UI's layouts and `Character.m2d`, 222 MB on the Korean client, about 100 MB more on the global one.

- **It is a help and no promise.** The system holds the files in its file cache, and may take them out at any time. On a machine that builds
  beside the game it did so after half a minute to two minutes with 20 GB free. Two pairs of sessions with a cold cache, reads of these files over 1 ms on the
  game's thread after the launch: 0 and 6 (20 ms) with it, 4 and 12 (23 and 54 ms) without. The game's own memory does not grow; task
  managers show the files as cached memory.
- **Memory.** It takes a sixteenth of the free memory at most, and never more than 512 MB; a group of files that does not fit is left out. A phone with little
  free memory reads the tables or nothing. On the global client the tables alone need 3 GB free.
- **Slow drives.** A drive that gives less than about 300 MB/s (a hard disk, a memory card, a network folder, an SSD that others keep busy) is found by its first
  16 MB. It is then left alone while a field loads, and for three quarters of the time otherwise. After 15 s of reading the rest is given up. This
  is checked with a clock of the test's own (`FileCacheWarmerTests`) and was not measured on a real hard disk, nor on Windows.
- **The log says it**, one line at the start and one for each field: `file cache: 503 files, 222 MB read ahead in 340 ms (room 512 MB)`, or why nothing was read.
- **Emotions of other players** follow the same rules (`game/net/RemoteLayer.EmotionPrefetch.cs`, `SparingReads`): the voices of each gender and job that is
  in view are read once in a field and not kept, about 2 MB each and 35 to 43 MB when every job is there, up to a sixteenth of the free memory of their own.
  The read stops between two files while a field loads or a new player's skills are made ready, and on a slow drive also for a new player's gear.
- **The own player's emotions** go through the same worker when the player is bound to the field: its voices and sequences are read once and none is
  held ready, so the first play still parses its own sequence. What was read for it is not read again for others of its gender.
- **`MS2_FILE_CACHE=0`** in the environment turns it off, that of the emotions' voices too.

## No pipeline compiled in play

What still compiled in play after the fixes above, with empty caches on a real display (a boss fight, a skill, a hundred items on the
ground, a crowd): the load readied the models it knew, and these were not among them.

| moment | frame | cause |
|---|---:|---|
| a hundred items fall / fade | 474 / 410 ms | the item models were read and compiled with the first one that fell, their fade's forms with the first that went |
| a monster with a new glow form appears | 86-99 ms | its glow form was made ahead for the 8 bits of the world's view, not for the glow pass's float target |
| first shots into a crowd | 82-89 ms | the particle quad of a mirrored placement (the other cull side) |
| first bow skill | 61-64 ms | the strips of swooshes and beams, which no model names |
| a boss skill's first hit | 35-85 ms | its hit effect is turned along the hit, mirrored for half of all directions (the other cull side) |
| the same hit, on the player's body | 3 pipelines | the glow twin that a hit's chaos light layer makes for each mesh was readied for portraits only, and nothing readied a body the main thread reads itself (the own player) |

**The list.** `res://tests/shader_form_scan.tscn` reads every model, effect and item of a data set and writes each shader form it can
draw in to `game/shaders/shader_forms.txt`: 836 forms (170 field, 258 character, 343 effect, 65 glow; 2,050 with their vertex formats)
from 29,262 files of the Korean data; the 817 of the Global data are all among them. A scan takes 13-15 s and fails on a form the list lacks.
A vertex format counts as part of a form: the engine gives every surface with normals a tangent too, and a list without it compiled the
field's forms for a layout no mesh has.
`shader_compile` draws every one of them.

**Setup** compiles the whole list once, after its field, on workers. The list alone / the whole warm-up, one run each:

| what is cached | RTX 3060, 16 workers | RTX 3060, 8 threads | Radeon integrated (RADV), 8 threads |
|---|---:|---:|---:|
| nothing | 36 / 46 s | 54 / 69 s | 86 / 102 s |
| the engine's compiled shaders (`shader_cache`) | 35 / 45 s | 48 / 60 s | 75 / 93 s |
| those and the driver's pipelines | 5 / 14 s | | |

The compiled shaders are the same for both cards (0 of 601 files rewritten when moved from one to the other), so they could be shipped. They
are not: 93 MB (529 files of the scene shader, 391 different ones) would save 12-14 % of a step that runs once; the driver's own compile is the
rest, and that is each machine's own. Phones keep the start field's pipelines alone: the list takes about 7 minutes of
a desktop processor's time over all threads and 0.6 GB more memory at its end, too much for a phone of 4 GB.

The step shows how many of the list are made. It ends after 45 s even if the list is not done: the forms are in the order of how many of the
data's models use them, and the rest is made by two workers while the login and the character list stand. They stand still while a field is
there. On 8 threads the first setup ends after 46 s with 435 of the 727 made, on 4 cores (AMD graphics) with 162,
and the rest is there 82 s later. The stamp that ends setup for good is written with the last form, so a game that is quit before that goes on where it was.
A minimised window makes the same files as a shown one (332 of 332 for 300 forms): the engine draws its views while something waits for upload
and leaves out the picture on the screen alone.

| start (RTX 3060, 16 workers) | setup | list | compiled files written |
|---|---:|---|---:|
| the first, the step cut at 20 s, quit 6 s into the login | 20 s | 164 of 727 | 289 |
| the second | 20 s, then 54 s beside the login | 400, then 727 of 727 | 322 |
| the third | none | | 0 |
| after an update that changed one shader text (11 forms) | 12 s | 727 of 727 in 5.1 s | 14 |

**Memory** (resident, Linux, one run each, at the login after setup): 4.0 GB at the most and 3.33 GB from 3 s after setup on, when the game gives
back once what was freed and glibc keeps in the heaps of the threads (`NativeHeap`, under 0.1 s, not when a field is there or loads by then).
It was 4.4 and 3.73 GB while the list held every form's text and shader; now a worker makes the text of the form it is at. With an empty
list it was 3.8 GB before the memory was given back, for setup loads a field too. Fewer workers do not lower the peak (4 workers 4.47 GB, 16 workers 4.40 GB, before
that change). Not measured on Windows, whose heap is another.

**Behind the loading screen** a worker readies what no model of the load names (`PlayShaders`: quads, strips, ground markers, bars, blob
shadows) and all item models (`DropModels`). A shader that only the glow or the shimmer pass draws carries its layer
(`ShaderStore.OnLayer`), and a stand-in on that layer is shown to the renderer for two frames.
The character list reads bodies before a field has the glow pass's view: what it asks for on that layer is kept, and made once the view was
drawn (`ShaderStore.ViewMade`).

**The checks**, all counted, none timed: `drop_many` (a hundred items fall and fade: 0 pipelines, was 8), `spawn_shaders` (twelve monsters
appear: 0, was one for each new glow form; then two bosses in the game's own layer: 0 that a draw waits for, 4 made ahead by the worker, 3 specialised
ones beside the drawing; each of the twelve is also given the chaos light layer of a hit, four are read before the glow pass is there, as the character list does, and the own player is dressed on the main thread and hit: 0), `npc_skill_pipelines` (the effects of an npc's skills
play as the client plays them, the turned ones mirrored too: 0, was 4 for npc 23000101; `-- --fields all --together 16 --part i/n` takes
every npc the fields can spawn). The stall recorder's last column has the pipelines of a frame by kind, for its sum counts those too.
`effect_build` (every effect file built and played beside one that writes everything: a new material is given only what differs from its
shader's defaults, 87,038 values for 197,924, and draws the same), `drop_still` (a dropped item's model without its unused nodes: 321 nodes for
579) and `npc_fade_share` (monsters that fade out together: one blended copy a material, not one a body) count what a crowd's death makes.

**In the engine**, for its next release: the 8-bit target of the see-through surfaces had another usage than a buffer in display colours, so a
view without display colours (a portrait, a character window, HDR output) compiled every see-through form at its first draw.
`drop_many -- --display 0` shows it (2 pipelines a draw waits for). A changed multisampling needs nothing (`-- --msaa 2`: 0).

**The loading screen is no longer for it.** Seconds from the field move to the closed loading screen, live client on a virtual
display with its caches kept, builds in turns, four pairs:

| field | before | after |
|---|---|---|
| Tria, first visit of the run | 2.24 (2.09-2.32) | 2.24 (1.92-2.58) |
| Ellinia, first visit | 1.20 (1.16-1.24) | 1.31 (1.18-1.43) |
| Ellinia, second visit | 1.24 (1.20-1.28) | 1.28 (1.23-1.33) |

Four more pairs after the list's memory was cut: Tria 2.37 (2.26-2.56) before and 2.31 (2.18-2.56) after, Ellinia 1.23 (1.17-1.29) and 1.27 (1.24-1.70),
its second visit 1.28 (1.23-1.34) and 1.35 (1.30-1.41).

About 25 ms of a load is new work of the main thread: the first copies of the item effects. The spread of the rest is in the
map's build, which did not change. A spawn behind the loading screen waits for its model only, not for the compiles
(`NpcLayer.Compiled`): waiting for both held the main thread for 0.9 s in Tria, in one frame, while the settle frames wait for
the engine's compiles anyway. A body that arrives in play still waits for both.

## On a real display

Xvnc takes 17-22 ms for a frame the real display draws in 2-6 ms, so every ratio to the median here (the spike count) is
inflated. Numbers that do not depend on the display: pipeline counts, JIT method counts and JIT ms (main thread), collections,
effect play-call ms, the window open call's ms (CPU; it also moved 2x between two runs on a busy machine). Numbers that will
differ: the frame-time medians, "worst later frame" under 100 ms, and the window first-open worst frames (they include a slow
frame of presenting the new window on Xvnc).
