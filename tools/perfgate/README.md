# Perf regression gate

One command measures the game's CPU-side cost, headless, and its render counts in a window (the gpu session). A second compares the result with the stored baseline and exits 1 on a regression.

```sh
export MS2_DATA="<the KMS2_DEV client>/Data" MS2_NIFXML="$PWD/external/nifxml/nif.xml"
tools/perfgate/run.sh SCRATCH            # the merge gate's run: setup + 2 sessions
tools/perfgate/run.sh --full SCRATCH     # setup + 3 sessions, as the baseline runs use
dotnet run --project tools/PerfGate -- compare tools/perfgate/baseline.json SCRATCH/run.json
```

The inputs are the merge gate's, the same as every suite's: `MS2_DATA` is the KMS2_DEV client's `Data` folder (not a restored one, not the raw KR Live client), and `MS2_NIFXML` is the `external/nifxml` submodule's `nif.xml`. Other inputs give other counts: a restored Data folder and another nif.xml moved 13 metrics, for example worldmap's kept objects from 1,978 to 966. So each session records the inputs' fingerprint, and so does the baseline. The fingerprint covers the `nif.xml` and `Xml.m2d` hashes, plus one hash over the pack indexes (every `.m2h` under `Data`, by path and content, in C-locale order; links are followed, so a restored Data folder of links has one too). `run.sh` checks it against the baseline's before it builds anything and exits 2 within a second when they differ ("inputs differ, rebuild the baseline"); `compare` checks it again and exits 2 the same way. `PERFGATE_BASELINE` names the baseline `run.sh` checks against (default `tools/perfgate/baseline.json`); the runs a new baseline is built from set it empty, which skips the check.

The run measures the committed code alone. `run.sh` exits 2 when an `override.cfg` sits beside `game/project.godot` or the Godot binary (Godot loads it over the project settings: one with `rendering/pathtracing/enabled=true` made the first options open compile 10 more methods, 58 against a limit of 57, on code that measures 48), and it drops every `MS2_*` variable of the caller's environment except `MS2_DATA`, `MS2_NIFXML` and `MS2_PERF_GATE*`, printing the names it dropped.

`PERFGATE_ARGS` holds launch arguments for the setup and every session, for a comparison of two modes of one build (`PERFGATE_ARGS=--window-ui=classic` measures with the original windows) or for data with several languages (GMS2: `--language en`, else the setup waits at its language pick); a run for the baseline or the gate has none.

`SCRATCH` must be empty or must not exist. The run's temporary files go there too (`SCRATCH/tmp`, as `TMPDIR`). Run the gate in a heavy slot: it builds the game, then runs Godot five times (six with `--full`): setup, the headless sessions, the `level_up` session, and the gpu session on its own X display (`PERFGATE_GPU=0` skips that one). It only records times (`PERFGATE_TIMES=1` lists them against the baseline).

Exit codes, for `run.sh` and every `PerfGate` command:

| Code | Meaning |
|---|---|
| 0 | pass |
| 1 | a regression (`compare` only): a count metric past its limit, or missing from the run |
| 2 | a gate error: a bad or missing file, a session that failed or wrote no result, inputs that differ from the baseline's, or a baseline entry without a limit |

## What a run measures

`run.sh` does a fresh install (`setup.tscn` into `SCRATCH/xdg`). Then it runs three sessions of the offline field with the HUD (`hud.tscn` with `MS2_PERF_GATE`; `game/ui/HudScene.PerfGate.cs`). The first session is `install` (the first launch after setup). The next is `session` (a later launch); `--full` runs two of those. Each session runs with `--fixed-fps 60`, so it follows the same frame schedule whatever the frames' wall time:

