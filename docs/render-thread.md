# Render thread

Godot can draw on a thread of its own (`separate`) or from the main thread (`safe`). Stock Godot 4.8-stable has six engine
bugs in `separate`, so the game picks the model by the engine it runs on:

- On the engine built by `engine/build.sh` (4.8-stable with [our changes](engine-changes.md)), the game runs `separate`.
- On stock 4.8-stable or an older patched build without patch 0006 it runs `safe`.

`project.godot` sets this with a feature override, `driver/threads/thread_model.render_thread_fixes_2=2`. The patched
engine reports the `render_thread_fixes_2` feature tag (patch 0006, alongside `render_thread_fixes` from patch 0005),
while stock and older builds without patch 0006 do not. The version string is the same
on both, so the game does not read it. The command line still picks either model on either engine:

```
godot-mono --path game --render-thread safe        # or: separate
```

The boot line in the log names the model that is running: `UI code: ...; libraries: ...; render thread: separate`.

## Getting the patched engine

- **Release (players).** `engine/release.txt` names its page and its tag: the
  [releases of our fork of Godot](https://github.com/riyukuro/godot-ms2/releases), tagged `4.8-stable-msN`, and for the ones up to
  ms19 the Releases page of this repository, tagged `engine-4.8-stable-msN`. It has `godot-4.8-stable-ms2-linux-x86_64.tar.xz` and `godot-4.8-stable-ms2-windows-x86_64.zip`, plus
  `SHA256SUMS.txt` to check them against (`sha256sum -c --ignore-missing SHA256SUMS.txt`). Each archive holds the .NET
  editor with its `GodotSharp` folder, and the release export template. The two `godot-4.8-stable-ms2-symbols-*`
  archives are for reading crash reports (bug 13 below); nobody needs them to play.
- **CI artifact.** The `Engine` workflow (`.github/workflows/engine.yml`) builds the same archives when a push to
  `main` changes what the engine is built from, and when it is run by hand from the Actions tab (Engine > Run workflow). They are
  kept on the run's page for 14 days. It releases nothing ("A new engine release", below).
- **Build it.** `engine/build.sh <work dir>` (below) on Linux. CI runs the same script.

Unpack the archive and use the editor binary in place of `godot-mono` (keep the `GodotSharp` folder next to it). For
exports, pass the template file to the export preset or to `tools/perfgate/census.sh` (`GODOT_TEMPLATE`). Do not install
it into the export templates folder, which stock 4.8-stable shares: both have the version `4.8.stable.mono`. Stock Godot
4.8-stable still runs the game, on `safe`.

## The engine build

`engine/build.sh <work dir> [editor|glue|templates|all]` fetches the commit of [our fork of Godot](engine-changes.md) that
`engine/source.txt` names. To build changes of your own, name a checkout of the fork: `MS2_ENGINE_SRC=<folder> engine/build.sh <work dir>`
builds it as it stands. The script stops when the source has a copyright line that the notices of a release lack
(`engine/check-notices.py`). It then builds:

- the .NET editor and its C# assemblies,
- the release and debug export templates (`TEMPLATES` picks which).

It uses the same scons options as the official builds (godot-build-scripts): production, separate debug symbols,
AccessKit and mono; on Windows also ANGLE and Direct3D 12. `PLATFORM=windows` cross-builds the Windows editor and
templates on Linux with MinGW-w64, as the official Windows builds are; their C# glue comes from the Linux editor. The
compiler is the one on the build machine, not the official build SDK. The editor's LTO link needs about 16 GB of RAM.
The Linux source and build come to about 17 GB. `SCONS_CACHE_DIR` turns on the scons cache (CI keeps it between runs).

Our changes leave the C# API of stock 4.8-stable as it is. What they add is the path tracer's (a class, properties of
Environment and Viewport, methods of RenderingServer) and the class AudioStreamMPEGFrames, and the game reaches it by name:

- The game builds against the stock `Godot.NET.Sdk/4.8.0` packages (GodotSharp 4.8 targets .NET 10) and runs on both engines.
- An export builds against and ships the engine's own `GodotSharp.dll`: patch 0096 has a half in C#
  ([client-builds.md](client-builds.md), step 3).

The C# library belongs to the editor it was made with. With the library of an older engine a new class has no wrapper: the game runs,
says "Wrapper class not found" in the log and does without. `engine/build.sh` therefore ends its `glue` step with
`engine/check-sharp.py`, which looks for every class and method of the editor in the library; the export asks the same before it imports, and
the game itself says `engine: WRONG BUILD` at its start (`EngineNeeds.cs`).

### A new engine release

1. The commits go on a branch of the fork, with a tag `4.8-stable-msN` on the last one. Then `engine/source.txt` changes on `main`, and the
   `Engine` workflow builds it (about two and a half hours).
2. `python3 -I engine/publish.py <run id> <folder>` takes the files of that run, on the maintainer's own computer (the workflow has no
   right to write to the fork). It compares them with the run's `SHA256SUMS.txt`, checks that the fork's tag leads to the commit that was built, and
   makes a draft of the release, which nobody else sees. Then it downloads the draft and compares every file again.
3. The same line with `--public` looks once more, makes it public and prints the lines for `engine/release.txt`.
4. One commit changes these lines. From then on the client is exported with the new engine.

`engine/repro/run.sh <godot> <txtrace|quit|matstress|handles|compositor|shaderfree|resize|quitpool|nandepth|arraylayers|subwindow>
<safe|separate> <runs> <out dir> [display]`
runs one of the eleven repro projects below and counts the errors of each bug.

## The bugs and the fixes

### 1. Glyph atlas uploads read an image that is being rewritten (patch 0001)

The text server draws glyphs into atlas pages. Each page is an `Image` (`tex.image`). When a page has new glyphs, the
text server uploads it with `ImageTexture::update(tex.image)`. With a render thread, that update is queued: the render
thread reads the image later, from the same `Image` object.

In the meantime the main thread draws the next glyphs into that same page. Its first write copies the pixel buffer
(copy on write) and swaps the image's buffer pointer, and for a moment the buffer is empty. If the render thread reads
the image then, it sees an empty or half-swapped image. It then logs one of these errors and drops the upload, so some
text draws blank:

- `_texture_2d_update: Condition "p_image.is_null() || p_image->is_empty()"` (`texture_storage.cpp:1617`)
- `Required size for texture update`

The fix hands the upload an `Image` of its own: `tex.image->duplicate()`. The copy shares the pixels until one side
writes. The main thread then writes into its own copy, and the queued upload keeps the old pixels. On `safe` the upload
runs at once and the copy is gone before the next write, so the fix costs one `Image` object per page upload (about
0.3 µs). On `separate`, when new glyphs land on a page before the render thread has taken its queued upload, the first
write copies the page: 0.5 MB and about 7 µs for a 512x512 page, 2 MB and about 45 µs for a 1024x1024 one (twice that
for color pages). That happens at most once per page per frame that adds glyphs, so the fix copies the whole page
rather than the changed part (the upload takes the whole page anyway). The fix goes at every upload site in both text
servers:

- `modules/text_server_adv/text_server_adv.cpp`: `_font_get_glyph_texture_rid` (stock line 3807),
  `_font_get_glyph_texture_size` (3857), `_font_draw_glyph` (4333), `_font_draw_glyph_outline` (4472).
- `modules/text_server_fb/text_server_fb.cpp`: the same four functions (2496, 2546, 2975, 3114).

```diff
 			if (fd->mipmaps && !img->has_mipmaps()) {
 				img = tex.image->duplicate();
 				img->generate_mipmaps();
 			}
+			if (img == tex.image) {
+				// With a separate render thread the upload below runs later on that thread, while new glyphs are
+				// written into tex.image here. Hand it an Image of its own (it shares the pixels until one side writes).
+				img = tex.image->duplicate();
+			}
 			if (tex.texture.is_null()) {
```

Repro: `engine/repro/txtrace` puts 4 new random glyphs (CJK and Latin, many sizes and outlines) into each of 60 labels
every frame.

### 2. Quitting with a window crashes (patch 0002)

At quit, the display server destroys the main `RenderingDevice` from the main thread. With a render thread, the device
still records the render thread as its owner, because that thread was the last to use it. `RenderingDevice::finalize`
then fails its owner check (`This function (finalize) can only be called from the render thread`,
`rendering_device.cpp:8862`) and the process aborts with a core dump. Headless runs have no device, so they quit
cleanly.

The fix comes from Godot pull request #123391 (by Artarex), taken as it is, with its author as the commit's author.
After `RenderingServerDefault::finish()` (`servers/rendering/rendering_server_default.cpp`, stock line 291) has stopped
the render thread, it hands the device back to the main thread with `RenderingDevice::make_current()`:

```diff
+#ifdef RD_ENABLED
+	// The display server destroys the main device after the render worker
+	// has stopped. Return ownership to the calling (main) thread first.
+	if (RenderingDevice *rd = RenderingDevice::get_singleton()) {
+		rd->make_current();
+	}
+#endif
```

Repro: `engine/repro/quit` draws a box for 120 frames and quits.

