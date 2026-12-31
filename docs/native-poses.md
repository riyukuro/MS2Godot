# Character animation in the engine

A page for whoever works on how characters are animated: which route a body takes, how the engine plays the client's keyframe
files itself, what each costs, and what is left to do.

## The routes

* **Engine.** Npcs, bosses, pets, mounts and other players: the engine reads the kf files and poses the bodies
  ([below](#the-engines-own-route)). Nothing is sampled or stored ahead. `[render] native_npc_poses=false` (`MS2_NATIVE_POSES=0`) and
  `native_player_poses=false` (`MS2_NATIVE_PLAYER_POSES=0`) turn it off.

* **Skeleton.** An `AnimationPlayer` poses a `Skeleton3D` and the renderer skins the mesh. The clip is a Godot `Animation`
  whose tracks hold no keys: each names a node of the kf file, and the engine reads the file's own curve at the asked time
  (patches 0090, 0091 and 0093). Nothing is sampled, so a pose is exact at every time and a clip costs no time to build.
  Every body costs its tracks and bones on the main thread and one skinning dispatch per mesh. Taken by a model with nothing
  to skin, by a billboard part of any model, by the own player and props, and by everyone on OpenGL (the log says so at the
  first field). An engine build without the module plays neither, and characters and props stand still: the first line of the
  game's log says so and names the engine release wanted (`engine/release.txt`), as it does for an engine that has the poses and
  not the order of blended draws ([render-thread.md](render-thread.md)); a check scene and the perf gate stop there with 3, and
  `-- --engine-check` only answers (0 or 3).

## What the skeleton's route costs

One desktop PC, 1920x1080, the bodies in view and in the sun's shadow map, idle with an attack every 90 frames
(`tests/pose_cost.tscn`, players `tests/pose_cost_players.tscn`). Milliseconds of CPU a frame and thread; the PC was busy with
other work, so read them against each other, not as absolute numbers.

| crowd | main | render | GPU | draws |
|---|---|---|---|---|
| 30 npcs | 1.39 | 1.71 | 0.53 | 31 |
| 100 npcs | 2.63 | 2.19 | 0.68 | 105 |
| 300 npcs | 6.99 | 4.48 | 0.96 | 315 |
| 10 Black Beans | 1.09 | 1.93 | - | 80 |
| 10 players | 2.79 | 4.60 | 1.70 | 147 |
| 30 players | 5.41 | 9.08 | 2.99 | 446 |
| 60 players | 11.15 | 19.79 | 5.56 | 1093 |

## The engine's own route

The engine module `ms2_pose` reads a kf's bytes and keeps its keys as the file has them (linear, quadratic, tension/bias,
Euler and the compressed B-splines), so nothing is sampled ahead and nothing is stored between starts. Each frame it takes a
copy of the visible bodies' states, evaluates their poses on the engine's worker threads while the main thread goes on, and
the render thread uploads them as one texture. One row of that texture is one body's palette, which the
vertex shader reads (`ms2_bake_skin`).

* **States are shared memory.** A body's state (clip, phase, rate, loop, fade) is 152 bytes the game writes when something
  changes; a body that goes on playing costs no call into the engine.
* **Bones on demand.** An effect, a name tag or a hit test asks for a bone at the clock and gets the pose that is drawn, on
  the calling thread, with no wait for the renderer.
* **Fades are the client's.** They blend the bones' own poses as the client does, not the finished skinning; a model with a
  billboard part draws that part on the skeleton and the rest here.
* **What a clip leaves out stays.** Many sequences have no keys for some bones (a weapon point, a tail), or only for their turn. The client
  writes nothing there, so the part keeps what the sequence before gave it; so does a body here (`Slot.Hold`): when another clip takes
  over, the pose the old ones leave is kept with its state. During a fade a part only one of the two clips moves is that clip's alone.
  Before any clip has moved a part it is where the first frame of `Idle_A` has it, else where the model does. `tests/native_poses.tscn` checks it.

* **A damaged file is no model, never a crash.** Both modules check every length, count and offset a file gives before it is used: a
  clip or mesh that does not hold together is refused with one line in the log, a key beyond what a float holds makes its bone a
  point, and a body with no clip that can be read stands in its rest pose (`tests/native_fault_check.tscn`).

Checked against the C# reader for every npc clip of two data sets (30,618 and 30,221 clips, 111 million channel samples):
none refused, none different; largest error 0.002 units in position (at 738 units), 3.6e-6 in rotation, 9.4e-7 in scale. A
clip is read in about 80 microseconds (C#: 320), a pose of all its bones takes about 5.

With path tracing on, the pose shaders read `TIME` (`POSE_TRACED`). The path tracer keeps a body's geometry until a uniform, the
node or the time it reads changes, and the pose texture, written in place, is none of these: a body would keep its first pose.

### Other players

A model has one list of bones and binds, which is right for an npc and wrong for a player: what hangs on the bones is what this
one wears. So each player's row in the pose texture has a list of its own (`get_body_api`, `RemotePoses`): the lists of its
meshes one after another, each beginning at a multiple of 8 entries, and a mesh is drawn with the row's number plus the place
of its list. A mesh therefore keeps the bones of its own skin and is the same for everyone who wears it; a worker makes its
posed form once. A change of gear is a new list in a new row.

* **Clips join as they are asked for.** There is one model a gender. A cast that is announced has its kf read by a worker; one that
  comes without notice is read by the main thread, about 80 microseconds. No clip puts a player back on the skeleton any more.
* **The AnimationPlayer stays the clock**, with a copy of the library that has no bone tracks. The bones something hangs on are
  asked for each frame.
* **Back to the skeleton** go a player while a hit flash, a dye cycle, a fade that begins, a chaos light or an effect's
  texture is on it, and one whose look changes, until the new look is ready.
* **An engine with the module but without lists a body** draws players by the skeleton and says so in the log.
* Checked by `tests/remote_pose_picture.tscn`: 30 players in mixed gear held still at three moments of a clip, both routes drawn and compared
  pixel by pixel.

### Mounts

A mount is posed like an npc (`PlayerRide.Pose.cs`), the own one and another player's; its rider stays on the poses too and sits on
the bone the engine gives. `tests/mount_pose.tscn` plays five actions on every mount of the data (363 of 365 models, 315 of 316 in the
GMS2 data; the others have nothing to skin) on both routes: the largest difference of a bone is 0.085 units. Left out there: a bone whose
turn or place the playing sequence does not key, since what it keeps depends on what played before. `tests/remote_ride_picture.tscn` compares the pictures.

A mount somebody gets on in view is read by workers (`RemoteLayer.RidePrep.cs`): the ride on, and the records after it, wait the few
frames until model, textures and the rider's sequences are here. The own mount is read while its summon runs.

### Text keys

A kf names moments of its sequence: a step's sound, an attack, an effect, a face, the "end". The engine tells them
(`get_event_api`, patches 0102 to 0105; C#: `NativeEvents.cs`), by the original's rule: the keys after the last time up to the new one,
those at 0 with an activation, a loop's rest, its whole passes and the head of the new one, however long the frame was; a sequence
that fades out goes on telling until it is gone. No C# code follows a clip's time to find one.

* **Two clocks.** A body with an `AnimationPlayer` has a `KeyTrack` that listens to it; the keys are bound to the clip
  (`ClipCache.Tell`). Npcs, pets and animated furniture have no player: their tracks run by a clock of their own, all of them stepped in one
  call a frame (`KeyClocks.Step`).
* **Nothing where nothing happens.** The keys lie in shared memory: `Any` and `Take` make no call, and a body whose clip names no moment
  costs none.
* **Who takes them.** `SequenceKeys` says which play a key belongs to and when the sequence played last has ended; a state that ends with its
  sequence asks for `EndedNow`, not for a length. A loop ends once a pass, as in the original. The own body takes its keys at the top of its
  step, other players in `BodyKeys`, npcs in `NpcLayer.StepNpcKeys`, each before its state is moved on.
* **A paused body** (`AnimationPlayer.Active = false`) tells nothing and goes on where it stood.
* **The state of a player in one call.** `KeyTrack.State` gives clip, position, length, speed and whether it plays; the poses of mounts and other
  players read it once a frame.
* Checked by `tests/native_events.tscn` (the rule), `movement_states`, `remote_couple_end`, `reactor_layer` and `furniture_move` (states that end).

### Gear put on in view

A player who puts something on whose model is not here goes on in the old look for the few frames the workers need
(`RemoteLayer.GearChange.cs`, the own player `LiveSession.OwnGear.cs`); the worn lists change with the packet. Moves run on meanwhile,
a cast waits so that it finds its weapon. What is taken off, or was read before, changes at once. `tests/remote_gear_change.tscn`
checks it: no model read and no texture decoded on the main thread, and the same meshes as without the wait.
`tests/remote_ride_on.tscn` fails when the main thread reads any of it.

### Its cost

Both routes in turn, five rounds, medians; milliseconds of CPU a frame and thread, 1920x1080, drawn without being shown. The PC
was full (a load of 100 to 145 on 16 threads), so again: against each other.

| crowd | main: skeleton / engine | render: skeleton / engine | pose tasks | draws |
|---|---|---|---|---|
| 30 npcs | 0.69 / 0.43 | 0.50 / 0.52 | 0.10 | 31 / 31 |
| 100 npcs | 1.89 / 0.80 | 1.04 / 0.65 | 0.23 | 105 / 102 |
| 300 npcs | 6.72 / 1.99 | 3.31 / 1.18 | 0.65 | 315 / 303 |
| 10 Black Beans | 0.56 / 0.24 | 0.80 / 0.51 | 0.05 | 80 / 24 |

First sight of a model (20 models, each alone, six rounds): main thread 4.6 / 3.5 ms, workers 4.8 / 6.1 ms, longest frame
14.6 / 15.8 ms. Memory added by 100 npcs: buffers 2.9 / 1.1 MB, engine heap 10.8 / 6.5 MB.

### Verdict

The engine's route is cheaper on both threads from 30 bodies on, uses less memory and needs no files made at the setup. It needs no compute
shader and no skinning pass, so phones can take the same route: their share is the pose tasks, 2 microseconds a body here. Both cores build for 64-bit and 32-bit Android; the time on a phone's processor is not measured yet.

What is left:

* **Players: the skeleton's half.** A player is still dressed onto a skeleton first and moved onto the poses after it, and a clip of
  tracks is put together for the times it goes back. Dressing it straight into the posed form takes both away.
* **Pets** are npcs.
* **Outline and shadow passes** draw the same instances: nothing to add.
* **Hair and capes** that swing are moved by the game on the skeleton. They need the pose before the swing and their own bones after:
  a body keeps such parts on a small skeleton until the engine does the swing too.

The patches are 3,400 lines in new files of two folders; an engine update has nothing to merge in them.

## The engine's own reader of model files

The module `ms2_nif` takes a nif's bytes, reads its block table and, for a mesh, the vertex, skin and index streams through the
regions and semantics the file names, and makes the engine's mesh of them on the worker that read the file. No array of a mesh
exists in C# any more, unless code asks for one (`ModelMesh.Positions` and the others copy it out then, once).

* **What stays in C#**: the pack read (the engine gets plain bytes), the block tree, materials, controllers, tags and every rule
  of the game about them. These read a few numbers of a file, not its bulk.
* **What a check compares**: every array of every mesh of every nif of two data sets (about 58,000 files, 186,000 meshes): none
  refused, none different; and finished surfaces against those `ModelBuilder` makes, for every mesh with a morph and up to 4,000 others
  an archive, plus the first of each file (`tests/native_mesh_check.tscn`). An effect's mesh with colours at its vertices is the engine's
  too, and is compared with them; a large one may make 16 KB of objects in C#, where the copied arrays made up to 400 KB.
* **An effect's mesh whose shader adds the targets** is put together in C# still (the engine's reader has no form with targets in the
  custom arrays), from borrowed buffers: the values go from the reader's memory to the engine's array, and C# keeps none.
* **Meshes with a morph**: C# works out from the block tree which weights hold and whether something moves them; the engine sums the
  targets. It keeps the targets beside the mesh only where a weight moves. The worn hair and cap take a morph at each player's own
  weights (the hair's part scales, the cap's height), so nearly every player has a mesh of their own: the engine makes it on a worker
  before the player is dressed (`ModelMesh.AtWeight`), with new positions and every other array shared.
* **Lamps**: where a lamp model's light sits, its size and what its own housing shuts in come with the model's read when the field has
  the day and night cycle (`FieldBuilder.LampCentre`), and stay with the model. No list of the lamps is made at the setup.
* **What it saves**: 97 npc models read and built take 0.5 to 0.6 ms of the main thread each (median) instead of 0.95 and make 85 KB
  of garbage instead of 1,070. The meshes and textures of gear and mounts are made by the workers too: 30 players coming into view
  take 369 ms of the main thread's processor time instead of 467, three rounds in turn.
* **Not reached yet**: no frame over 25 ms while 30 players appear (now up to about 100). What is left is the game's own work: idle effects of
  the gear, dressing, materials, name tags, and once a gender the action clips.
* **Off** (`[render] native_meshes=false`, `MS2_NATIVE_MESHES=0`, or an engine build without the module): the C# reader does it all.

## Why a module and not an extension

* An extension would leave the engine build alone, but this project ships its own engine build anyway, and an extension is one more
  binary per platform, loaded at the start, that has to match the engine's version.
* The pose module needs a place in the frame (after the game's step, before the draw) and a texture the render thread fills
  without a copy; the nif module packs a surface with the engine's own function. An extension reaches the first only through
  Godot's public callbacks and the second not at all.
* Both are new folders under `modules/`. One place of the engine calls them, a hook in `AnimationPlayer` for the text keys (patch 0102); an engine
  update has nothing else to merge. What can break
  are the few engine functions they call, and the compiler says so.
* Both parts that hold the formats (`ms2_pose_core`, `ms2_nif_core`) do not include any engine header; they build alone, and the checks
  against the C# readers run on them without the engine.

C# reaches both through one call that returns a table of function pointers, so the .NET side of the engine stays as it ships.