- `field.<case>.*`: the field load, from process start to the first HUD frame. It covers wall time, bytes allocated on all threads, collections, engine objects and nodes, and JIT-compiled methods. `window_arts` is the number of native windows whose pictures were started by then (`NativeWindowArt.Start`): 0, they start after that frame. The session's log names what each art took on its worker.
- `idle.<case>.*`: 300 frames with no dialog open. `idle_3_open.<case>.*`: 300 frames with inventory, myinfo and skill open, and every frame the lookup a guide arrow at the open inventory makes (`FindGuideDialogOf(0x4e2d)` and its `Root`, one kept wrapper each). Each records:
  - bytes per frame on the main thread and on all threads, and collections;
  - the field effects' bytes per effect frame (`EffectInstance.Count`) and their µs per effect frame;
  - the median, 99th percentile (the 4th worst of 300) and worst frame time. A window's first frame is timed from the end of its start, so the harness's own census and full collections there are not in it (before, they were that frame's time and every window's worst: 13-20 ms in `idle`, 300-1000 ms in the live, move and remotes windows; the baseline's `frame_worst_ms` rows date from then).
- `idle_live.<case>.*` and `move.<case>.*`: the same 300 frames with the live HUD parts running: the nearest 4 field NPCs shown with HP bars and name tags, a damage number on an NPC every 20 frames and on the player every 45, a chat line every 30 frames from 4 fixed lines, and every frame the two lookups a guide arrow at the inventory makes (`FindGuideDialogOf(0x4e2d)`, `FindGuideDialog("InventoryDialog")`) with the inventory closed, as an arrow left up after the close asks them until the field changes (`GateChurn`). `move` also walks the player (`ScriptDriven`) round a fixed square, one side per 60 frames. Same records as the idle windows. The driver's own events (the walk, jump and cast records it enqueues) are allocated inside the window, so its bytes include them.
- `remotes_spawn.<case>.*` and `remotes.<case>.*`: other players on the offline field (`game/ui/HudScene.PerfGateRemotes.cs`), fed through a `RemoteLayer` the events a live field's connection gives it. `MS2_PERF_GATE_REMOTES` players (default 20) are added at points of the own player's walk in the move window, wearing its offline look; `remotes_spawn` records the spawn (its bytes, objects, nodes and the Godot wrappers it left registered from the add until every player is shown, at least 10 frames and at most 600, as the field load's; entering players are held while workers read their gear, so the window covers the dress too; `frames` says how long it took). The `remotes` window is then 300 frames in which each player sends a walk record every 6 frames along that walk, each at its own place on it, a jump every 300 frames and a normal attack cast every 120, each on its own frame offset. Same records as the idle windows. The walk replays points the own controller reached, so no record puts a player inside a wall. Sessions recorded before this window have neither entry, and `compare` notes them as not in the baseline until a baseline is built with them. The `remotes` entry's `cast_prefetch` block counts the first-cast prefetch of the players' casts (sequences and effect files queued, read, taken, late, bytes held and read on the workers, sets refused by the 32 MB cap, tab skills left out by the per-player count or the field's budget). `MS2_PERF_GATE_REMOTE_JOBS=1` (off by default, not for baselines) makes the players a crowded field's: every job in turn, both genders, each with its job's first-rank skill tab at the table's max levels. `MS2_PERF_GATE_REMOTE_WEAPON=<item id>` (off by default, not for baselines) gives the players that right-hand weapon instead of the offline look's (an idle-effect one, as the staff 15200152 with its particles), and in the `remotes` window each puts it off and on again every 150 frames on its own offset, through the put-off and put-on a live field's packets give: the equip churn of a crowded field (models, idle effects and kfm models made and freed). `MS2_PERF_GATE_TOUCH=1` (off by default, not for baselines) turns the on-screen touch controls on for every window; the result's `touch` says whether they were drawn when the idle window began. `MS2_PERF_GATE_TURN=1` (off by default, not for baselines) turns the camera once round the player in the `move` window, so the objects in front of it fade out and back. The windows after it then draw from another angle: their `gpu.*` counts do not compare with the baseline.
- `hover_first.<case>.*` and `hover.<case>.*`: item tooltips (`game/ui/HudScene.PerfGateHover.cs`). `hover_first` is the session's first one, measured as an open is. `hover` is 300 frames in which every third frame fills and shows the tooltip of the next of 24 pieces of gear, compared with a worn one, and takes the last away, as the wheel turned over a full bag does; each piece was shown once before it. The rows are absent from sessions recorded before them.
- `skill_raise.<case>.*` and `skill_rank.<case>.*`: the skill window in use (`game/ui/HudScene.PerfGateSkill.cs`), 300 frames each. In `skill_raise` a skill goes a level up or down again every 5 frames (6 skills in turn, two levels each way); in `skill_rank` the other job rank's tree is shown every 10 frames. Both make the calls the window's buttons make, after a round of the same calls that is not recorded. The rows are absent from sessions recorded before them.
- `char_tab.<case>.*` and `char_stats.<case>.*`: the character window in use (`game/ui/HudScene.PerfGateCharacter.cs`), 300 frames each. In `char_tab` the next of the first three tabs is picked every 10 frames; in `char_stats` a stat of the player changes every 10 frames and the window shows the new record. Both follow a round of the same calls that is not recorded. The rows are absent from sessions recorded before them.
- `buffs.<case>.*`: the own buffs of a fight (`game/ui/HudScene.PerfGateBuffs.cs`), 300 frames. 12 buffs run beside the quick bar with their numbers, and every 20 frames the oldest ends and another of 20 kinds comes, as the server's packets bring them, after a round of all 20 that is not recorded. The rows are absent from sessions recorded before them.
- `target.<case>.*`: the target bar of a fight (`game/ui/HudScene.PerfGateTarget.cs`), 300 frames. A boss with 6 effects is hit every 20 frames, so its fill moves in every frame, after 40 hits from full to nearly empty that are not recorded. The own buffs of the window before are gone. The rows are absent from sessions recorded before them.
- `killcast.<case>.*`: the kill counter and the cast bar of a fight (`game/ui/HudScene.PerfGateKillCast.cs`), 300 frames, the session's last window. A kill every 20 frames takes the combo from 12 to 27, past the step to the next grade, while a cast of each of the bar's three ways runs, one of them broken off half way, after 60 kills through every grade and eight casts that are not recorded. The target bar of the window before stays, and is not hit. The rows are absent from sessions recorded before them.
- `level_up.<kind>.<first|repeat>.*`: a level up, in a session of its own (`game/tests/LevelUpCheck.cs` with `--gate`, one run after the sessions above, about 15 seconds). The same field and HUD stand under a live session on no socket, with an old character's bag (540 items), trophies, quests and quick slots, and get the packets a server sends at a level up. The kinds: `own`; `skills`, an own one that also teaches skills; `other`, another player's; `adventure`, the adventure level. Each level up is 120 frames; `first` is the kind's first one of the session, `repeat` all later ones. The character has its skill book before the field settles, as on a field entry: the effects of its skills are read ahead by workers, and a book that first came with a level up would put that work into whichever one is running when they are done. The timers of the HUD, the field's balloons and the effects run by the count of frames (`MS2_PERF_GATE_CASE=level_up`, which `run.sh` sets), so an effect's delay ends in the same frame each run, and what the client sends is encrypted and dropped. `frame_bytes` is the most the main thread allocated in one of its frames, the frame a player feels. `frame_worst_ms` is only recorded, like every time.
- GC wrappers, in every idle, live, move and open window: `wrappers` (Godot wrappers the DisposablesTracker holds at the window's end minus at its start: created, not disposed, not yet finalized), `finalized_godot` and `finalized_other` (what the window's closing full collection removes from the tracker: GodotObjects, and Variant disposers, StringNames, NodePaths, Arrays, Dictionaries), and per frame for the 300-frame windows. In the open windows these three are recorded in the JSON and not checked: they split the same garbage by when a collection happened to run (a worldmap first open showed `finalized_other` 10 in three runs and 207 in the fourth), so the gate checks `wrappers_kept` instead, `wrappers` minus both finalized counts: what the open left registered after a full collection (worldmap first open 2217 in every run, its repeats 1943/1949). A leak of Variant disposers or Dictionaries per call (a string key into a Godot Dictionary, a `Variant` made per read) shows here and not in bytes. `wrapper_types` in a window's JSON (not checked) names the types that grew. `MS2_PERF_GATE_ATTRIB=1` adds `attrib`, wrappers per C# node's process/physics call (a diagnostic; it adds nodes, so not for a baseline run). `gen0`/`gen1`/`gen2` are checked in every window, the live and move windows' included.
- `open.<dialog>.<install|session|repeat>.*`: covers inventory, myinfo, skill, quest, worldmap, shop and options. Each dialog gets its first open of the session (`install` or `session`), then 3 repeat opens. Each open records:
  - bytes, collections, JIT-compiled methods and time, from its toggle to the end of the third frame after it;
  - the engine objects and nodes it added;
  - `kept_objects`, the objects still alive 35 frames after its close.
- `opens.<install|session|repeat>.sum_ms`: every dialog's open time, summed per session.

Every window starts 15 frames after a full collection, and its object counts are read after one. So a window's collections come from its own allocation, its object counts are live objects, and finalizer frees from earlier garbage don't land in it. Two once-per-session costs are moved out of every window, and one clock is fixed to frames, in the gate session only:

- The HUD clock is fixed, so its once-a-minute redraw never lands in one.
- AS3 `getTimer` reads each movie's frame clock (1000/60 ms a frame), not real time. A dialog's close tween times itself by `getTimer`; on real time it ended after ~100-390 ms of wall time, which was anywhere from 1 to 34 frames depending on how fast frames ran, and when the 35 frames before `kept_objects` ran faster than the tween, the whole dialog was still alive and counted as kept (a quest repeat read 408 for 0, a shop open 1475 for 33). On the frame clock every close ends on the same frame each run. Each open's JSON has `close` (not checked): `frames`, the frame after the close at which the dialog's nodes were gone (-1 if not before the read), `wall_ms` for the same, `window_wall_ms` for the 35 frames, and `kept_nodes`.
- The world map's field pictures come from worker threads. The session stays on the frame before the first close for 120 frames, and longer while pictures are missing (at most 600; `close.art_frames` in the open's JSON says how many it waited). The number is the same each time because the field goes on meanwhile: a wait of 20 to 40 frames, as long as the pictures took, moved what runs in the field against every later window. Without that wait, the pictures that were late at the first open's close were kept by the first repeat instead, and the two rows moved against each other by up to 130 objects.
- GodotSharp's wrapper tracker (`DisposablesTracker`, a `ConcurrentDictionary`) is grown past twice its size after the field load. Its one growth in a session rebuilds every entry, about 3.3 MB at the field's ~60,000 wrappers. Before this, that rebuild landed in one of the first 8 opens, whichever crossed the growth point. If the pre-grow fails (GodotSharp no longer has the tracker), the session quits without a result and `run.sh` exits 2.