### 3. Freeing a material races the list of materials to update (Godot issue #125309, patch 0003)

On the Vulkan renderer, `material_create_from_shader` runs on the caller's thread, not the render thread. This is what
`ShaderMaterial` and `StandardMaterial3D` use when they set their shader. It queues the new material for an update by
adding it to `material_update_list`, under `material_update_list_mutex`. `material_free` runs on the render thread. It
used to drop the material from that list without the mutex: `~SelfList()` unlinks it when `material_owner.free()`
destroys the material (`material_storage.cpp`, stock line 2478). So when the main thread adds one material while the
render thread frees another, the two can change the same list links at once. The list then breaks. The render thread
loops forever in `_update_queued_materials`, logging `self_list.h` errors (`p_elem->_root != this`, `p_elem->_root`),
and the game freezes, because the main thread waits for it.

Our game can hit this, because effects and fades make and free `ShaderMaterial`s and `StandardMaterial3D`s while it
plays. The fix unlinks the material under the mutex before it is freed:

```diff
+	{
+		// Other threads add to material_update_list under this mutex (material_create_from_shader runs on the
+		// caller's thread); unlink here under it too, not in ~SelfList() without it.
+		MutexLock lock(material_update_list_mutex);
+		material->update_element.remove_from_list();
+	}
 	material_owner.free(p_rid);
```

Repro: `engine/repro/matstress` makes 400 materials a frame (half `ShaderMaterial`, half `StandardMaterial3D`), puts
some on meshes and drops the frame before's. It also makes 2000 `ShaderMaterial`s a frame and drops each one at once,
so the render thread frees materials that are still queued for their update while the main thread queues new ones.

### 4. Disposing a C# object races the render thread's reference to it (patch 0004)

With a render thread, a queued `ImageTexture.Update(image)` keeps a reference to the `Image` of its own, and the render
thread drops it after the upload. The game disposes such images right after the update (`using var next = ...;
texture.Update(next);` in `FieldLights`). `Dispose` ends in `godotsharp_internal_refcounted_disposed`
(`modules/mono/glue/runtime_interop.cpp`). It used to drop the C# reference first and only then read the object's C#
binding to free its `GCHandle`. When the render thread dropped the last reference in between, the object was already
deleted: `Dispose` read freed memory and freed the `GCHandle` a second time. .NET then gives that handle to a new C#
object while the engine still holds it for another, so two engine objects share one C# object. The game sees this as
`InvalidCastException: Unable to cast object of type 'Godot.MultiMesh' to type 'Godot.Node'` in a `node_added`
handler, as `ObjectDisposedException` on a live object, or as a crash.

The fix frees the handle first and drops the reference after. The free runs under `script_gchandle_release_mutex`, and
the weak/strong handle swaps in `_instance_binding_reference_callback` (`modules/mono/csharp_script.cpp`), which run
when the reference count goes between 1 and 2 on any thread, now take the same mutex and check again that the handle
is still there, so a swap cannot act on a freed handle.

The same order (drop the reference, then touch the binding) is still in the path for C# scripts that extend a
`RefCounted` class (`CSharpInstance::mono_object_disposed_baseref`). The game has one such class, and the render thread
never holds a reference to it, so the patch leaves that path as it is.

