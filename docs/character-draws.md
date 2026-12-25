# Characters drawn from shared tables

A dressed character is about 15 visible pieces with a material each, so 60 players are about 1,800 draw calls a frame with
the shadows, and most of the render thread's time goes into binding one piece after the other. With the switch on, pieces
that are next to each other in a draw list and share a shader go to the driver in one call. The nodes, the materials and
their values are the same as before, and the picture is the same pixel for pixel.

**Off by default.** `MS2_DRAW_TABLES=1`, or `character_draw_tables=true` under `[render]` in `user://settings.cfg`, turns it
on. The game asks the engine once for the `draw_tables` feature (`game/scripts/DrawTables.cs`); without it everything is
drawn as before.

## How it works (engine patches 0060 and 0061)

- **Shared buffers.** A mesh with the format flag bit 31 lies in a page with others of its vertex format instead of in
  buffers of its own. Only meshes the graphics card does not skin: rigid pieces and players on the animation bake. The
  first page of a format has room for 8,192 vertices, each further one twice as much, up to 32,768. An empty page is freed.
- **Material table.** A shader with `render_mode material_table` reads its values from a row of one buffer and its textures
  by number. The table grows by a quarter at a time and shrinks when players leave.
- **One call for many.** Neighbours in a list with the same page, shader and flags become one indirect call. The order of a
  list does not change, for transparent pieces neither: a different piece in between ends the call.

## Which devices can

The engine needs indirect calls with many draws, textures picked by number, and room for 131,072 textures in a stage. By
the limits their drivers publish, a GeForce GTX 770, 970 or 1060, a Radeon RX 580, an RTX 3060 and the phone chips Mali-G710
and G715 have all three. An Intel UHD 630 and an early driver of the G715 have too little room and draw as before.

## Rules for changes

- A character shader's new uniform needs nothing extra. Arrays of textures and cube maps do not fit in the table: such a
  shader draws piece by piece again, with the same picture.
- A read from the table costs a pixel more than one from a material of its own. Switches (`uniform bool`) are packed and read
  once; read other values once per pixel, not in a loop.
- `game/tests/crowd_cost.tscn` with `MS2_CROWD_SAME=1` compares the picture both ways on one held frame, also with faded
  and hidden players, changed materials and a second pass over the meshes. `MS2_CROWD_PT=1` does it with path tracing,
  `MS2_CROWD_GPU=<rounds>` gives the GPU time both ways, `MS2_CROWD_CHANGES=<n>` the memory after crowds that came and left,
  `MS2_CROWD_SIGHT=<n>` the dearest frame when a new player comes.

## Numbers

60 players on a Ryzen 9 9950X3D and an RTX 3060, before and with the tables. Medians of 15 runs each, in turns, on a PC with
other work on it (load 15 to 125 on 32 threads), so single runs vary a lot. Main and render thread in ms a frame:

| Game data, players | Main | Render | Both |
| --- | --- | --- | --- |
| KMS2, standing | 3.07 -> 2.68 | 6.82 -> 3.25 | 9.81 -> 5.93 (-40 %) |
| KMS2, fighting | 3.69 -> 3.72 | 6.80 -> 3.75 | 10.55 -> 7.48 (-29 %) |
| GMS2, standing | 3.47 -> 3.39 | 6.57 -> 4.20 | 10.02 -> 7.62 (-24 %) |
| GMS2, fighting | 4.07 -> 4.67 | 7.03 -> 4.80 | 11.09 -> 9.44 (-15 %) |

The render thread was faster in all 60 pairs of runs. The main thread does the same work as before; its differences go both
ways from pair to pair. The aim was 30 % less for both threads together: standing KMS2 players reach it, the others do not.

- **Draw calls:** 1,820 -> about 400 (KMS2), 1,860 -> about 490 (GMS2).
- **Graphics card:** 0.2 to 0.3 ms a frame more, because a pixel reads its material from the table.
- **Memory:** after ten crowds of 30 that came and left, buffers 2 to 8 MB larger, moving up and down but not growing.
- **First sight of new players:** the dearest frame is not longer.