`run.sh` also pins the gen0 budget (`DOTNET_GCgen0size=0x3000000`, 48 MB). The runtime otherwise derives it from the CPU's cache size, so the collection counts would depend on the machine. 48 MB is the runtime's default cap (`GCGen0MaxBudget`), the value a large-cache CPU gets anyway.

## What is checked

`compare` checks the **counts**: main-thread bytes, objects, nodes, kept objects, collections, and the methods the main thread JIT-compiled. It holds each at its worst value.

It records the following without checking them (`PERFGATE_TIMES=1` prints them against the baseline):

- **Times**: the machine's load moves them several times over.
- **JIT methods on every thread**: the tiering thread's recompiles land in a window or not. myinfo repeats saw 30 to 157.
- **Bytes on every thread** in an open or idle window: the install session's background cache build lands in whichever window it overlaps. Inventory's install-session first open saw 36 to 371 MB.
- **Collections in the install session's windows**, for the same reason: they are process-wide.

The field load keeps its all-thread bytes and collections checked. They are the only counts it has, and their spread is in the baseline.

## The gpu session (`gpu.*`)

After the headless sessions, `run.sh` runs one more session, `gpu`, in a 1280x720 window on an X display of its own: `Xvnc` on the first free display from `:600` to `:640`, never the desktop's, with no VNC network port (only an owner-only socket in the scratch folder). It renders with Vulkan (Forward+) at `--fixed-fps 60` with vsync off. So each frame's GPU work is measured, not the display's rate, and it follows the headless sessions' frame schedule. The session's result must name the GPU (`device`, for example `NVIDIA GeForce RTX 3060 (NVIDIA, DiscreteGpu) vulkan 1.4.357 forward_plus`) and load the same precompiled libraries, or `run.sh` exits 2. `PERFGATE_GPU=0` skips the session. `compare` then notes the `gpu.*` rows and does not check them. It does the same for a run whose device is not the baseline's (`gpu_device`): another GPU or driver draws and allocates differently. A run that differs from it only in the API version (`1.4.357` above, which moves with every driver update) is still checked, with a note, so a driver update does not turn the rows off.

