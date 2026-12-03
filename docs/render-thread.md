# Render thread

Godot can draw on a thread of its own. The game does not set a model in `project.godot`, so it runs Godot's default
(`safe`: the main thread issues the draw calls). The command line picks the other model:

```
godot-mono --path game --render-thread separate
```

`separate` is not supported yet. Godot 4.7.2 has two engine bugs in it that a blank project with only text shows too:

- The text server updates its glyph atlas image in place while the render thread still holds the update. Text-heavy
  screens log `_texture_2d_update: Condition "p_image.is_null() || p_image->is_empty()"` or `Required size for texture
  update` and drop glyph uploads, so some text draws blank.
- Quitting a run with a window crashes in the engine (`This function (finalize) can only be called from the render
  thread`, then a core dump). Headless runs quit clean.

`safe` shows neither. Until an engine release fixes both, the default stays `safe`.

## What the game does for `separate`

With a render thread, a rendering server call that returns a value (a MultiMesh row, a texture's pixels, a mesh's
arrays, a texture's GPU handle) waits for the render thread to finish the frame before. The game keeps such calls off
its per-frame paths:

- MultiMesh rows that the fade and sight tests read are kept on the C# side as they are written (`InstanceRows`). The
  cost is about 70 bytes per instance; about 2 MB on the largest town field.
- The glow and outline passes take the view texture's handle once when they attach, not from the render callback.
- Light and video textures are updated from a new image each time, never from one image changed in place.
- Flipbook frames are decoded from the archive, not read back from the GPU.

`RenderThreadWaitTests` (in `Ms2.Formats.Tests`) lists every such call in `game/` and fails on one that is neither a
viewport picture nor in its reviewed table. Its summary names the calls a text match cannot see (bounding box and buffer
getters); a new per-frame use of one of those needs the same review by hand.
