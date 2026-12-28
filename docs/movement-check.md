# The own character's movement against the original

Two scenes hold our character to the original's paths, frame by frame:

- `game/tests/movement_reference.tscn`: walk, jump and fall on steps, stairs, slopes, walls, edges, corners and beside other characters
  (333 courses at 60 frames a second, some at 10 and 144). Within 0.6 units, 6 where one frame of a key or a jump
  decides. No game data needed.
- `game/tests/movement_states.tscn`: ladder, rope, wall climb, dash, glide, hits that push or lift, moving blocks, the slow walk
  (109 courses, each at 30, 60, 144 and 240 frames a second, some with one long frame). Needs `MS2_DATA`.

The expected places come from the controller library the original is linked with (PhysX 2.8.4), driven by the original's state rules.
They are measurements only: the controller's code (`game/scripts/movement/NxController.cs`) follows the later form of it that NVIDIA published
with PhysX 4.1 (BSD 3-clause), and where these courses show the original moving differently, its comments say so.
The original moves in the frame after the one whose keys it read and we move in the same one, so the right answer is its path one frame
earlier.

Two more look at the fields themselves:

- `game/tests/recorded_walks.tscn` walks the recorded ways of real players (`MS2_WALKS`). A record has whole units and whole milliseconds, so
  a way can lose the ground a frame before or after the recorded one; `MS2_WALKS_CUT` shows how much hangs on that. Slides along walls are the
  best measure: the recorded players and ours are equally fast there, to 0.1 percent.
- `game/tests/capsule_sweep_fields.tscn` lets a body run, jump and fall at random on eight fields at 20, 60, 144 and 240 frames a second with
  one frame of 400 ms, beside a second body: nobody may come through a floor or a wall. It also compares both sweeps (below) there.

Force zones (a skill that pushes or pulls everyone around it) have scenes of their own: `game/tests/force_states.tscn` runs every state with a
zone and without it, `force_map_push.tscn` and `force_map_pull.tscn` do the same on the walls, ropes and ladders of two fields. The original
pushes a body in its shared per-frame move, so a state is pushed as often as it makes that move: a wall climb is, a ladder and a rope are not.

Click to move on a wall has `game/tests/click_climb.tscn`: clicks beside, over and under the pc on the four sides of a pillar and on its top. The
original climbs three times as fast upwards as sideways, so a click at a slant is passed on a steeper way, as there.

## Where we count in time and the original in frames

The original's ladder, rope, wall climb, dash and hit wait for the end of a sequence, and such an end is seen a frame or two late: a ladder
rung is 0.233 s at 60 frames a second and shorter at more. Ours takes the time it has at 60 at every frame rate
(`FrameRate.Reference`), so a fast screen climbs no faster. Recorded players bear the time out: 0.234 to 0.239 s a rung, 0.343 s for the
first. A long frame is walked by its time; a wait for a sequence can end late by up to that frame, as in the original.

A fall is the exception: the original's fall speed comes from a timer in whole milliseconds, and so does ours. At 60 frames a second the
frames are 16 and 17 ms long to it, and on a steep slope that decides in which frame the feet touch again.

`movement_states` therefore compares by the time. A place of the original (6 units, 12 at 30 frames a second) must lie on our way within a
frame of the original's and one of ours; at another rate than 60 a frame of the original's more, as the frames do not meet.

## Wider courses of movement_states

`within` in the table is a wider distance for one course. It never comes from a rule that differs, but from one of these:

- 7 to 15, ladder and rope (`ladder_*`, `rope_*`): the original loses the last frame of a rung let go early, 6.25 units; ours ends the rung.
  Up and then down loses it twice, and a jump from there starts so much higher.
- 9 to 18, wall climb (`climb_diag`, `climb_jump_off*`, `climb_block_below`): we take the wall in the frame after the hit, so all that follows
  is a frame behind (5 units), and the controller steps onto the wall's edge earlier or later with the length of the frame's push.
  At 60 frames a second the takes, the hang and the landing end in the original's own frame: 1 or 2 units there.
- 8, but 5 at 60 frames a second, `climb_edge_keys`: it ends in a run of one or two frames after the climb over the top (12 units a frame at
  30), so a climb over that ends a frame earlier or later decides where the run stops.
- 7 to 34, dash (`dash_*`), but 1 at 60 frames a second (12 for `dash_keys`): up to 33 units a frame, so one frame decides where it ends.
  The original itself is that far apart between its own frame rates: 45 to 49 units for `dash_up_40`, 83 for `dash_air_200`. The dash down a
  slope is not run at 30: there the original flies off the slope too.
- 7 to 41, a turn, a hold or an end in full movement (`glide_*`, `held_rising`, `push_edge_fall`, `slow_edge`, `block_side_jump_run_off`), but
  1 at 60 frames a second: one frame of a glide (10), a jump's rise (20) or a deep fall (33). The original's own spread: 88 for
  `push_edge_fall`, 40 for `slow_edge`.

A tolerance written `within 24 1` is 24 at the other rates and 1 at 60.

## Known differences

- A ceiling lower than the body (104 or 106 over the floor): the original meets the box of the ceiling as a body it already stands in and
  squeezes the character out sideways or up through it. Ours stays under it. We do not follow the original here: it would let a body pass
  through solid things, and no field was found that has such a ceiling.
- A jump onto stairs can be one frame (5 units) apart for a moment, where the step's edge is met at the last digit of a number.

## The sweep

The controller (`NxController`) moves the body up, along and down and asks each time how far the capsule can go. Our engine answers
that itself (`MS2CapsuleSweep`, engine patch 0100): the exact way of an upright capsule to the boxes, triangles and other capsules
around it, one call a pass. Godot's own motion test halves its way to the answer eight times, tells the normal between the two nearest
points, and misses a touch at times, so each pass needed a second test at its end. The numbers that made us change it: 4.8 motion tests a
walking player and step became 2.2 sweeps.

A stock engine has no such class. There the same sums run in C# (`CapsuleCast`, `ManagedCapsuleSweep`) on the shapes that the engine's
queries find; `MS2_CAPSULE_SWEEP=managed` does the same on our engine. It gives the same ways on all courses, costs more, and has one
limit: a one-sided mesh touched from behind at its open border is not seen, because Godot's query leaves it out.

What the original's sweep tells of a touch was measured by moving its controller library against single boxes and meshes: the normal is
not that of the surface alone but leans against the way by the skin (1 unit) over the capsule's radius. `NxController.TouchedNormal` has
the sum. A walk along a turned cube, round a corner or under an edge follows the original to 0.1 units with it, and a jump against a wall
that leans over by 2 degrees hangs there, as in the original.

Two small rules decide which frame takes a step or loses the ground, and both are the original's:

- A touch exactly at the end of a way is none; the next move finds it.
- The controller keeps its place in doubles from move to move. The node's place is a float, and rounding to it each time was enough to miss
  steps of exactly 30 units, the most the body climbs.

`game/tests/capsule_sweep.tscn` checks both sweeps: ways worked out by hand, then 60,000 random ones compared with each other.