Only the session's render rows are kept. Its CPU-side counts are not, because a windowed session's differ from the headless ones the other rows hold. The rows come from `game/scripts/RenderProbe.cs`, the same probe `MS2_FRAMEPROBE=1` prints in a normal run:

- `gpu.<idle|idle_3_open|idle_live|move|remotes|hover>.*`: the window's 300 frames.
- `gpu.open.<dialog>.*`: frames 10 to 49 of each dialog's first open (the open itself, and the measured time's 2-frame lag, are past by frame 10).

Each window records:

- `draw_calls`, `primitives`, `objects_drawn`: per frame, the window's worst. They are checked.
- `video_mem_mb`, `texture_mem_mb`, `buffer_mem_mb`: at the window's end. They are checked.
- `gpu_avg_ms`, `gpu_max_ms`: the GPU time of the viewport's frame. They are recorded only.
- `render_cpu_avg_ms`, `render_cpu_max_ms`: the render thread's CPU time for culling and draw submission. They are recorded only.

The baseline's 10 runs (one gpu session each, on an RTX 3060 shared with other jobs) gave the same texture and buffer memory in every run, and the same draw calls, objects drawn and primitives but for two runs (one with 1 draw call, 1 object and 2 primitives less in `open.skill`, one with 38 of 600,000 primitives more in `move`). Video memory has two or three values 4 MB apart in a window; the cause of that step is not known. The times move a lot, since other jobs use the GPU too, and are recorded only. The rows below are those runs' highest counts and the range of their times.

| Window | Draw calls | Primitives | Objects drawn | Video / texture / buffer MB | GPU ms avg (worst frame) | Render CPU ms avg |
|---|---|---|---|---|---|---|
| `idle` | 632 | 578,069 | 2,219 | 277.2 / 165.0 / 52.2 | 1.7-5.6 (3.3-18.4) | 1.2-2.7 |
| `idle_3_open` | 959 | 589,415 | 4,360 | 337.0 / 215.8 / 56.0 | 1.5-2.6 (3.9-16.4) | 1.2-2.7 |
| `idle_live` | 651 | 578,815 | 2,661 | 307.8 / 189.1 / 53.6 | 1.4-2.5 (4.1-13.9) | 0.8-2.6 |
| `move` | 669 | 599,758 | 2,678 | 307.8 / 189.1 / 53.6 | 1.5-2.3 (4.3-15.1) | 0.9-2.7 |
| `remotes` | 1,074 | 738,486 | 3,343 | 313.5 / 191.9 / 56.4 | 1.6-2.5 (4.0-19.2) | 1.2-2.9 |
| `open.inventory` | 707 | 579,357 | 2,956 | 279.4 / 167.1 / 52.2 | 1.2-4.9 (2.3-14.4) | 1.2-1.8 |
| `open.myinfo` | 736 | 586,689 | 3,028 | 297.0 / 175.9 / 56.0 | 1.7-3.3 (3.5-12.3) | 0.8-2.9 |
| `open.skill` | 782 | 579,101 | 2,816 | 304.2 / 185.5 / 53.6 | 1.6-4.4 (3.5-12.9) | 0.7-3.0 |
| `open.quest` | 673 | 578,683 | 2,618 | 289.2 / 170.5 / 53.6 | 1.3-6.3 (2.9-11.7) | 1.2-3.2 |
| `open.worldmap` | 1,095 | 586,927 | 6,741 | 323.7 / 205.0 / 53.6 | 1.7-6.4 (3.4-21.1) | 0.7-3.9 |
| `open.shop` | 843 | 581,605 | 4,074 | 319.6 / 200.8 / 53.6 | 1.3-2.7 (2.9-6.2) | 0.7-5.5 |
| `open.options` | 737 | 579,765 | 2,998 | 307.8 / 189.1 / 53.6 | 1.4-4.5 (2.9-13.3) | 0.8-5.9 |

`PerfGate baseline-add tools/perfgate/baseline.json gpu. RUN...` makes only the rows that start with the prefix, and keeps every other row and its limit as it is. The runs' inputs must be the baseline's. It records the prefix and the run count under `added`, and the runs' device as `gpu_device`.