Repro: `engine/repro/handles` (C#, needs the .NET build and the dotnet SDK) makes, updates and disposes small images for
8 ms a frame, then makes 300 nodes and reads each back through `get_child`. It fails on a crash or on a node that comes
back as another object.

### 5. `RID_Alloc` owned lists return uninitialized slots (patch 0006)

With a separate render thread, `FUNCRIDSPLIT` allocates a RID on the main thread (`allocate_rid()`, setting bit 31 of
the slot validator to mark it uninitialized) and queues initialization (`initialize_rid()`) on the render thread.
`RID_Alloc::get_owned_list()` and `fill_owned_buffer()` (`core/templates/rid_owner.h`) only skipped free slots
(`validator == 0xFFFFFFFF`), so they returned uninitialized slots too with bit 31 copied into bit 63 of the RID.
`RID_Alloc::get_or_null()` compared `c.validator == validator` before checking bit 31, so a bit-63 RID matched the
uninitialized slot and returned a pointer to unconstructed memory.

When `RendererCompositorStorage::compositor_effect_free()` (`servers/rendering/storage/compositor_storage.cpp`) runs on
the render thread before a reused `Compositor` slot is initialized, it iterates `compositor_owner.get_owned_list()`,
gets back the uninitialized slot, and calls `compositor->compositor_effects.erase(p_rid)` on the previously freed
`Compositor`'s stale `CowData` pointer, crashing or corrupting heap memory. `Scenario` and `Viewport` iteration through
`fill_owned_buffer()` shared the same uninitialized-slot hazard.

The fix skips every slot with bit 31 set (both free and uninitialized) in `get_owned_list()` and `fill_owned_buffer()`
(returning the number of initialized entries written so callers iterate only initialized entries), rejects bit-31
validators and free slots in `get_or_null()`, `owns()` and `free()`, and adds the `render_thread_fixes_2` feature tag
in `core/os/os.cpp`.

Repro: `engine/repro/compositor` drops the previous frame's `Compositor`s and interleaves allocating new `Compositor`s
with freeing old `CompositorEffect`s over 200 frames.

### 6. A bound method's callable hashes differently at connect and at disconnect (fixed upstream in 4.8)

This one has nothing to do with the render thread. `CallableCustomMethodPointerBase` (`core/object/callable_mp.cpp`,
the callables `callable_mp` makes) hashed its typed fields by reading them back as `uint32_t` words, a strict-aliasing
violation. With GCC 16 and full LTO, a 4.7.2 release template computed different hashes for the same callable where
`BoneAttachment3D` connects to its skeleton's `skeleton_updated` signal and where it disconnects. The disconnect then
missed, and every unbind logged `Attempt to disconnect a nonexistent connection`, about 400-1250 times in a live run.
Upstream's fix (Godot pull request #123998: the bytes are hashed through `memcpy` and compared with `memcmp`) is in
4.8, so the patch that carried it onto 4.7.2 is gone. With the fix, the code no longer depends on the compiler, so
`engine/build.sh` keeps the build machine's compiler.

Repro: `engine/repro/bonehash/run.sh <editor> <out dir> <release template>...` exports the project once and runs it on
each template. 50 rounds of adding, removing, branching out, building off-tree and reparenting `BoneAttachment3D` nodes
check the connection count 650 times; a template without the fix gets 400 of them wrong and logs 600 disconnect
errors. In the game, `res://tests/bone_unbind.tscn` (run in an export built with `Ms2TestHooks=true` and the preset's `tests/*` exclusion lifted, with `MS2_CHECK_SCENE`; the player export has neither) checks the same.

### 7. Engine calls into C# scripts ask the managed side for methods the class does not have (fixed upstream in 4.8)

This one is a cost, not a crash. The engine sends every notification to every C# instance and calls virtuals such as
`_process` by name. In 4.7, `CSharpInstance::callp` and `_call_notification` always crossed into managed code
(`CSharpInstanceBridge.Call`), where the generated `InvokeGodotClassMethod` of the class and of each of its bases
compared the name with every method they had before answering "no such method". A class without `_Notification` paid
that walk for every notification it got. On 4.7.2 a patch made each `CSharpScript` remember the (name, argument count)
calls its class answered with "no such method" and answer them without a managed call.

4.8 does this itself: the source generators register a method trampoline per (name, argument count) for each script
class, and `CSharpInstance::_callp` looks the call up in the script's trampoline table and answers a miss with
"invalid method" in the engine; only scripts built by older generators fall back to the managed walk. The patch is gone.

Repro: `engine/repro/calls/run.sh <editor> <out dir> <release template>...` exports the project once and runs it on
each template. 2000 C# nodes without `_Notification` get a notification each frame and an `Object.call` of a native
method; other classes check that a class with `_Notification`, a class that inherits it, a method with the same name on
another class and a method called with another argument count still get their calls. Three runs each, alternating the
templates, over 240 frames (2000 plain `Node`s get the same notification, the floor of a notification that never
reaches a script):

| Release template | Wrong answers | Notification to a node without `_Notification` | Same to a plain `Node` | `Object.call` of a native method |
|---|---|---|---|---|
| 4.7.2, no patch | 0 | 167-170 ns | 20-22 ns | 1665-1861 ns |
| 4.8-rc2 | 0 | 82-94 ns | 17-18 ns | 1560-1674 ns |

On 4.7.2 the patch measured 68-71 ns for the same notification on a quieter machine, against 153-175 ns without it.
What is left on 4.8 is the trampoline lookup and the script instance's own bookkeeping; calls the class does answer go
through the generated trampoline instead of the name walk.

### 8. Physics queries return a new Dictionary or Array per call (new queries in 4.8)

Also a cost. `PhysicsDirectSpaceState3D.IntersectRay`, `IntersectShape`, `CastMotion` and `GetRestInfo` return a new
`Dictionary`, `Array` of `Dictionary` or `float[]` per call. In C# each one is a tracked wrapper, and each key read
makes a `Variant`. The character controller and the ground checks of other players run several queries a frame. Godot
4.8 adds non-allocating queries (godotengine/godot pull request 113970, merge commit
aa5b7ef8ffe8030a3cf6f9c87bc9a63105d17d59): `intersect_ray_into`, `intersect_point_into`, `intersect_shape_into`,
`cast_motion_into`, `collide_shape_into` and `get_rest_info_into` on the 3D and 2D space states. Each fills a result
object the caller keeps (`PhysicsIntersectRayResult3D` and so on). On 4.7.2 patch 0008 backported them under the same
names; on 4.8 they are the engine's own, so the patch is gone.

The game takes the `_into` forms under `#if GODOT4_8_OR_GREATER`, and keeps the Dictionary forms otherwise. The result
objects are kept per query helper (`RayQuery`'s ray, `NxController`'s four, one per two-sided space), not per call site:
they are used on the main thread only, and every caller copies the fields it needs out before the next query of that
helper, so call sites can share one.

Repro: `engine/repro/physics-into/run.sh <godot> <out dir>` (headless, any build). It compares every `_into` result
with the Dictionary form on random 3D and 2D scenes, then times both from GDScript. On 4.7.2 without patch 0008 it
exits non-zero ("INTO missing").

| Engine | Checks | Wrong | ns per call, Dictionary form → `_into` (ray, 16-result shape, rest info) |
|---|---|---|---|
| 4.7.2, 0001-0008 | 133465 (42500 3D, 90965 2D) | 0 | 891 → 706, 1051 → 945, 1147 → 1078 |
| 4.8-rc2, official | 133465 | 0 | 870 → 713, 1258 → 999, 1305 → 1112 |
| 4.8-rc2, 0001-0005 | 133465 | 0 | 1011 → 756, 1211 → 1136, 1375 → 1218 |

In the game (release export on the 4.7.2 template with 0001-0008, Tria with 20 other players, main thread, per frame, averaged
over 1200 frames; two runs of the game built with the Dictionary forms, three built with the `_into` forms):
`Dictionary` wrappers 28.5-30.3 → 2.6-3.5 (what is left is text layout, not physics), `Array` wrappers 11.5-11.6 →
0.4-0.5, all non-object wrappers 60 → 21-24, allocated bytes about 28 KB → 20-23 KB. The physics share of the frame
was already small (under 0.1 ms), and its change is within the run-to-run noise.

### 9. Freeing a shader version reads its slot after giving it back (patch 0040)

`ShaderRD::version_free()` (`servers/rendering/renderer_rd/shader_rd.cpp`) locked `version->mutex`, freed the version's
slot in `version_owner`, and then unlocked and deleted `version->mutex`, read from the slot it had just freed. With a
separate render thread, frees run on the render thread while the main thread makes shaders itself
(`RenderingServerDefault::shader_create_from_code` does not queue when resources can be made on any thread). The free
list hands out the last freed slot first, so a `version_create()` on the main thread could take that slot in between
and put its own mutex there. The render thread then unlocked and deleted the new version's mutex, and the old one stayed
locked and leaked. What followed depended on timing: `std::system_error` ("Invalid argument") or a glibc assertion on
the next lock of the deleted mutex, a wait on it that never ends, or a damaged heap.

The fix copies the mutex pointer before the slot is freed. The code is the same in the 4.8-stable tag and on Godot's
master branch as of 2026-12-21. On `safe` both calls run on the main thread, so the bug cannot happen there.

Repro: `engine/repro/shaderfree` makes 200 small fog shaders a frame on the main thread for 40 s while the render thread
frees those of the frame before.

| Engine | separate | safe |
|---|---|---|
| Official 4.7.2 | 2 of 3 runs hang | |
| 4.8-stable without patches | 4 of 4 fail (3 crashes, 1 hang) | 0 of 1 fails |
| 4.8-stable, 0001-0039 | 12 of 12 runs fail (8 crashes, 4 hangs) | 0 of 3 fail |
| 4.8-stable, 0001-0040 | 0 of 8 fail (52,000 to 97,000 shaders each) | 0 of 1 fails |

The runs were made one at a time on a machine under other load. The two patched 4.8 rows were in part run in turns, on two builds
with the same flags that differ only in this patch. In a debugger, one hang showed the render thread waiting on the
version's mutex in `version_free()`, and four aborts were in the lock of that mutex, on either thread. The memory of
the process stayed at 0.7 to 1.2 GB, so these are not failures from a lack of memory.

The shader compile check (`tools/shadercheck/run.sh`, 5411 forms, separate) meets the same bug less often:

| Engine | Runs that fail |
|---|---|
| 0001-0039 | 2 of 10 (1 abort, 1 hang) |
| 0001-0040 | 0 of 10 |
| 0001-0039, with a 1 ms pause right after the slot is freed | 4 of 4, each within 6 s, in the lock of a deleted mutex |
| 0001-0040, with the same pause | 0 of 4 |

A hang of the check can also be a crash: in one, the main thread hit the damaged heap inside `free()`, and the crash
handler then waited for good on the allocator's lock.

The check's log can also show `header != String(shader_file_header)` or `br != variant_size` from `_load_from_cache`,
on passing runs and with patch 0040 as well. A shader reads its cache file while another one with the same code writes
it. The engine then compiles that shader again, so the result is right.

### 10. A window resize draws with the new size on the old swap chain (patch 0046)

`RenderingDevice::draw_list_begin_for_screen()` took its draw area, viewport and scissor from the size of the surface,
not from the swap chain whose image it draws on. With the separate render thread, the main thread can write a new
surface size (`window_set_size()`, or a window manager that resizes the window) after the render thread has acquired an
image. When the window grew, the frame then drew outside the image and its framebuffer. On an NVIDIA GPU that is a
lost device ("Vulkan device was lost", Xid 13 "WIDTH CT Violation" in the kernel log), at the start of the game when a
window manager resizes the new window, or on a later resize.

Three more places read or wrote the same size during a resize:

- The Vulkan driver made the framebuffers with the surface size and the images with the size of the swap chain.
- The drivers cleared the "needs resize" mark at the end of the resize, so a size that arrived during it was lost until
  the next one.
- The drivers wrote the size they had used back into the surface, over a newer one from the main thread.

The fix: each swap chain keeps the size it was made with, and `swap_chain_get_size()` gives it to the draw area. The
surface size is read once per resize and not written back, the Vulkan framebuffers have the size of the images, and the
mark is cleared before the size is read. A window with no size (minimized) skips the frame as before. The cost is
one virtual call per screen draw. Vulkan, D3D12 and Metal have the same change; only Vulkan was compiled and run. The
draw area code is the same on Godot's master branch as of 2026-12-22. On `safe` both sides run on the main thread, so the
bug cannot happen there.

Repro: `engine/repro/resize` gives the window a new random size every frame and minimizes it once a second. On Mesa's
software Vulkan (lavapipe) the fault only crashes the process, so use that to see the bug:

`VK_DRIVER_FILES=/usr/share/vulkan/icd.d/lvp_icd.json engine/repro/run.sh <godot> resize separate 6 <out dir>`

| Run | Without 0046, separate | With 0046, separate | safe |
|---|---|---|---|
| Repro on lavapipe with the validation layer, 5 s | 6 of 8 crash, with framebuffer and render area errors | 0 of 12 crash, no such error (4 hang, see below) | 0 of 8 crash |
| Repro on an RTX 3060, 5 s six times and 60 s once | not run | 0 of 7 fail | 0 of 3 fail |
| Repro on an RTX 3060, 5 ms pause between acquire and draw | 1 of 1 loses the device | 0 of 60, about 1400 frames with another size | |
| Start of the game with a window manager | 1 of 48 loses the device (2 of 13 in the full screen check) | 0 of 200 | 0 of 52 (without 0046) |

A lavapipe run can also hang: Mesa's X11 swap chain waits for good for a present. The longer the run, the likelier. It
is not this bug: runs of 20 s hang as often without the patch on `safe` as with it on either model, in the same call.
No run on the RTX 3060 hung.

### 11. Quitting with low priority pool work queued never ends (patch 0049)

At quit the engine waits until every thread of its worker pool has counted itself as idle
(`WorkerThreadPool::exit_languages_threads()`). A thread counts itself only when both task queues are empty. Low
priority tasks may use three in ten of the threads. With more of them queued than that, the other threads wake up for
the quit, see the queue, do not count themselves, and go back to sleep. When the queue is done nobody wakes them again,
so the main thread waits for good: no message, no CPU time, every thread asleep.

The renderer queues such tasks itself. Every specialized pipeline it compiles in the background is a low priority task,
so a quit soon after a scene appears can hit this, most likely on a busy machine. This happens on `safe` and on
`separate`.

The fix: a thread that finds both queues empty also wakes the threads that have not counted themselves yet.

Repro: `engine/repro/quitpool` queues 200 short low priority tasks and quits. A hang is a run that does not end in 30 s.

| Engine | separate | safe |
|---|---|---|
| 0001-0046 | 2 of 2 hang | 2 of 2 hang |
| 0001-0046 and 0049 | 0 of 4 hang | 0 of 4 hang |

In the game: `res://tests/interact_draws.tscn` draws many new materials and quits. With no pipeline cache
(`user://vulkan/*.cache` removed, `__GL_SHADER_DISK_CACHE=0`) its pipelines are still compiling at the quit. The main
thread of a hung scene waits at the same addresses as in the repro. With a warm cache nothing is queued, so the hang shows
only on the first runs of a scene. With the patch such a cold quit takes 5 to 14 s, because the queued pipelines are
compiled first.

| Engine | No pipeline cache | Warm cache |
|---|---|---|
| 0001-0046 | 5 of 5 hang | 0 of 76 hang |
| 0001-0046 and 0049 | 0 of 59 hang | |

### 12. A draw with no distance to the camera ends the process (patch 0050)

The renderer sorts its transparent draws by their distance to the camera. The distance comes from the draw's transform,
its box and its sorting offset, and one NaN in any of them makes it NaN. A NaN compares false with everything, so the
sort (`SortArray`) finds no end where it counts on one: `unguarded_linear_insert()` reads and writes in front of the
list. An editor build has a test there, prints "bad comparison function; sorting will be broken" and goes on. An export
template has none and ends with SIGSEGV (GitHub issue #249). Whether it happens depends on the place the draw has in the
list, so a NaN can go unnoticed for minutes. It happens on `safe` and on `separate`.

The fix: a distance that is not finite becomes 0 where the lists are filled, in Forward+, in Mobile and in Compatibility
(the fallback on a system without Vulkan), for both sort kinds. The other sorts of the renderer whose key comes from a
transform have the same repair: omni, spot and area lights, reflection probes, decals, the path tracer's lights and
decals, the particles Compatibility sorts by view depth, and the y sort of canvas items. A finite distance keeps every
bit. The cost in the fill is one compare per instance: 2.1 ns before and 2.5 to 2.75 ns with it in a loop of the same
shape, at most 3 us for 5000 instances. The engine reports the feature tag `finite_sort_keys`.

The game does not depend on the patch: on an engine without it `AlphaSortGuard` puts one draw in each world that the sort
always finds first, and the loaders take values that are not finite out of the models. With the patch the worlds get no
such draw. The draws' own sort bounds (below, "The order of blended draws") go through the same repair.

Repro: `engine/repro/nandepth` gives ten of 100 transparent quads a NaN sorting offset, ten different ones in each frame, for
1500 frames. It runs on the editor, where the fault only logs an error (`sort_errors` in the output of `run.sh`), since a
template takes no `--path`. The export below is a small C# project with one such quad per frame, 4000 frames.

| Run | Without 0050 | With 0050 |
|---|---|---|
| Repro in the editor, separate, 3 runs | 5, 5, 5 sort errors | none |
| Repro in the editor, safe, 3 runs | 5, 5, 5 sort errors | none |
| Repro in the editor, Compatibility, seeds 249, 1 and 2 | 5, 3, 1 sort errors | none |
| `game/tests/alpha_sort_guard.tscn`, the world without the guard | 24 sort errors | none |
| Export: NaN sorting offset, box, transform, or all three | 4 of 4 end with SIGSEGV | 4 of 4 run to the end |

### 13. A release build ends without a word (patch 0051)

Godot's crash handler is left out of release templates, so a crash in the engine, a driver or a system library left only
what the system keeps: systemd's crash record on some Linux systems, one line of the event log on Windows.

With the patch, a release template writes `crash-<process id>.txt` to the log folder from inside the crash: the signal or
exception, the registers, the stack of the thread that crashed, and the build id of each library in it. There are no
names in it, a release build has none. The next start of the game moves it into `last-crash.log`.

- **It runs only in a crash.** Before that it costs one signal stack per thread (64 KB of address space, no memory until
  it is used; 20,000 threads started and joined one after the other take about a second). A null reference caught in C# takes
  the same 2 to 3 microseconds with and without the patch, on .NET's garbage collector and on Satori. An editor and a debug template keep Godot's own
  handler.
- **It works in a broken process.** The Linux handler uses system calls and memory that `/proc/self/maps` shows as readable: no
  allocation, no lock, and no `backtrace()`, which can wait for the lock of the library loader. It walks the stack by itself, by the
  tables every library carries for C++ exceptions (`.eh_frame`), and by the frame pointer through C# code. When the stack is damaged it
  lists every word that can be a return address. The Windows one reads through `ReadProcessMemory` and walks with
  `RtlVirtualUnwind`.
- **C# comes first.** The handler is installed before the .NET runtime, which then takes each signal first and hands on
  those that are not from C# code. A null reference in C# is still a `NullReferenceException`. When the runtime ends the
  process itself (an unhandled exception, a stack overflow in C#), Linux gets a record too, but the reason and the
  names of the C# functions are in what the runtime writes to standard error, which the game keeps.
- **On Windows the runtime does not hand on everything.** For a fault in native code that C# code has called it ends the process at
  once. The handler records such a fault before any other handler runs. A library may still take the fault and the game goes on, so the
  record says when it was written, and a run writes at most eight of them. The next start of the game does not take such a
  record for the end when the run went on writing to its log, and a clean quit removes it. The look at the stack can fault itself
  when the stack is damaged: the handler then goes back and lets the first fault go its way. A fault that a library takes costs
  5 to 10 microseconds more.
- **The process ends as before**, with the same signal and exit code, so `coredumpctl` and the Windows event log still
  have it.
- **Nothing private.** Files are named without their folder; a register that is no address and looks like text is left out; no
  other memory is copied.
- **What it cannot see:** SIGKILL and, on Windows, heap corruption and fail-fasts, among them the runtime's own ends,
  which no code in the process gets to see. The event log names those.

`engine/crash-names.py <last-crash.log> <symbol file>` prints the report with function names. The symbol file is the
`*.debugsymbols` file of the release template, one per platform. It belongs to exactly one build (the script compares the build
ids), and another build of the same source does not replace it, so it has to be kept for each engine release: it is in the
release's `symbols` archives.

`engine/repro/crashrecord/run.sh <Godot source> <out dir>` forces 16 kinds of crash on two threads and checks the
record and the exit code of each, without an engine build. `run-windows.sh` beside it does so for what is special on Windows,
with a MinGW-w64 and Wine: faults that a library takes itself, below C# code and with a damaged stack, and a crash while
other threads take theirs.

A small C# export that dies on purpose, one run per row and garbage collector (.NET's and Satori), Linux:

| Death | Exit code before | Exit code with 0051 | Record |
|---|---|---|---|
| Fault in a library called from C#: main thread, C# thread | 139 | 139 | 17 and 11 frames, down to the start of the thread |
| The same on a thread of the engine's pool | | 139 | 11 frames |
| `OS.crash()` | 132 | 132 | 20 frames |
| `raise(SIGABRT)` from C# | none: the signal was lost and the game went on | 134 | 18 frames |
| `abort()`, double free | 134 | 134 | 19 and 22 frames |
| Fault in C#, unhandled exception (2), stack overflow in C# (2), `FailFast` | 134 | 134 | 12 to 34 frames |
| SIGKILL, SIGTERM | 137, 143 | the same | none |
| 72,000 null references and divisions by zero in C#, caught, on five kinds of thread | | all caught | none |

For one of them systemd's record had the whole stack as well: the same 11 frames.

**Windows has had less testing:** only under Wine 11, never on a real Windows. A release template built with GCC and the
UCRT (without Direct3D 12, ANGLE and AccessKit) with the same C# export, .NET's garbage collector:

| Death | Exit code, engine ms7 | Exit code with 0051 | Record |
|---|---|---|---|
| Fault in a library called from C#: main thread, C# thread, the engine's pool | 5 | 5 | 19, 11 and 12 frames |
| `OS.crash()` | 29 | 29 | 22 frames |
| `abort()` | 3 | 9: Wine's `abort()` ends differently when there is a handler | 21 frames |
| Fault in C#, unhandled exception, `FailFast` | 5, 82, 35 | the same | none, the runtime's words name it |
| 72,000 null references and divisions by zero in C#, caught | all caught | all caught | none |

In a small .NET program a fault on a native thread without C# code gave a whole record too, and so did one that a library takes itself:
the program went on. The handler alone, in a program without .NET, gave whole records for 11 of 12 kinds of crash on the
main and on another thread. The twelfth, a stack overflow in native code, is **unproven**: the handler keeps 64 KB of each stack
for it (`SetThreadStackGuarantee`), but Wine ends such a process itself, with or without the handler.

### 14. Nothing says which draw has no position (patch 0052)

Patch 0050 keeps a draw without a distance from ending the process, but the draw is still wrong, and the renderer sees it
long after the value was set. With the patch the log names the node, with its transform, its box and its sorting offset:

`Value that is not finite: /root/Main/Bad Bad:<MeshInstance3D#...>: instance, transform [...], box [...], sorting offset nan`

- **Only on a bad value**, once per instance and at most 32 in a run. A camera with such a transform gets a line without a
  node. A node freed before the main thread reads its path is called "an object that is freed by now".
- **The test** is one finite test of the transformed box when an instance is updated and one of the sorting offset when it is
  set. The rest is out of line, and a large but finite value gives no line.

Forced on a release template without a display, on `safe` and on `separate`: sorting offset, one infinite side of the box, a
box of NaN, transform, camera and a node freed at once give one line each, 60 bad draws give 32, and good and very large
draws none.

The cost, ns per call in a loop over 2000 instances (release template, no display, so no graphics work in it). Each number is
the median of 12 runs, base and patch in turn, of the fastest of 1500 rounds, with the range over the runs in brackets:

| Call | Without 0052 | With 0052 |
|---|---|---|
| Transform set and update | 89.0 (88.3 to 90.6) | 90.1 (88.6 to 96.1) |
| Box set and update | 87.9 (86.4 to 108.7) | 88.6 (87.5 to 90.1) |
| Sorting offset set | 3.6 (2.5 to 4.5) | 3.9 (2.7 to 5.3) |
| Camera transform set, once per camera and frame | 29.0 (28.8 to 40.0) | 36.8 (36.7 to 37.0) |

For the instances the difference is smaller than the range between runs. The camera's 8 ns is real, once a frame.

### 15. The audio thread can read bus details that are freed (patch 0057)

Setting a playing sound's volume or bus swaps its bus details, and the main loop deleted the old ones one iteration later. The
mix copies those details on the audio thread with nothing that holds them. An audio thread that is held up in that copy for
longer than one main loop iteration, a few ms at a high frame rate, read freed memory. With the patch they are deleted only
when the mix is not inside the playback list, the rule the playbacks themselves already had.

This was found by reading the code, after one crash on the audio thread while a map was entered on Android left no stack.
That this was its cause is **unproven**.

Repro: `engine/repro/busdetails/run.sh <Godot source> <out dir>` runs the source's own list and cleanup under the address
sanitizer, with an audio thread that is held up for 5 ms in each copy: a heap-use-after-free without the patch, clean with it.

### 16. One changed value uploads the whole block of its material (patch 0065)

`material_set_param` marks the material, and the next frame filled its whole uniform block again and uploaded all of it: about
1000 bytes for one number in the game's effect shaders. A fight changes over a hundred of them per frame. With the patch the
storage keeps the names that were set. It fills in only these, leaves out what comes out as it was, and uploads the bytes from
the first changed one to the last. It stays one upload per material: two writes to one buffer in a frame wait for each other.
A new shader, a buffer of a new size and more than 16 names in one frame fill the whole block as before.

A measuring build compared the bytes sent with the whole block at each of 3.05 million updates (maps, character window,
previews, shop, fights, on both data sets): never a difference. In the fights one update sends 65 bytes instead of about 1020.

The fight of `game/tests/effect_fight_cost.tscn`, whole frames with nothing to hold them back (drawn, not presented), 1280x720, a quiet
machine, six pairs in turn. Before: the engine without patches 0064 and 0065, and effect meshes that are not drawn still
write their values. After: both patches, and those meshes write nothing. Medians in ms, the range of the six runs in brackets:

| data | players | frame before | frame after | render thread before | render thread after | main thread before | main thread after |
|---|---|---|---|---|---|---|---|
| KMS | 10 | 3.77 (3.69-3.83) | 3.49 (3.43-3.64) | 2.09 (1.76-2.28) | 1.42 (1.37-1.58) | 1.15 (0.94-1.25) | 0.90 (0.86-1.05) |
| KMS | 30 | 9.23 (8.97-9.93) | 8.63 (8.16-9.01) | 6.15 (5.60-7.07) | 4.85 (4.12-5.53) | 3.19 (2.93-3.71) | 2.99 (2.47-3.37) |
| GMS2 | 10 | 4.07 (3.88-4.25) | 3.91 (3.79-3.96) | 2.23 (2.00-2.48) | 1.68 (1.55-2.02) | 1.19 (1.04-1.34) | 1.08 (0.97-1.31) |
| GMS2 | 30 | 11.14 (10.39-12.70) | 9.63 (9.31-9.84) | 7.97 (7.27-9.98) | 6.12 (5.34-6.70) | 4.05 (3.68-4.88) | 3.66 (3.24-3.97) |

The frame and the render thread were faster in all six pairs of each row, the main thread in four to six. The GPU's time did not change.
A seventh pair, the first one, is left out: other work was still ending beside it. With it the KMS frame is faster in six pairs of
seven at both counts, and the render thread in all seven (GMS2 has no first pair).

Most of it is the engine's. The two patches alone, with nothing written for undrawn meshes on both sides, take 2 to 10 % off the
frame (0.10 to 1.04 ms, faster in five or six pairs of six); the unwritten values alone, on the engine without the patches, up to 5 %
(0.02 to 0.54 ms, faster in four to six pairs of six).

### 17. Shaders compiled ahead hold the frame (patch 0080)

A loading thread that makes a shader and has its pipelines compiled before anything draws them should cost the frame nothing. It
did, in three ways, each seen in the stacks of the rendering thread during a long frame:

- A thread of the shared worker pool that waits runs other queued tasks meanwhile, and the rendering thread is one of them. While
  it waited for the small tasks of a frame, or for the next frame, it picked up a shader or pipeline compilation: 30 to 90 ms for
  a shader, hundreds for a pipeline. The compilations now have two pools of their own, shaders and pipelines, each with half
  the processors. Two, because a pipeline's task may wait for its shader.
- The translation of a shader's code (13 to 27 ms) was done under the lock that a frame's materials take for their parameters. The
  translator has its own lock now, in both renderers.
- A material's parameters need its compiled shader, so the next frame waited for the shader of every new material, drawn or not.
  A 3D material that no instance uses now stays queued while its shader is being compiled.

What a frame does draw is waited for as before.

### 18. A freed object's callback reads a released handle (patch 0081)

When a native object is freed, the C# side is told through the handle of its managed instance. The exchange of the strong handle
for a weak one releases it when the managed instance was already collected, and the callback then failed with `Handle is not
initialized` (once in some dozens of runs that put many players into view and took them out again). It now looks first, under
the lock the release takes.

### 19. A texture waits for only one of the workers its layers went to (engine commits 50ba866dbe and 71223ff13e)

A texture made on a loading thread goes to the graphics card by one of several transfer workers, and each layer of an array
picks a worker of its own. The engine remembered only the last operation of a texture. When the array was used or freed, it
waited for that one worker; the image barriers of the others were recorded later, some of them after the image was gone. Mesa's
Radeon driver reads the image there and ends with SIGSEGV. NVIDIA's driver often goes on, and the validation layer then reports
the destroyed image, but in the game it ends with SIGSEGV at the same place too. It needs an array whose layers went to more than
one worker, so it comes with several loading threads at once: in the game, in the first seconds on a map, or when a monster or
another new model appears.

The fix: a texture keeps the last operation of every worker its layers went to, and all of them are waited for. That is 16 bytes a
texture and one small allocation for a texture that used more than one worker; there is no new lock and nothing per draw.

A second gap beside it: a worker that had been waited for counted as done a moment before it handed its barriers over, so another
thread could use or free the texture without them. The barriers are handed over first now. It was seen only with a delay of 3 ms
put into that moment.

Repro: `engine/repro/arraylayers` makes and lets go arrays of 30 layers on two threads while four others upload plain textures, for
10 s under the validation layer (`validation_errors` in the output of `run.sh`). It is run by hand: on an NVIDIA card this scene
counts errors without a crash, on a Radeon the unpatched engine crashes, and Mesa's software Vulkan is too slow to show it each
time.

### 20. A resource written in two frames in a row has no barrier between them (engine commits 9a128c3034 and 36dd9234e0)

The render graph puts a barrier between two writes of one resource when it knows a command of this frame that wrote it before. It
forgets the commands of a frame at the frame's end, so the first write of a frame got a barrier only when the kind of use had changed
since the frame before. A resource written once a frame in the same way, and not read in between, had none: the graphics card may
then run the two writes in any order, or at the same time. Vulkan gives no order between render passes either, also not within one
command buffer.

The graph does remember in which stages the frame before used the resource. When it did, the first write of a frame now gets its
barrier as well, for buffers (9a128c3034) and for textures (36dd9234e0). The game meets the case some hundred times a frame with
buffers and twice with depth targets; nearly all of it goes into barriers that were recorded anyway (town, fight and a boss: the same
number of barrier calls, two more textures in them). The frame time did not change measurably.

One case is left, by reading: a part of a texture written in the same way in two frames, when another part of it is read first in the
second frame.

Repro: `engine/repro/writewrite/run.sh <editor> <out dir> [gpu index]` writes a buffer or a texture once a frame for 200 frames in
seven ways under the validation layer's synchronisation check. Without the barriers the layer reports 199 writes after a write for
each of the seven, with the one for buffers alone still for four (a storage image, the slices of one, a colour target, a depth
target), with both none. The layer needs two settings for this that are off by default, which the script sets.

### 21. Android: a changed surface ends the frame another thread is recording (engine commit 9d3a91556c)

On Android the game runs on a thread of its own that also hears of every change of the surface; the first changes come while the app
opens. At each change that thread freed the swap chain and made a new one. Freeing it first ends and submits the frame in
work, and with the separate render thread another thread was recording that frame. The render graph then counted and sorted
commands while more were added: the app died with `Index p_index = N is out of bounds (count = N)` or SIGSEGV, or the picture
stood still for good. In a test app that changes its size 24 times within five seconds, 35 of 60 starts failed.

The fix: the render thread frees and makes the swap chain itself, between two frames, and the game thread waits for it.

A second gap beside it: Android takes the surface away when the app goes to the background, and nothing may draw on it once the
app has answered. The app answered at once. It now waits until every frame handed to the renderer is drawn, two seconds at most:
the game thread can be in a long load, or wait for the thread that asks. After two seconds it answers anyway, with a warning in the
log. A frame can then still be drawn on the lost surface; the graphics driver refuses it and the app runs on.

Both cost nothing in a frame; they run only when the surface changes or goes.

On the PC the same happens when a second window of the system is closed while the main one draws. The game opens none: the setting
`display/window/subwindows/embed_subwindows` keeps its default (on), so its pop-ups and dialogs are drawn inside the main window, and
the system's own file dialog has no swap chain of the engine. The change above does not fit there as it is, because Windows expects
the thread that closes a window to answer its messages meanwhile. This gap is open.

Repro: `engine/repro/subwindow` opens and closes a second window for 10 s (on the PC, for the open gap). On Mesa's software Vulkan
an engine with the gap failed in 10 of 10 runs with the separate render thread (9 stood still, 1 crashed) and in none of 5 with the
safe one.
`VK_DRIVER_FILES=/usr/share/vulkan/icd.d/lvp_icd.json engine/repro/run.sh <godot> subwindow separate 10 <out dir>`
Without that variable it runs on the real GPU, where it was not tried.

### Results

`engine/repro/run.sh` on Linux (X11, Vulkan), the official 4.8-rc2 build against the patched build. A run fails when it
exits non-zero, logs one of the bug's errors, or hangs (no quit within its time limit, or a flood of errors).

| Repro, model | Stock 4.8-rc2 | Patched |
|---|---|---|
| txtrace, separate | 8 of 8 runs abort in `finalize` at quit | 5 of 5 clean |
| quit, separate | 3 of 3 runs abort in `finalize` | 5 of 5 clean |
| matstress, separate | 3 of 3 runs hang: 2.2 million `self_list.h` errors | 5 of 5 clean |
| handles, separate | 3 of 3 runs crash: `ObjectDisposedException`, `Handle is not initialized`, SIGSEGV | 5 of 5 clean |
| compositor, separate | 5 of 5 runs crash (`rc=134`, `compositor_effect_free` on uninitialized `Compositor` slot) | 10 of 10 clean |
| txtrace, quit, matstress, handles on safe | | 8 of 8 clean |

On 4.8-rc2 the txtrace runs logged no glyph upload error before the quit abort (on 4.7.2, 113 in 6 runs). The text
server still hands the page's own `Image` to the queued texture update, so the race is still in the code and patch
0001 stays. On 4.7.2, `handles` aborted at quit (bug 2) before the race showed; on 4.8-rc2 it crashes on bug 4 itself.
Patch 0004 is needed beside the first three: on a 4.7.2 build with patches 0001-0003, 7 of 11 runs crashed (SIGSEGV)
or hung on `ObjectDisposedException`.

## The edges of a piece of a large texture (patch 0099)

A piece of a texture drawn with its UV held inside (`clipUV`, a nine-patch, `REGION_RECT` in a canvas shader) gives the
pixels the edges of its region. Forward+ and Mobile sent them as half floats, whose steps are 1/2048 of the page in its last
half: up to a pixel of a 4096 page. A stretched piece there showed a row of its neighbour or lost one of its own. They are
sent as full floats now. The data of an instance is the same 128 bytes, and Compatibility always had full floats.

Pages up to 2048 were exact before as well, so a page need no longer stay small for its edges.

Check: `tests/canvas_region.tscn` (no game data; run it with each rendering method) draws pieces of pages of 1024, 2048 and
4096 pixels 24 times as large, plain, mirrored, turned and as nine-patches, beside the same pixels in textures of their own.

## The order of blended draws (patches 0094 and 0095)

The client sorts everything it blends by the centre of the object's bound along the view minus the bound's radius, far ones
first; a shell made of several meshes goes by the mean of its meshes' centres and no radius. Godot sorts by the distance from
the camera to the middle of the box, plus an offset per node, so the game used to write such an offset for each blended draw
whenever it or the camera moved, 1,300 a frame on the busiest map.

With the patches a draw can carry the bound itself, in its own space, and the renderer works the client's key out where it
fills its lists, for each camera, from the bound, the place it draws the instance at and that camera. The game gives it once.

- **Field meshes, placed cubes and effect meshes** give their model bound when they are made (`AlphaSort.Give`).
- **Characters** give their bones' bounds once (`CharacterAlphaSort`). The engine merges them at the pose it draws, in
  `ms2_pose` for the bodies it poses and from the skeleton for the others.
- **Particle systems** give a bound when a step changes it, beside the upload of their quads.
- **An offset stays an offset**: it is taken from the key, for the fixed steps between the parts of one object.
- **A draw that gives nothing** is sorted as before; it costs one test of a flag in the fill.
- **A camera without perspective** counts from its near plane, as Godot does for the draws that give nothing.
- **An engine without the patches** draws in Godot's own order: the first line of the log says so, and a check scene and the perf
  gate stop there (`EngineNeeds`).

`game/scripts/NativeSort.cs` is the only door to it: a table of functions, no new method of the public C# API. The checks
(`char_alpha_sort`, `effect_alpha_sort`, `placed_alpha_sort`, `anim_bake`) read the engine's bounds back and compare them with
the client's rule; `trigger_mesh_animation` does so for the copies that stop moving. `sort_order` reads from the picture which of
two draws is on top, on any of the three renderers.

Against the offsets, on the editor build: the old and the new way ran at the same time on one PC, six pairs of each, medians
over the pairs, 600 frames each. Main and render are the threads' own time in ms per frame; the PC was busy (load 15 to 32).

| Case | Written per frame | Main thread | Render thread |
|---|---|---|---|
| `02020120_bf`, camera panning | 1,307 offsets → 344 particle bounds | 3.33 → 2.79 (lower in 6 of 6) | 22.43 → 22.07 (6 of 6) |
| `02000110_bf`, a boss casting | 108 → 4 | 1.09 → 1.02 (6 of 6) | 19.17 → 19.14 (4 of 6) |

Every frame of both maps is the same picture as before with both data sets (`--fixed-fps 60 --write-movie`), outside the box
around the player, whose hair differs between two runs of one build too.

## The scene in the colours of the screen (patch 0106)

The client draws its scene into a target with 8 bits a channel, in the values the screen shows, with its HDR option on or off
(CreateRenderTargetSurface @0x1416a3cd0).
The shaders here write the same values. The engine took them for linear light in a 16-bit buffer, so every frame made a round trip
over the whole picture: a copy to 8 bits for the see-through draws, the copy back, a pass from display values to linear light and
the tonemapper's pass back to display values.

A viewport can be asked for display colours now (`viewport_set_use_display_colors`). Its scene is drawn in 8 bits from the start,
opaque and see-through, and where nothing is left to do to the picture it is drawn into the viewport's own texture: no pass
follows. `RendererSettings.SetDisplayColours` is the only door to it, and an engine without the patch keeps the old way.

| Case | Way |
|---|---|
| Plain, with the HDR option's bloom on or off, also with item outlines and ray traced sun or ambient shadow | into the viewport's texture |
| MSAA | 8-bit samples, resolved into the viewport's texture |
| SMAA, FSR 1 | an 8-bit scene, which the filter reads itself |
| Brightness, contrast or a colour correction of the environment | an 8-bit scene, a copy and the one pass that does it |
| FXAA, a 3D scale without FSR | the 16-bit buffer, as before: these filters mixed linear light |
| HDR output, path tracing | the 16-bit buffer, as before |
| Character windows, portraits, pets, mounts, cubes, the design preview | as the world, into a texture of 8 bits (see below) |
| The logo cube of the start page, the views of glow, shimmer and outlines | the 16-bit buffer, as before |

The engine chooses by itself when an option changes in play (`RenderSceneBuffersRD::configure`). An effect that writes the colour
buffer tells the two apart by the format of the texture (`Ms2Bloom`); a shader of the background by `ms2_display_colours`.

Check: `tests/scene_colours_check.tscn` stops a field, takes each picture old, new and old again, and compares the levels per
channel. With `--switch` it goes through all options in turn and compares each picture with the one the option showed before.

GPU time of the passes, old and new way in turns on the same spot of Tria (medians, ms):

| Pass | 3060, 1080p | 3060, 4K | Radeon iGPU, 1080p |
|---|---|---|---|
| Copy of the background | 0.09 -> none | 0.31 -> none | 0.52 -> none |
| See-through draws, before with their copy | 0.33 -> 0.25 | 1.04 -> 0.74 | 2.75 -> 2.40 |
| Copy back | 0.08 -> none | 0.84 -> none | 0.35 -> none |
| To linear light, tonemapper | 0.18 -> none | 0.70 -> none | 0.99 -> none |
| All passes | 4.13 -> 3.70 | 8.91 -> 7.27 | 24.35 -> 22.04 |

The 3060 was held at one clock for this (1.95 GHz, memory 7.3 GHz). A card that is not busy lowers its clock, and then the times of
two builds cannot be compared.

Measured again at 1080p in an engine that also has the patches 0102 to 0105, 0110 and 0111 (sum of all passes, medians, ms):

| Engine | 3060 | Radeon iGPU |
|---|---|---|
| Without these patches and 0106 | 3.43 | 23.05 |
| With them, old way | 2.45 | 16.95 |
| With them, new way | 1.93 | 14.77 |

With the HDR option on, at 1080p in the same engine, both ways in turns on one spot (medians, ms, Radeon iGPU at 2.2 GHz). Until
its bloom could read and write the 8-bit scene, this option kept the 16-bit buffer:

| Pass | Queenstown | Tria |
|---|---|---|
| Copy of the background and see-through draws | 0.63 -> 0.30 | 2.35 -> 2.03 |
| Copy back | 0.33 -> none | 0.33 -> none |
| To linear light, tonemapper | 1.05 -> 0.13 | 1.04 -> 0.13 |
| The bloom's passes | 1.40 -> 1.03 | 1.39 -> 1.02 |
| Sum of all passes | 14.35 -> 12.21 | 16.88 -> 14.83 |

The bloom then starts from a scene rounded to 8 bits, as the client's does. In most views that moves the picture by 1 or 2 of 255
levels, by more than 2 in 0.2 % of it. An even, bright area that lies just at the threshold of the bright pass can fall on the other
side of it: a pale cloud of field 02000010 lost 9 levels of its green (1.5 % of that view by more than 2). Dark parts moved by 2
levels at most, and nothing over white is lost, because the bright pass and the final mix cut the scene at white before too.

The character views of the windows (the paper doll, the portrait, the pet, the mount, the cubes, the design preview) are in display
colours too: `RendererSettings.SetViewDisplayColours` after the view's viewport is added, which `RefuseDisplayColours` takes back for a
view that falls back to its environment's conversion. Their pictures are the same as in the float buffer (the 33 pictures of the
preview window light check without an animation in them differ by 1 of 255 at most; the others differ by as much between two runs).
The card's time for the 12 view states of the check, 300 pixels each, on the 3060: 1.02 ms in the float buffer, 0.74 ms in display
colours (medians of 3 and 4 runs, `PREVIEW_GPU=1`). The logo cube of the start page stays in the float buffer: its unshaded
material is in linear light and comes out darker in an 8-bit buffer (its mean difference from the painted cube went from 2.5 to 13).

The 3060 needs a second program that keeps it busy to hold its clock, and that program shows up in the times: slices of 0.25 ms in
single passes on Vulkan, in every pass on Direct3D 12, the empty ones too. Compare pass by pass, never the sums on Direct3D 12. The
3.43 may hold one such slice, in the sun map. The passes that 0106 takes away are 0.41 ms on the 3060, with that program and without.

The background picture is drawn opaque. 35 of the shipped pictures have a border of a few columns with an alpha of 217 to 254, and the
engine's clear colour (77) shone through there. The client blends the picture into a texture it never clears, so its border ends at
the picture's own colour after a few frames. Check: `tests/backdrop_border.tscn`.

## Cost in the game

Measured on 4.7.2 with its patches. `tools/perfgate/census.sh` on one release export of the game with the patched
template, run once with `CENSUS_ARGS="--render-thread safe"` and once with `separate`. Linux X11 on a virtual display (it caps the frame at about
20 ms by itself, so compare the parts, not the frame), RTX 3060, 1280x720, vsync off. Each number is ms per frame,
averaged over 1200 frames, safe → separate:

| case | frame | GPU | render CPU | process span | main thread on-CPU | all threads on-CPU |
|---|---|---|---|---|---|---|
| tria_walk | 23.68 → 20.61 | 7.24 → 5.80 | 0.94 → 0.92 | 1.54 → 1.65 | 23.38 → 2.42 | 27.95 → 25.44 |
| tria_spot | 22.45 → 19.94 | 6.71 → 5.54 | 0.95 → 0.84 | 1.25 → 1.34 | 22.28 → 1.90 | 23.88 → 22.75 |
| mobs42 | 22.78 → 20.98 | 7.51 → 6.79 | 0.55 → 0.50 | 0.81 → 0.82 | 22.65 → 1.55 | 22.88 → 22.39 |
| boss3 | 20.68 → 20.11 | 6.65 → 6.52 | 0.38 → 0.35 | 0.35 → 0.44 | 20.58 → 0.82 | 20.80 → 20.97 |
| bb10 (10 Black Bean) | 20.77 → 20.18 | 6.59 → 6.50 | 0.40 → 0.37 | 0.36 → 0.47 | 20.69 → 0.95 | 20.92 → 21.11 |
| br10 (10 Blue Rook) | 20.70 → 20.14 | 6.64 → 6.57 | 0.38 → 0.36 | 0.35 → 0.45 | 20.59 → 0.86 | 20.78 → 21.02 |

On `safe` the main thread spends the whole frame on a core: about half in the game and the culling, half in the
driver's present (kernel time). On `separate` the present moves to the render thread, and the main thread is busy for
only 0.8 to 2.4 ms a frame. The work is the same: the whole process uses about as much CPU on both. The process step
costs about 0.1 ms more on `separate`, and the GPU time is the same or lower. The logs on both have no glyph, finalize
or `self_list.h` errors. Run without `--render-thread`, the patched export picks `separate` (tria_spot: 20.14 frame,
2.01 main thread).

The game's check scenes (20 of them: HUD, effects, field fades and lights, triggers, glow) were also run on each
model, headless and on X11, on both data sets: 80 safe/separate pairs. On stock 4.7.2, half the pairs differ, because
every X11 run on `separate` aborts at quit (exit 134 or 139). On the patched build 79 pairs give the same result on both
models, with no glyph, finalize or `self_list.h` error and no crash. The one that differs was a single headless
`separate` run of `hud_move` that logged `InvalidCastException: Unable to cast object of type 'Godot.MultiMesh' to type
'Godot.Node'` from the `node_added` signal. That was bug 4: an `Image` disposed while the render thread still held it
for a texture update left two objects on one C# handle. With patch 0004, `hud_move` headless on `separate` passed 10
of 10 runs with no cast or disposed-object error.

A live run on the patched build without `--render-thread` (so `separate`): login, Tria, a dungeon lobby, a portal, a
warp back to Tria and quit, with no error and exit 0. The first such run logged 10969 render thread waits from material
copies (see `MaterialCopy` below); with that fixed, the same run logs none. The warp back to Tria was then
repeated on each model with the same cache state, once with the game's data dropped from the page cache (cold) and
once right after a run (warm):

| warp back to Tria | map change | longest frame after |
|---|---|---|
| `separate`, cold | 3028 ms | 1205 ms |
| `safe`, cold | 4026 ms | 3618 ms |
| `separate`, warm | 2469 ms | 1044 ms |
| `safe`, warm | 1911 ms | 1269 ms |

The longest frame is the same work on both models: the town's NPCs are built in one process step, reading the NPC
archive, with a garbage collection of 120 to 270 ms in it. The map change times vary between runs more than between
models (over the run's four moves, `separate` took 8.8 s cold and 6.8 s warm, `safe` 11.2 s and 9.1 s). The stall
recorder (`MS2_STALL`) puts the slowest frames on file reads with a cold page cache, JIT and the collection. Warm,
`separate` had fewer frames over 100 ms (47 against 67) and over 300 ms (15 against 26), and more of 50 to 100 ms, in
which the main thread waits for the render thread to finish a frame that has uploads in it; `safe` does that work on
the main thread itself.

## What the game does for `separate`

With a render thread, a rendering server call that returns a value (a MultiMesh row, a texture's pixels, a mesh's
arrays, a texture's GPU handle) waits for the render thread to finish the frame before. The game keeps such calls off
its per-frame paths:

- MultiMesh rows that the fade and sight tests read are kept on the C# side as they are written (`InstanceRows`). The
  cost is about 70 bytes per instance; about 2 MB on the largest town field.
- The glow and outline passes take the view texture's handle once when they attach, not from the render callback.
- Light and video textures are updated from a new image each time, never from one image changed in place.
- Flipbook frames are decoded from the archive, not read back from the GPU.
- A ShaderMaterial is copied with `MaterialCopy.Of`, never `Duplicate()`. `Resource.Duplicate` walks the material's
  property list and asks the server for each uniform's default: one wait each, 16 for a character material.
  A field of NPCs makes hundreds of such copies when it loads (the forms a body without a skeleton draws,
  fades, shadow casters), and on `separate` each waits for a busy render thread. `MaterialCopy` builds the list of a shader's
  uniform names once and keeps it, then copies the values the material has set (those are read from the material,
  not the server). The `material_copy` check scene builds the heavy boss models and compares both copies of all their
  materials: the same shader, render priority, next pass and every uniform value (68 materials, 3536 uniforms).
- A MultiMesh's box is worked out from the kept rows (`InstanceRows.Box`), not asked from the renderer. It takes the mesh's
  own box where one is set (a billboard's, a morph's), as the renderer does; `Mesh.GetAabb` leaves that out. A field's build asked
  ten times, up to 49 ms each while the renderer was busy with uploads.

Three engine patches take waits and a limit away for every caller:

- 0097: a shader is translated on the thread that makes it, so its uniform list is read there. The question used to queue
  behind the render thread's work, up to 527 ms for one shader on the main thread at a map load. A shader whose code was set
  again is still asked for through the queue.
- 0098: a new viewport's texture is made by the calling thread. Every new `SubViewport` waited for it, up to 110 ms.
- 0101: the renderer's table of instance values (fades, tints, pose rows) starts at 64 KB and doubles when it is full, and
  an instance takes as much of it as its materials declare. It was a fixed 4 MB on the graphics card and 5 MB beside it.
  It ends at 128 MB (half a million instances of sixteen values): one log line, and the instances past it have no values.

Patches 0117, 0121, 0122, 0123 and those after are about single slow frames and even ones, 0127 about a crash beside them:

- 0117: a viewport without display colours compiled the pipeline of each transparent surface again at its first draw. The pipelines
  compiled ahead now match its 8-bit target.
- 0121: `rendering/rendering_device/vsync/frame_submission` (or the environment variable `GODOT_FRAME_SUBMISSION`) chooses how a frame is
  handed to the graphics driver: 0, the default, as before, the drawing and the copy to the window in a submission each; 1, both in one
  command buffer; 2, two command buffers in one submission (Vulkan with one window). The game leaves it at 0.
  Measured (RTX 3060 on Linux, town, a modelled 144 Hz display, two sessions per value): the driver holds the submitting thread for
  about 1.5 ms every 330 frames with 0, every 1,000 with 1 and every 500 with 2. In 79 s without a frame limit that is 123, 43 and
  84 times, at a limit of 144 it is 36, 16 and 24 times. It rarely reaches the screen, because the card finishes the picture in time
  all the same: 8 of 157 of these frames were shown late with 0, 5 of 58 with 1, 20 of 109 with 2. At the limit the longest
  0.1 % of the frames did not get clearly shorter with either (standing and walking 9.5 and 11.0 ms with 0, 9.3 and 12.2 with 1, 10.0
  and 12.0 with 2), so the default stays 0.
  Corrected later: that hold is not in the game a player has. The driver (620.73) does this work once per 1024 places of a queue (one per
  submission, one per semaphore it waits on), and every present clears them; a modelled display that never presents lets them fill up.
  On a real screen it did not come once: 0 in 3,489 presents at a limit of 144 (13 would have been due) and 0 in 45,852 without a limit
  (179 due). To measure frame times without showing the picture, let the measuring layer present a tiny picture of its own every 32 frames
  or so: from 237 holds in 60,594 frames to 0 in 54,921. Averages and medians taken without it stand, the longest 1 % and 0.1 % contain the hold.
- 0122: the log file is written by a thread of its own, so a log line does not wait for the disk. An error is still in the file before its call
  returns, for the case that a crash follows.
- 0123: the smoothing of the frame time learns the rate of the frames again when the frame limit changes or the frames stay faster than the
  rate it knows (then at most once in 30 seconds). It used to stay off, and the unevenness of the clock reached the animations.
  Two readings of sixty frames must agree before its first guess: the frames right after a limit is lifted come at once and gave a rate
  far too high, which kept the smoothing off for most of a minute.
- 0125: a group of the thread pool gets at most as many tasks as it has elements. One element woke every thread of the pool.
- 0126: a physics step that is short does its contacts itself in place of waking the thread pool twice. The limit is a cost: a pair with
  nothing to test (all of the game's) counts 1, a pair of simple shapes 32, up to 256 together; a mesh or a soft body goes to the pool.
- 0127: a group without elements can be posted while the engine ends. It read a null pointer once the languages were gone.
- 0128: the smoothed frame times stay with the clock. The rate they are made from is a whole number and may be a few percent off: the rest
  grew into a step of twice the length every few seconds (59.94 Hz), or, with frames faster than the rate, into a game that ran up to
  5 % too fast for as long as that lasted (a screen with a variable refresh rate that settled at 138 FPS and then reached 144). The rest is
  now paid in small parts. The smoothing also learns a slower screen (after about 1,000 frames of one steady rate), knows the rate from
  before the last change at once (the limit for a window in the background), and leaves a first guess that two readings contradict.
- 0129: a group of the thread pool asked for with no tasks gets one. Its elements were never done, and who waited for them never woke up.
- 0130: tests only: a short physics step posts no task, a long one does, and both end in the same places to the last bit.
- 0131: tests only: the tests of the log file wait for the thread that writes it (0122).

Patch 0110 is about the graphics card: with `directional_shadow/box_filter` the sun's shadow is read with four gathers
instead of the 8 single reads of the soft medium filter, as the even ramp the client's own filter draws (`Field.FitSunBlur`).
Patch 0111 lets the game place the sun's map: `light_directional_set_shadow_fixed_box` holds it to a square of the world in
place of the sphere around the whole view, of which the ground on screen is 7 to 18 %. `Field.PlaceSunBox` gives it the
client's square (`SunShadowBox`: 4000 units, ahead of the camera's target), so that a 2048 map has the client's texel. The
follow, local, home, boss and look-center cameras have the square, as in the client. The fly-by, lock, action, free and photo
cameras keep the fit and its 4096 map, and so does the path tracer.
What lies outside the square has no sun shadow. The client's shadow stops at a line there, on ground well below the target or
beside a camera turned to a side; ours must not show one. So the field keeps where it has something a shadow falls on, as boxes in
a grid of 300 units (`SeenGround`, filled as the field builds and as cubes are placed in a home), and each time the view changes it works out what the picture shows
of them, across the light. The square moves as far as that asks, and where the seen ground is wider than 4000 units it takes twice
the side with a 4096 map (the engine rounds every size between up to a power of two, which would make the texel finer and the edges
narrower). The texel and the places of the texels stay the same, so neither can be seen. A view that needs more, with a wide zoom
or lens, has the map fitted to it. A smaller map comes back after two seconds in which it would have been enough (`SunSquare`). A
card in the processor or in a phone keeps the square of 4000 units, whose border fades out softly over up to 600 units where it
leaves something out: the larger map costs such a card about what the square saves. `tests/sun_cover.tscn` looks from the highest and
from other places of a field in 8 directions, with every zoom and lens the options allow, and counts the seen points outside: none. The engine
refuses the square without the box filter, for a light with a size and beside a second light with shadows. The patch also
gives a light's RID to `Light3D.get_base()`, which was empty.
`tests/sun_box_filter.tscn` holds the filter and the border against numbers worked out on paper (no game data),
`tests/sun_box_state.tscn` goes through the cameras, and `tests/sun_box_shots.tscn` counts the pixels without shadow and the edges
that swim as the square moves. `tests/sun_box_cost.tscn` measures the graphics card's time in each form. On an engine without the
two patches these four say "skipped".
The player chooses how fine the sun's shadows are (`ShadowOptions`, `[render] shadow_quality`). High is all of the above. Medium has the
same squares on a map of half the side, with a wider filter. Low has one square of 3000 units, on a map of 512, with a long soft border that
lies in the picture. So that no shadow comes or goes at once there, it has the square in every camera (one without a target has it round the
ground in the middle of the picture), places it by the target alone, keeps the target's own shadow 200 units clear of the border, and moves
it at 2500 units a second at most; only a cut to another view sets it at once. No shader is built for a change: only the map's side and the
filter's width differ. `tests/sun_level_cost.tscn` measures each in several views, and `tests/shadow_switch.tscn` changes them in play and
reads every frame after it.
At 1080p the whole view took this long on a small AMD graphics unit (RADV, 5 forms in turn, 4 rounds, medians): in Tria 23.9 ms
with the fitted map and its 8 reads, 23.7 with the box filter, 17.8 with the square, 13.0 without a sun shadow; in Ellinia
20.1, 20.0, 15.9 and 11.7. A camera that goes from the square to the 4096 map or back costs no longer frame than the frames before it.

Checks: `tests/render_waits.tscn` holds the render thread and asks each question; `tests/instance_block.tscn` draws 20,000
instances with a colour each. In play after a load the game makes no such wait (the measuring of check scenes and of the perf
gate does: a viewport's measured render times are asked from the renderer).

`RenderThreadWaitTests` (in `Ms2.Formats.Tests`) lists every such call in `game/` and fails on one that is neither a
viewport picture nor in its reviewed table. Its summary names the calls a text match cannot see (bounding box and buffer
getters); a new per-frame use of one of those needs the same review by hand.
