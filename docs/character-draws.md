# Characters drawn from shared tables

A dressed character is about 15 visible pieces with a material each, so 60 players are about 1,800 draw calls a frame with
the shadows, and most of the render thread's time goes into binding one piece after the other. While a crowd is in view,
pieces that are next to each other in a draw list and share a shader go to the driver in one call. The nodes, the materials
and their values are the same as before, and so is the picture.

**On for crowds, on desktop.** From 40 players in view the materials move to the tables; when fewer than 30 are in view for 5
seconds they move back. `character_draw_tables=false` under `[render]` in `user://settings.cfg`, or `MS2_DRAW_TABLES=0`, turns
it off. `MS2_DRAW_TABLES=1` draws every character from the tables (for the checks), `2` is the default. The game asks the
engine once for the `draw_tables` feature (`game/scripts/DrawTables.cs`) and writes one line about it in the log; without the
feature, and on phones and tablets, everything is drawn as before.

## How it works (engine patches 0060 and 0061)

- **Shared buffers.** A mesh with the format flag bit 31 lies in a page with others of its vertex format instead of in
  buffers of its own. Only meshes the graphics card does not skin: rigid pieces and players posed by the engine. The
  first page of a format has room for 8,192 vertices, each further one twice as much, up to 32,768. An empty page is freed.
- **Material table.** A shader with `render_mode material_table` reads its values from a row of one buffer and its textures
  by number. The table grows by a quarter at a time and shrinks when players leave.
- **One call for many.** Neighbours in a list with the same page, shader and flags become one indirect call. The order of a
  list does not change, for transparent pieces neither: a different piece in between ends the call.

## The switch by crowd size (`game/scripts/CrowdTables.cs`)

A read from the table costs the graphics card more than one from a material's own buffer, for every pixel and every vertex, so
a few characters are drawn faster without. A material keeps its own shader in the game; only the renderer gets the table form
of it (`RenderingServer.MaterialSetShader`). That goes on over many frames, six materials each. A table form is compiled on
worker threads first, and no material moves to it before that is done: the engine says when, with the bit of
`RenderingServer.GetRenderingNotReadyReasons` that patch 0088 adds. In a path traced frame the tables stay out.

The first crowd after an install brings some 15 forms that no cache has yet. That takes 15 to 30 seconds beside the game. In
13 such runs with 45 players on a busy PC one had a frame over 100 ms (117 ms), the others stayed under 70 ms.
Before patch 0088 asked for the size of the pipeline cache without the device's lock it was 3 of 17 runs, and the longest frame
lasted 1.7 s. So long frames became shorter, but the first change can still be felt once. With filled caches the change takes 3 to
5 seconds, and its longest frame was 11 to 33 ms in five runs; frames without any change took up to 35 ms there. Not
explained: on a new engine build, with other caches filled, one frame of a change took 351 ms, nearly all of it waiting. It did
not come back in three runs that would have shown it.

## Which devices can

The engine needs indirect calls with many draws, textures picked by number, and room for 131,072 textures in a stage. By
the limits their drivers publish, a GeForce GTX 770, 970 or 1060, a Radeon RX 580, an RTX 3060 and the phone chips Mali-G710
and G715 have all three. An Intel UHD 630 and an early driver of the G715 have too little room and draw as before. Phones
that could are left out too: nobody measured one yet.

## Rules for changes

- A new shader form of characters is made through `ModelBuilder`'s stores, whose base code comes from `DrawTables.Code` or
  `DrawTables.Form`, and a mesh the engine poses gets `DrawTables.MeshFlag` in its format.
- A character shader's new uniform needs nothing extra. Arrays of textures and cube maps do not fit in the table: such a
  shader draws piece by piece again, with the same picture. A picture of the wrong kind for its uniform shows as the
  uniform's default picture, for that material alone.
- Switches (`uniform bool`) are packed and read once; read other values once per pixel, not in a loop.
- A viewport that draws characters from the table cannot be the picture of one of those characters.
- Of two pieces at exactly the same depth, the one drawn last is seen. Which one that is follows from numbers the engine gave
  materials and buffers, so with the tables it can be the other one: a pixel here and there, never more in the checks.

`game/tests/crowd_cost.tscn` is the check for all this; the head of `CrowdCostCheck.cs` has every setting:

| Setting | What it does |
| --- | --- |
| `MS2_CROWD_SAME=1` | one held frame both ways, pixel by pixel: fades, changed values and pictures, a second pass, lamps, other viewports |
| `MS2_CROWD_SAME=2` | keeps the held frames instead, to compare two engines |
| `MS2_CROWD_SWITCH=1` | the change by crowd size there and back: the picture, and the dearest frame |
| `MS2_CROWD_PT=1` | the pictures with path tracing |
| `MS2_CROWD_FRAMES=<s>` | whole frame times without a cap; with `MS2_CROWD_TURNS=<n>` both ways in turn |
| `MS2_CROWD_GPU=<rounds>` | the GPU time both ways |
| `MS2_CROWD_CHANGES=<n>` | the memory after crowds that came and left |
| `MS2_CROWD_SIGHT=<n>` | the dearest frame when a new player comes |

## Numbers

All on a Ryzen 9 9950X3D and an RTX 3060, in turns with and without the tables.

**Whole frames, 60 players, uncapped**, tables always on: the middle of the changes from pair to pair, and the pairs that were
faster. In brackets the median frames of the runs on a quiet PC, in ms.

| Game data, players | 1920x1080 | 2560x1440 |
| --- | --- | --- |
| KMS2, standing | -45 %, 7 of 7 (3.43 -> 1.99) | -21 %, 6 of 7 |
| KMS2, fighting | -48 %, 7 of 7 (3.64 -> 1.91) | -47 %, 7 of 7 |
| GMS2, standing | -43 %, 8 of 8 (3.97 -> 2.13) | -25 %, 5 of 6 |
| GMS2, fighting | -44 %, 7 of 7 (4.03 -> 2.40) | -34 %, 6 of 6 |

GMS2 standing at 2560x1440 is the weakest: its four quiet pairs alone give -15 %, and its slowest 5 % of the frames are 6 %
longer. Pairs in which the graphics card took more than 5 ms a frame are left out, 17 of 72: another program was on it. That
rule was made after those pairs were seen. With all pairs in, the quiet runs read between 49 % shorter and 2 % longer.

**30 players:** the median is 0.05 to 0.17 ms longer, the mean is the same (1.32 and 1.33 ms), the slowest 5 % of the frames
are 22 to 42 % shorter. That is why the tables begin above 30.

**40 and 50 players**, standing, in turns in one process on a busy PC: median frame 7.67 -> 4.82 and 2.99 -> 2.59 ms (KMS2),
2.45 -> 1.96 and 3.32 -> 2.44 ms (GMS2).

**60 walking players, posed by the engine** ([native-poses.md](native-poses.md)), the middle of five rounds in turn in ms,
KMS2. One round was on a quiet PC; it reads 2.99, 3.07, 3.09 and 2.78 for the median frame.

| | median frame | main thread | render thread | other threads | graphics card |
| --- | --- | --- | --- | --- | --- |
| before: engine and game without all this | 3.04 | 2.66 | 2.96 | 0.43 | 1.48 |
| the same game on the new engine | 3.19 | 2.75 | 3.18 | 0.43 | 1.48 |
| posed by the engine, no tables | 3.35 | 2.76 | 3.28 | 1.62 | 1.43 |
| posed by the engine, tables by crowd size | 2.98 | 2.71 | 2.87 | 1.54 | 1.52 |

**10 walking players:** nothing is in the tables, and the switch itself costs nothing that can be measured: median frame
1.34 to 1.39 ms with it, 1.36 to 1.49 ms without, the graphics card 0.63 ms both ways.

**Render thread, 60 players:** 6.8 -> 3.3 ms standing and 6.8 -> 3.8 ms fighting on KMS2 data, 6.6 -> 4.2 and 7.0 -> 4.8 on
GMS2 data, on a busy PC. Faster in all 60 pairs of runs. The main thread does the same work as before.

**Draw calls, 60 players:** 1,820 -> about 400 (KMS2), 1,860 -> about 490 (GMS2).

**Graphics card:** 30 players cost it 0.01 to 0.10 ms more, of which 0.07 in the visible pass, 0.03 in the depth pass and
0.02 in the shadows; 5 players 0.04 ms. The cost is the reads by number; merged calls, the vertex stage and the draw order
were measured and add nothing.

**Memory:** after ten crowds of 30 that came and left, the buffers hold 56 MB against 50 MB, moving between 51 and 58 MB but
not growing. The pages of a vertex format are seldom full.

**First sight of new players:** the dearest frame is not longer.