## Limits (`PerfGate baseline`)

The baseline is built from several runs (`PerfGate baseline OUT RUN...`). A count's limit is the baseline max plus the spread the baseline runs showed plus a floor, so no limit is closer to the max than its floor. The floors are:

| Kind | Floor |
|---|---|
| bytes | 2% or 16 KB |
| bytes per frame (300-frame windows, main thread) | 5% or 64 B |
| bytes per effect frame | 5% or 8 B |
| objects, the remotes spawn's wrappers | 3% or 16 |
| nodes | 4 |
| kept objects: first opens, and each dialog's first repeat (`open.<dialog>.repeat1.kept_objects`) | 3% or 64 |
| kept objects: the later repeats (`open.<dialog>.repeat.kept_objects`) | 3% or 16 |
| JIT methods (main thread) | 2% or 8 |
| collections, atlases the main thread read itself (`atlas_main_reads`) | 2 |
| the ones of them nobody had named to read ahead (`atlas_main_unnamed`), the textures it decoded itself (`texture_main_decodes`), the window pictures it made itself (`pictures_unasked`) | 0 |
| native windows whose pictures were started in the field load (`field.*.window_arts`) | 0 |
| wrappers and finalized per frame (300-frame windows) | 5% or 0.1 a frame |
| wrappers kept after a full collection per window (opens) | 5% or 16 |
| draw calls, objects drawn (`gpu.*`) | 1% or 8 |
| primitives (`gpu.*`) | 1% or 4,096 |
| video, texture and buffer memory (`gpu.*`) | 2% or 4 MB |

The idle windows' wrapper counts have one more rule. In an install session the idle window can count only a fraction of what a later session's does (the present baseline has 0 to 0.06 a frame in both), and `PerfGate baseline` sets an install idle window's wrapper limits from the session case's worst plus the floor, not from the spread of that fraction. The floor is 0.1 a frame, but limits are rounded up to a whole number, so the limit is 1 a frame: a leak of one wrapper in every frame fails in `idle_3_open` and `idle_live` (0.02 and 0.06 without it), and can just pass in `idle`.

The noise behind the floors comes from the baseline's 10 runs (30 sessions, two runs at a time) of the same tree on a loaded machine:

- **Main-thread bytes:** the first open of the inventory and of the quest window is the same to 1 KB. Four others have a second value in some sessions: options 53 KB less (2 of 30), the shop 64 KB less (2 of 30) and once 198 KB more, skill 18 KB more (18 of 30), my-info 49 KB more (5 of 30). The cause of these steps is not known. The world map moves by up to 101 KB of 18.3 MB. Repeats stay within 41 KB of their median (7% of the skill window's 246 KB, 1.6% of the world map's 2.5 MB), but for one of the shop's 90, which was 109 KB over its 607 KB, also with no known cause. The idle windows' bytes per frame move by up to 5%, the walk's (`move`) by up to 13% (860 to 969 bytes a frame).
- **Atlases the main thread read itself** (`open.<dialog>.<kind>.atlas_main_reads`, and `atlas_main_unnamed`: the ones no dialog had named to read ahead): counts, checked like the rest. A first open reads every atlas it names on a reader, so a read-ahead that stopped working shows as more main-thread reads and fails here. The main thread's own reads use one buffer set it holds itself (`AtlasCache` `MainSet`), so their bytes in `main_bytes` do not depend on whether a full collection had cleared the shared spares. Where a reader has not come round yet (a loaded machine), the main thread reads the atlas itself: that is chance in one open, and the limit's 2 allow it. When every open of a row with several values reads more there than the baseline's ever did, a read-ahead lacks an atlas, and the row fails whatever its limit. An open that read more atlases there than the run's least open of that dialog and kind (first, repeat) gives `main_bytes` without those reads' own bytes: `atlas_main_reads` counts them. What every open reads there stays in `main_bytes`.
- **Textures the main thread decoded itself** (`texture_main_decodes`, in every window): the models' and effects' files whose pixels no worker had made ready when the main thread needed them. The count is the same in every run (0), so one more fails. Such a read shows in `main_bytes` or `main_bytes_per_frame` too, but those rows do not say what it was. In every window the game log (`s<n>.log` in the run's folder) names the last atlas and the last texture the main thread read itself (`the main thread read ... atlases itself`, `the main thread decoded ... textures itself`).
- **Pictures nobody asked for** (`pictures_unasked`, in every window): the native windows' and signs' pictures that a frame flattened, and the atlases it took for them, because the canvas's `Ask` does not name them. Each counts once in a session, at its first time, and the session's log names them (`pictures no worker was asked for`). The fix is a name in the `Ask`, not a wider limit.
- **Tables parsed on first use** (`cache_parses`, in every window; the session's log names them): the limit is 0, whatever the baseline holds. The setup step, which `run.sh` runs first, writes every table of `CacheStore`; a window that parses one and writes its file means a table the setup does not build. `SetupBuildsEveryTableCensusTests` checks the same thing in the source. A session of `hud.tscn` with no setup before it (a new build on an old data folder) reads high in its first opens for that reason alone.
- **JIT methods (main thread):** a repeat compiles 0 to 6 methods. First opens move by up to 11 from their median (inventory 157 to 171), and the field load by up to 47 of 10,590.
- **Objects:** a window's first open, its repeats and the other windows stay within 5 of their median, but for the world map's first open (65 to 87, median 75). The field load moves by 57 of 13,471.
- **Nodes:** every window has the same number in every run of a build, but for the tooltips' (`hover`, 18 to 20). So the floor is 4, whatever the count: one more node for each monster and NPC of the field (65) fails, and so does a window that gets a new part of five nodes. The second is no loss, but it needs its reason in a renewed baseline.
- **What does not follow the frames is held in a gate session.** A random effect part picks its child by a tick that the clock at the process start sets until the first cast: the gate sets it to 1 (`GateFrameClock`), so each session's steps make the same effect nodes. The field music keeps its segment (`FieldAudio.GateHoldMusic`). A 3D sound goes through all of the client's own work, but the engine does not play it, and it ends after its length by the game's clock (`FieldAudio.GateHold3d`): the engine's playback object lives as long as the audio thread mixes, which is wall time, and moved every window with a step or a hit in it by -10 to 33 objects. So the gate does not measure the engine's own playing of a 3D sound. The twenty other players are shown 8 frames after their add, and the main thread waits there for the workers that read their gear (`RemoteLayer.GateHoldFrames`): shown as soon as the workers were done, they landed up to 3 frames apart from session to session, and so did the ends of their steps' effects. An effect that has ended is used again and one that has not is not, so the character tab's window made one effect of 16 objects more in some sessions.
- **Kept objects:** every open, first or repeat, stays within 5 of its median. A leak the size of worldmap's first open (443 kept) fails either way.
- **Collections:** exact, except in the field load, which moves by up to 2.

Leave-one-out over those 10 runs (a baseline from 9, compare the 10th) passes 9 of 10. The other fails on one row, the shop's repeat of 715 KB named above (limit without it 631 KB). The baseline of all ten has seen it, so that row's limit (842 KB) is wider than its other 89 opens need. Build a baseline from 10 runs, not fewer: a step this rare is easily missed.

**Runtime:** a `--full` run took about 6 minutes in the baseline's runs, two at a time: setup about 40 s, 25 to 40 s per session, and the gpu session about 4 minutes. The gpu session renders every frame in the window, and on the gate machine copying each frame to the `Xvnc` display is most of a frame's cost. With other work on the machine it has taken up to 570 s; it is stopped at 600 s. That excludes the build and any wait for a heavy slot.

## Changing the baseline

`tools/perfgate/baseline.json` changes only in a commit that carries a `Perf-baseline: <reason>` trailer, and the reviewer has to accept the reason. `tools/perfgate/check-trailer.sh RANGE` lists every commit in RANGE that touches the baseline (or `spread.json`, the frame times' limits), with its reason, and exits 1 if one has no reason. A merge whose baseline equals one of its parents' (it takes a baseline that already has its reason) is listed as such and needs no trailer; a merge that makes a new baseline does. It also checks the identity of every commit in RANGE: author and committer must both be `riyukuro <68317883+riyukuro@users.noreply.github.com>` (the merge gate and the push step refuse any other), and each offender is printed with both identities. Every commit of that identity must also carry a `Co-Authored-By` trailer that `git interpret-trailers --parse` finds: a trailer line glued under the prose, with no blank line before it, is prose to git and fails. Exit codes: 0 good, 1 a baseline commit lacks the reason, 2 missing or bad RANGE, 3 a commit has another identity, 4 a commit has no parsed `Co-Authored-By` trailer (3 wins over 4, 4 over 1). To make a new baseline, run the gate with `PERFGATE_BASELINE=` (empty) on the new tip several times (the current one has 10 runs; with fewer, the idle windows' spread is short) and build the baseline from those runs:

```sh
dotnet run --project tools/PerfGate -- baseline tools/perfgate/baseline.json R1/run.json R2/run.json R3/run.json
```

Use `--full` runs, or mix them with plain runs: either way every metric gets values from both cases.

**Reasons.** `baseline.json` has a `reasons` map: a name of rows (`*` stands for any text) and why their limit is as high as it is. It is written by hand, and a baseline made over the old file keeps it (a reason whose rows are gone is dropped, with a line that says so). Every limit that goes up by more than its own floor needs a named cause there. This lists them, and exits 1 when one has none:

```sh
git show origin/main:tools/perfgate/baseline.json > OLD.json
dotnet run --project tools/PerfGate -- raised OLD.json tools/perfgate/baseline.json
```

"The runs measured more" is not a cause. Find what the rows count first: `MS2_PERF_GATE_DUMP=1` prints what each window allocated by type and which wrappers it made. Then remove the cost, or name the feature it pays for.

## The spread of the frame times (`spread.sh`)

The gate's counts say how much work a build does, not whether the work falls in one frame. `tools/perfgate/spread.sh` measures that: how far the mean of the worst 1 % and of the worst 0.1 % of the frames is over the median, in ms, in five cases: a town crowd (`town50`), 100 monsters under attack (`mobs100`), three bosses under attack (`bosshits`), 300 items on the ground (`drops300`), and the gate's windows opened and closed in turn (`windows`). The limits are in `tools/perfgate/spread.json`.

```sh
tools/perfgate/census.sh -o OUT none                                    # a release export in build/census/export
tools/perfgate/spread.sh -e build/census/export -o OUT2                 # three rounds, about 5 minutes
CENSUS_ARGS="--gpu-index 1" SPREAD_CPUS=8-13 tools/perfgate/spread.sh …  # another GPU, six cores
```

It is run by hand and is not part of the gate: these are times, so they need a quiet machine, and they need a real display, or a layer that leaves the present out (on a test X server the copy of the frame is most of its time).

- Every run does the same work in the same frame (`--fixed-fps`): 900 frames to warm up, then 3,000 measured ones. Only the clock is read in a measured frame. The `census-spread-worst` line names the worst frames: the same ones in every run are the game's own work, others are the machine's.
- `windows` measures repeat opens. The first opens' worst frames are in a line of their own (`census-spread-first`), without a limit.
- A run's value is the median of its rounds. The limit is halfway between the highest value of the baseline's runs and the lowest one with 1 ms added, so a loss of 1 ms in the worst frames is over it. A value that moved by more than 0.4 ms between runs of the same build gets no limit and is printed only.
- The limits belong to one device, window size and number of cores. On another machine, or when other programs use more than two cores, the script exits 2: that is no result, neither good nor bad.
- The tool takes the values from the line with every frame's time (`census-spread-times`). A log with fewer times than frames, rounds of different lengths, or a run with another number of frames than the limits' (`MS2_CENSUS_FRAMES`) exit 2 too: the worst 1 % of another number of frames is another value.
- With only some of the cases on the command line, those are held to their limits and the others are named as not measured. New limits need all the cases that have rows.
- To see that a limit works, make a loss on purpose: `MS2_CENSUS_SPREAD_LOSS=1.5:20` makes every 20th frame wait 1.5 ms. A wait in frames that are not among the worst ones is hidden behind them: a limit on the worst frames cannot see it.

**The numbers.** Five runs with all cores and five with six cores on the RTX 3060 (in turn), three on the Radeon, all of one build on a quiet machine; a run is three rounds. The table has the lowest and highest run, in ms over the median, and the limit in bold where there is one (15 of 30):

| Value | RTX 3060, all cores | RTX 3060, 6 cores | Radeon, all cores |
|---|---|---|---|
| `town50.worst1` | 10.16-11.26 | 10.13-10.75 | 2.66-2.85, **3.26** |
| `town50.worst01` | 16.97-20.10 | 18.24-19.48 | 4.69-5.66 |
| `mobs100.worst1` | 0.54-0.74, **1.14** | 2.17-2.85 | 1.47-1.47, **1.97** |
| `mobs100.worst01` | 1.03-2.09 | 3.87-6.34 | 1.66-1.71, **2.18** |
| `bosshits.worst1` | 0.37-0.46, **0.91** | 0.69-0.90, **1.30** | 0.94-0.94, **1.44** |
| `bosshits.worst01` | 0.96-1.34, **1.65** | 1.31-1.73 | 1.06-1.08, **1.57** |
| `drops300.worst1` | 0.31-1.09 | 1.19-1.52, **1.86** | 0.68-0.70, **1.19** |
| `drops300.worst01` | 0.44-1.32 | 2.28-3.16 | 0.87-1.00, **1.43** |
| `windows.worst1` | 2.30-2.67, **2.98** | 2.87-3.26, **3.56** | 1.26-1.42, **1.84** |
| `windows.worst01` | 5.47-6.84 | 6.22-7.48 | 2.68-3.54 |

- With each run held to the limits of the others, none of 59 values was over. A single round is over its limit now and then (4 of 177), which is why a run needs three.
- **What was tried with a loss made on purpose: one run, on the RTX 3060 with all cores** (1.5 ms in every 20th frame). Both limits of `bosshits` and the one of `mobs100` were exceeded. **`windows` missed it** (2.91, limit 2.98): the opens are slower than the frames that waited, and hide them. **The six-core and the Radeon limits have not been tried with a loss.**
- What the limits should catch, calculated by adding a loss to the frame times in the logs of the baseline's runs (for the loss that was tried, the measured values of `bosshits` and `mobs100` lie inside the calculated ones):
  - 1 ms in every 20th frame: both `worst1` limits of `bosshits` and `mobs100` on the RTX 3060 with all cores. With six cores none for certain. On the Radeon five of the eight, if the loss is in the drawing.
  - 2 ms in every 20th frame: every limit but the Radeon's `town50.worst1`, which needs 3 ms.
  - `windows`: 1 ms in the frames in which a window opens or closes and the ones after them, on all three.
- On the Radeon the median frame is 7 to 18 ms against 1 to 2 ms on the RTX 3060, so the GPU sets it. A loss on the main thread should stay hidden there until it is longer than the GPU's frame: those limits are for the drawing, the RTX 3060's for the main thread.
- The values without a limit have two causes. In `town50` the slow frames are the game's own and the same ones in every run: the first time another player's emotion plays (131 frames over 5 ms, the slowest about 20 ms), and their length varies. In the other cases some frames are slow in one round and not in the next.

New limits come from at least three runs of one build, each made with `SPREAD_BASELINE=` (empty). The other machines' rows stay. The commit needs the same `Perf-baseline:` trailer:

```sh
dotnet run --project tools/PerfGate -- spread-baseline tools/perfgate/spread.json R1/run.json R2/run.json R3/run.json
```

## Census on a desktop (`census.sh`)

The gate measures on an `Xvnc` display, where copying each frame into the X server is most of the main thread's time. `tools/perfgate/census.sh` measures the same frame on a real display with a real present. It is not part of the gate. Run it by hand on a desktop, with nothing else running:

```sh
tools/perfgate/census.sh                 # make a release export in build/census/export, then run all six cases
tools/perfgate/census.sh -e EXPORT_DIR   # use an export of this commit or later
tools/perfgate/census.sh boss3 slime5    # only these cases
```

**It opens a 1280x720 game window on the desktop for about 7 to 8 minutes** (one run per case, about 70 s each). Keep the window visible. Other work on the GPU or CPU shows up in the numbers. It needs no server, network or database. Each case starts the export with `MS2_CENSUS=<case>`. The setup screen then goes to the offline field (`--field`) instead of the launcher, and `game/tests/GpuCensus.cs` spawns the case's NPCs, waits 900 frames, measures 1200 and quits. Sound is off and vsync is off. The game options come from a file the script writes. The player's own options are not touched.

- Export: `GODOT` names the editor (default `godot-mono`). If Godot's export templates are not installed, `GODOT_TEMPLATE=<template_release binary>` sets it as the Linux preset's custom template for the export, then puts the preset back.
- Data: `MS2_DATA` / `MS2_NIFXML`, else `game/local.cfg`, else the game's `settings.cfg` (`[paths]`).
- Display: the session's own. `CENSUS_DISPLAY_DRIVER=x11` or `wayland` picks Godot's display driver.

Cases:

| Case | Field | What |
|---|---|---|
| `tria_walk` | Tria | the player walks a fixed square |
| `tria_spot` | Tria | standing at a busy spot |
| `mobs42` | `02000290_bf` | 42 monsters in front of the player cycling their attacks, 4 skill effects on a loop |
| `boss3` | `02200001_dg` | three bosses (Black Bean, Blue Rook, Celine) cycling their attacks |
| `slime5` | `02000290_bf` | five slimes |
| `bf_empty` | `02000290_bf` | the field alone |
| `tria_crowd` | Tria | 20 other players walking circles round the player on the ground, each with a normal attack every 2 s (not in the default list) |
| `mobs100` | `02000290_bf` | 100 monsters, 4 skill effects on a loop, two hits a frame with their damage numbers (not in the default list) |
| `bosshits` | `02200001_dg` | the three bosses of `boss3` with the same effects and hits (not in the default list) |
| `drops300` | `02000290_bf` | 300 items of every grade lying where 25 monsters dropped them (not in the default list) |
| `windows` | Tria | the gate's windows opened and closed in turn (not in the default list) |

It writes `OUT_DIR/census.md` (default `build/census/<UTC time>/`), plus each case's log and a screenshot. It exits 1 when a case fails (no summary line in its log; the table leaves it out) and 2 when it cannot start. Ctrl-C stops the running case and the rest. The table has one row per case, as ms per frame:

- `frame`: the whole frame.
- `gpu`: the GPU's time on the frame (avg / worst 2 s window / worst frame).
- `render cpu`: the render thread's culling and submission.
- `span`: every node's process step (animation, scripts, UI).
- `main on-cpu`: the main thread's time on a core (`/proc/thread-self/schedstat`).
- `main user / kernel`, `all threads user / kernel`: the split from `/proc` (10 ms ticks, so short cases round). Kernel time is mostly the driver's present.

When `frame` is well above both `gpu` and `main on-cpu`, the main thread is waiting: on the present, or on the GPU.

**CPU time of the render thread on a virtual display.** Three things there look like drawing and are not:

- *Present.* The driver copies the frame to the X server and spins while it waits, so the wait counts as time on a core.
- *An uncapped frame rate.* The render thread then waits for the GPU, and that wait spins as well.
- *A value read back every frame*, such as `RenderingServer.ViewportGetMeasuredRenderTimeGpu`. The two threads wait for each
  other at each read, and the engine prints a warning with a stack trace for it.

To measure what drawing costs, cap the rate (`Engine.MaxFps`), take the present out (`RenderingServer.RenderLoopEnabled = false`,
then `RenderingServer.ForceDraw(false, delta)` once per frame) and read the GPU times outside the measured window.
`game/tests/crowd_cost.tscn` does all three and gives the time on a core per thread for a crowd of players or npcs.

Each window also prints a `census-glue` line: the main thread's managed bytes and the whole process's per frame, the GC's
pause time and collections. With a diagnostic GodotSharp (`tools/perfgate/glue-counters.patch`, applied to the engine's
`modules/mono` and built as GodotSharp.dll in place of the export's), the line also counts per frame the wrappers the SDK
tracks (GodotObjects and the others by type), their disposes and finalizer runs, and the end of the run prints the engine's
calls into C# by type and method (`census-glue-calls`). `MS2_CENSUS_SITES=1` adds the stacks that register the wrappers
(`census-glue-sites`); taking a stack per wrapper allocates, so measure bytes on a run without it.
