# What our Godot changes

The game runs on Godot 4.8-stable with changes of our own. They are commits on a fork of Godot,
[riyukuro/godot-ms2](https://github.com/riyukuro/godot-ms2), branch `ms2-4.8`, one commit per change on top of Godot's release. Each
commit's text says what it does and why. [engine/source.txt](../engine/source.txt) names the commit the next engine is built from,
[engine/release.txt](../engine/release.txt) the released engine the game is exported with. How to build it:
[render-thread.md](render-thread.md#the-engine-build).

Up to the engine release `engine-4.8-stable-ms16` the same changes were patch files in `engine/patches` of this repository, with a
number each. Code and documents still name them so ("engine patch 0051"); this table says which commit that is. A gap in the numbers
is a patch that was dropped or never released. Changes made after it have no number: name them by their text. Fixes taken over from
Godot's own later work keep their authors and are marked so.

| Patch | Commit | Change |
|---|---|---|
| 0001 | [91cf374872](https://github.com/riyukuro/godot-ms2/commit/91cf374872) | Text servers: upload a glyph atlas page from an Image of its own |
| 0002 | [64c63dca8f](https://github.com/riyukuro/godot-ms2/commit/64c63dca8f) | Fix RenderingDevice thread ownership during shutdown |
| 0003 | [5e20ba563b](https://github.com/riyukuro/godot-ms2/commit/5e20ba563b) | RD materials: unlink a freed material from the update list under its mutex |
| 0004 | [537cf42fda](https://github.com/riyukuro/godot-ms2/commit/537cf42fda) | C#: release a disposed RefCounted's handle before dropping its reference |
| 0005 | [844d986ab1](https://github.com/riyukuro/godot-ms2/commit/844d986ab1) | OS: report the render_thread_fixes feature tag |
| 0006 | [b3306f547c](https://github.com/riyukuro/godot-ms2/commit/b3306f547c) | RID_Alloc: skip uninitialized slots in owned lists and reject bit-31 RIDs |
| 0007 | [acff71bfe8](https://github.com/riyukuro/godot-ms2/commit/acff71bfe8) | Third-party and core: FAST blue noise, SPIR-V HitObjectEXT reflection, glslang and re-spirv fixes, lock-free RID owns, native backtrace |
| 0008 | [e4c1a5ea0a](https://github.com/riyukuro/godot-ms2/commit/e4c1a5ea0a) | RenderingDevice: ray tracing additions from the NVIDIA-RTX path tracer |
| 0009 | [19691289ab](https://github.com/riyukuro/godot-ms2/commit/19691289ab) | Shader compiler: ray tracing shader variants for spatial materials |
| 0010 | [ce5780e57f](https://github.com/riyukuro/godot-ms2/commit/ce5780e57f) | Forward+: NVIDIA-RTX path tracer |
| 0011 | [3e8b5054aa](https://github.com/riyukuro/godot-ms2/commit/3e8b5054aa) | Path tracer settings: Environment, Viewport, nodes, project settings and RTProceduralInstance3D |
| 0012 | [e3823dd1f3](https://github.com/riyukuro/godot-ms2/commit/e3823dd1f3) | Path tracer: unshaded and fog flags from the RT shader code, linear source_color defaults |
| 0013 | [d4f74a3589](https://github.com/riyukuro/godot-ms2/commit/d4f74a3589) | Path tracer: primary rays end at the camera far plane, shader dumps under the user dir |
| 0014 | [c13a2a4acf](https://github.com/riyukuro/godot-ms2/commit/c13a2a4acf) | Path tracer: CUSTOM0 vertex attribute in RT hit shaders |
| 0015 | [b8fa36f587](https://github.com/riyukuro/godot-ms2/commit/b8fa36f587) | Fix the path tracer build on 4.8-rc2: ray query setup once, enum binding order, multiview argument |
| 0016 | [04b23169de](https://github.com/riyukuro/godot-ms2/commit/04b23169de) | Path tracer off keeps the raster path: depth reconstruct made on first use, decal blend order as before |
| 0017 | [227cadd8b2](https://github.com/riyukuro/godot-ms2/commit/227cadd8b2) | Path tracer: no empty frames while hit groups compile |
| 0018 | [4264669c97](https://github.com/riyukuro/godot-ms2/commit/4264669c97) | Path tracer: raster when the driver cannot build a ray tracing pipeline |
| 0019 | [67059b6205](https://github.com/riyukuro/godot-ms2/commit/67059b6205) | Path tracer: ray tracing buffer flags and fog noise only when used |
| 0020 | [dd1ecc996a](https://github.com/riyukuro/godot-ms2/commit/dd1ecc996a) | Vulkan: descriptor indexing features without the Vulkan 1.2 struct |
| 0021 | [8d4369a9c3](https://github.com/riyukuro/godot-ms2/commit/8d4369a9c3) | Path tracer: raster frames age motion vectors as stock |
| 0022 | [d96b3c98c4](https://github.com/riyukuro/godot-ms2/commit/d96b3c98c4) | Path tracer: fallback frames skip depth reconstruct, bundle failures end tracing |
| 0023 | [3488d4f4e2](https://github.com/riyukuro/godot-ms2/commit/3488d4f4e2) | Core: fix the TSAN annotations in the lock-free RID_Alloc::owns() |
| 0024 | [358d3b3594](https://github.com/riyukuro/godot-ms2/commit/358d3b3594) | Forward+: create the OIT resolve shader on first use |
| 0025 | [6043427cbc](https://github.com/riyukuro/godot-ms2/commit/6043427cbc) | BaseMaterial3D: path tracer material state only when it is used |
| 0026 | [a9ac407cdb](https://github.com/riyukuro/godot-ms2/commit/a9ac407cdb) | Shaders: ray tracing preprocess only when path tracing is enabled |
| 0027 | [a3c07afae4](https://github.com/riyukuro/godot-ms2/commit/a3c07afae4) | Forward+: motion vector store only with MetalFX temporal, as stock |
| 0028 | [57a2ea76bc](https://github.com/riyukuro/godot-ms2/commit/57a2ea76bc) | Forward+: free path tracer memory when meshes, materials or tracing go away |
| 0029 | [e51b72d471](https://github.com/riyukuro/godot-ms2/commit/e51b72d471) | Viewport: render info that says whether the last frame was path traced |
| 0030 | [c168bc3dcb](https://github.com/riyukuro/godot-ms2/commit/c168bc3dcb) | Forward+: sampler2DArray and sampler3D uniforms in path traced materials |
| 0031 | [477d2b2064](https://github.com/riyukuro/godot-ms2/commit/477d2b2064) | Forward+: textureQueryLod in path traced materials from a ray cone |
| 0032 | [c7dd5f3283](https://github.com/riyukuro/godot-ms2/commit/c7dd5f3283) | Forward+: path tracer world unit scale |
| 0033 | [464733bed5](https://github.com/riyukuro/godot-ms2/commit/464733bed5) | Forward+: path tracer picks lights by their brightness at the hit |
| 0034 | [c0173f4b73](https://github.com/riyukuro/godot-ms2/commit/c0173f4b73) | Forward+: path tracer light falloff flat inside a sphere light |
| 0035 | [236b80d701](https://github.com/riyukuro/godot-ms2/commit/236b80d701) | Forward+: path tracer optional denoiser plugin |
| 0036 | [9bd2a7700a](https://github.com/riyukuro/godot-ms2/commit/9bd2a7700a) | RotatedFileLogger: add optional local millisecond timestamp prefix |
| 0037 | [9700858f7c](https://github.com/riyukuro/godot-ms2/commit/9700858f7c) | Forward+: optional 8-bit transparent pass (saturate each blend) |
| 0038 | [c441806e87](https://github.com/riyukuro/godot-ms2/commit/c441806e87) | Forward+: per-viewport switch for the 8-bit transparent pass |
| 0039 | [f75f9b89c6](https://github.com/riyukuro/godot-ms2/commit/f75f9b89c6) | AudioStreamPlayer3D: optional headphone spatial cues (spherical head) |
| 0040 | [1adfb36692](https://github.com/riyukuro/godot-ms2/commit/1adfb36692) | ShaderRD: do not read a version's mutex from its freed slot |
| 0041 | [2f49242e40](https://github.com/riyukuro/godot-ms2/commit/2f49242e40) | Path tracing: reorder shader executions only where the driver can |
| 0042 | [502661de76](https://github.com/riyukuro/godot-ms2/commit/502661de76) | Path tracing: a freed bindless texture slot is handed out once |
| 0043 | [6d7002eb31](https://github.com/riyukuro/godot-ms2/commit/6d7002eb31) | Path tracing: recover from a hit group or pipeline that failed to build |
| 0044 | [549e1077ea](https://github.com/riyukuro/godot-ms2/commit/549e1077ea) | Path tracing: rasterize a frame whose acceleration structures failed to build |
| 0045 | [813479dd59](https://github.com/riyukuro/godot-ms2/commit/813479dd59) | Saturate each blend on the rasterized frames of a path traced view |
| 0046 | [c763981e26](https://github.com/riyukuro/godot-ms2/commit/c763981e26) | RenderingDevice: draw to the screen with the size of the swap chain |
| 0047 | [6ea298b6d0](https://github.com/riyukuro/godot-ms2/commit/6ea298b6d0) | Vulkan: parse a shader stage when a pipeline needs it |
| 0048 | [4bf14384de](https://github.com/riyukuro/godot-ms2/commit/4bf14384de) | Mono on Android: the thread that starts .NET is not left in managed state |
| 0049 | [5285bf61f7](https://github.com/riyukuro/godot-ms2/commit/5285bf61f7) | WorkerThreadPool: do not hang at quit with low priority tasks queued |
| 0050 | [1268aacf1c](https://github.com/riyukuro/godot-ms2/commit/1268aacf1c) | Renderer: a sort key that is not finite no longer breaks the sorts |
| 0051 | [6ac9042009](https://github.com/riyukuro/godot-ms2/commit/6ac9042009) | Release templates write a record of a crash |
| 0052 | [9b4b3a6358](https://github.com/riyukuro/godot-ms2/commit/9b4b3a6358) | Renderer: name a draw whose position is not finite |
| 0053 | [b9bde2d298](https://github.com/riyukuro/godot-ms2/commit/b9bde2d298) | Android: the thread that runs the game has 8 MB of stack |
| 0054 | [9b5b9967c0](https://github.com/riyukuro/godot-ms2/commit/9b5b9967c0) | Android: the keyboard opens with the caret behind the text |
| 0055 | [be6e94b675](https://github.com/riyukuro/godot-ms2/commit/be6e94b675) | Android: Enter leaves the focus with the keyboard's field |
| 0056 | [6c7b6a4a26](https://github.com/riyukuro/godot-ms2/commit/6c7b6a4a26) | Android: a crash in native code leaves its stack |
| 0057 | [62052e70d7](https://github.com/riyukuro/godot-ms2/commit/62052e70d7) | AudioServer: free replaced bus details only between two mixes |
| 0058 | [0759ee8f0a](https://github.com/riyukuro/godot-ms2/commit/0759ee8f0a) | Module ms2_pose: character poses from keyframe files, evaluated each frame |
| 0059 | [8d47b06db9](https://github.com/riyukuro/godot-ms2/commit/8d47b06db9) | Module ms2_nif: meshes straight from nif files |
| 0060 | [fdb2915bcc](https://github.com/riyukuro/godot-ms2/commit/fdb2915bcc) | Renderer: meshes that ask for it lie in shared buffers |
| 0061 | [6109c94ab8](https://github.com/riyukuro/godot-ms2/commit/6109c94ab8) | Forward+: material table, and one indirect call for neighbouring draws |
| 0064 | [dff678e90e](https://github.com/riyukuro/godot-ms2/commit/dff678e90e) | Forward+: no transparent pipelines for a target that nothing draws into |
| 0065 | [fb1e7cd0b1](https://github.com/riyukuro/godot-ms2/commit/fb1e7cd0b1) | RenderingDevice: a material writes only the values that changed |
| 0080 | [6b88f72250](https://github.com/riyukuro/godot-ms2/commit/6b88f72250) | Renderer: shaders compiled ahead do not hold the frame |
| 0081 | [24a78d65e2](https://github.com/riyukuro/godot-ms2/commit/24a78d65e2) | C#: a native object's end asks whether its handle is still held |
| 0082 | [fa7e15292f](https://github.com/riyukuro/godot-ms2/commit/fa7e15292f) | Module ms2_pose: a body with its own list of bones and binds |
| 0083 | [345a89aab1](https://github.com/riyukuro/godot-ms2/commit/345a89aab1) | Skeleton3D: no bone simulator without physical bones |
| 0084 | [8e825f7460](https://github.com/riyukuro/godot-ms2/commit/8e825f7460) | CommandQueueMT: tell the pump once, not for every command |
| 0085 | [c15f947d0d](https://github.com/riyukuro/godot-ms2/commit/c15f947d0d) | Module ms2_pose: a part no clip moves stays where the clip before left it |
| 0086 | [870c8253dc](https://github.com/riyukuro/godot-ms2/commit/870c8253dc) | Module ms2_pose: one bone read alone samples only the bones above it |
| 0087 | [a2072a7c9d](https://github.com/riyukuro/godot-ms2/commit/a2072a7c9d) | X11: ask for a window's state when it changed, not every frame |
| 0088 | [3064e943c9](https://github.com/riyukuro/godot-ms2/commit/3064e943c9) | Renderer: a bit for shaders still compiled; WorkerThreadPool: a pump task keeps its mark |
| 0089 | [d0d1fe4615](https://github.com/riyukuro/godot-ms2/commit/d0d1fe4615) | WorkerThreadPool: native tasks can be posted after the languages are gone |
| 0090 | [67d9dc38cc](https://github.com/riyukuro/godot-ms2/commit/67d9dc38cc) | Animation: a track can take its keys from outside |
| 0091 | [5d4b136840](https://github.com/riyukuro/godot-ms2/commit/5d4b136840) | ms2_pose: keyframe files play in an AnimationPlayer |
| 0092 | [5a8813ed69](https://github.com/riyukuro/godot-ms2/commit/5a8813ed69) | ms2_nif: meshes with a morph |
| 0093 | [5ab22ea7ad](https://github.com/riyukuro/godot-ms2/commit/5ab22ea7ad) | ms2_pose: a model's own controllers from the file |
| 0094 | [fadb22197a](https://github.com/riyukuro/godot-ms2/commit/fadb22197a) | Renderer: transparent draws can be sorted by a sphere of their own |
| 0095 | [75ed29b46f](https://github.com/riyukuro/godot-ms2/commit/75ed29b46f) | ms2_pose: sort spheres for the bodies it draws and the rest |
| 0096 | [b4e4bcbff5](https://github.com/riyukuro/godot-ms2/commit/b4e4bcbff5) | C#: one managed object per native object, whichever threads ask |
| 0097 | [5dbf52f673](https://github.com/riyukuro/godot-ms2/commit/5dbf52f673) | Shader: its uniform list is read without a wait on the renderer |
| 0098 | [f5f4d35a3f](https://github.com/riyukuro/godot-ms2/commit/f5f4d35a3f) | Viewport: a new one makes its placeholder texture itself |
| 0099 | [0be9e9a2a8](https://github.com/riyukuro/godot-ms2/commit/0be9e9a2a8) | Canvas shader: the region of a texture reaches the pixels in full |
| 0100 | [50d91a8232](https://github.com/riyukuro/godot-ms2/commit/50d91a8232) | Godot Physics: MS2CapsuleSweep, the exact sweep of a body's upright capsule |
| 0101 | [b7767b6e4c](https://github.com/riyukuro/godot-ms2/commit/b7767b6e4c) | Renderer: the table of per-instance shader values grows with its use |
| 0102 | [66700fa8ab](https://github.com/riyukuro/godot-ms2/commit/66700fa8ab) | AnimationPlayer, ms2_pose: the text keys of the clips are found by the engine |
| 0103 | [92d4cb56bd](https://github.com/riyukuro/godot-ms2/commit/92d4cb56bd) | ms2_pose: a paused event track holds what fades out as well |
| 0104 | [59bbb454c1](https://github.com/riyukuro/godot-ms2/commit/59bbb454c1) | ms2_pose: an animation put in another's place goes on with its event keys |
| 0105 | [41db9a886a](https://github.com/riyukuro/godot-ms2/commit/41db9a886a) | ms2_pose: a clip played on after a pause goes on with its event keys, one replaced before its first step gives them |
| 0106 | [bc5f3567e6](https://github.com/riyukuro/godot-ms2/commit/bc5f3567e6) | Renderer: a viewport can draw its scene in the colours of the screen |
| 0110 | [43d90434f8](https://github.com/riyukuro/godot-ms2/commit/43d90434f8) | Directional shadows: a box filter with four gathers |
| 0111 | [d92acb548f](https://github.com/riyukuro/godot-ms2/commit/d92acb548f) | Directional shadows: a fixed box in place of the fit around the view |
| 0112 | [238e47f010](https://github.com/riyukuro/godot-ms2/commit/238e47f010) | Vulkan: no second copy of the pipeline cache |
| 0113 | [01276c52f3](https://github.com/riyukuro/godot-ms2/commit/01276c52f3) | Android: .NET assemblies are mapped from the APK |
| 0114 | [c17604242f](https://github.com/riyukuro/godot-ms2/commit/c17604242f) | Android: Mono's free large-object pages go back to the system |
| 0115 | [fed8b9d533](https://github.com/riyukuro/godot-ms2/commit/fed8b9d533) | Shaders: the bytes of a compiled variant go once it is loaded |
| 0116 | [0421e3af8e](https://github.com/riyukuro/godot-ms2/commit/0421e3af8e) | Shaders: the source text is kept once, as UTF-8 |
| 0117 | [2a18af2dcf](https://github.com/riyukuro/godot-ms2/commit/2a18af2dcf) | Forward+: pipelines compiled ahead match the 8-bit transparent target |
| 0118 | [38d63ecb9a](https://github.com/riyukuro/godot-ms2/commit/38d63ecb9a) | Windows: exclusive full screen with Vulkan |
| 0119 | [e51f129e82](https://github.com/riyukuro/godot-ms2/commit/e51f129e82) | Windows: a window without the exclusive full screen says so to the driver |
| 0120 | [a9d73c1d3c](https://github.com/riyukuro/godot-ms2/commit/a9d73c1d3c) | .NET on Linux: the Satori collector does not ask for huge pages |
| 0121 | [2788c9762a](https://github.com/riyukuro/godot-ms2/commit/2788c9762a) | Rendering: a setting for how a frame is submitted |
| 0122 | [9513d4a828](https://github.com/riyukuro/godot-ms2/commit/9513d4a828) | Log file: lines are written by their own thread |
| 0123 | [c75c622cb1](https://github.com/riyukuro/godot-ms2/commit/c75c622cb1) | Delta smoothing: learn the frame rate again when it changes |
| 0125 | [86e8ff71ce](https://github.com/riyukuro/godot-ms2/commit/86e8ff71ce) | WorkerThreadPool: no more tasks for a group than it has elements |
| 0126 | [5d7123b193](https://github.com/riyukuro/godot-ms2/commit/5d7123b193) | Godot Physics 3D: a short step does its contacts itself |
| 0127 | [090b03761b](https://github.com/riyukuro/godot-ms2/commit/090b03761b) | WorkerThreadPool: an empty group can be posted after the languages have ended |
| 0128 | [f10daac9fd](https://github.com/riyukuro/godot-ms2/commit/f10daac9fd) | Delta smoothing: stay with the clock, learn slower screens too |
| 0129 | [635b93b651](https://github.com/riyukuro/godot-ms2/commit/635b93b651) | WorkerThreadPool: a group asked for with no tasks still does its elements |
| 0130 | [90b4b23309](https://github.com/riyukuro/godot-ms2/commit/90b4b23309) | Godot Physics 3D: test which steps use the thread pool |
| 0131 | [45799f4ec9](https://github.com/riyukuro/godot-ms2/commit/45799f4ec9) | Log file: the tests wait for the writer's thread |
| | [17d1d0658f](https://github.com/riyukuro/godot-ms2/commit/17d1d0658f) | Revert "Fix RenderingDevice thread ownership during shutdown" |
| | [016546768d](https://github.com/riyukuro/godot-ms2/commit/016546768d) | Take RenderingDevice ownership back after the render thread exits (from Godot, by Trevor Davenport) |
| | [9351fe759f](https://github.com/riyukuro/godot-ms2/commit/9351fe759f) | Queue RenderingServer tick() and pre_draw() to the render thread (from Godot, by Ryan McClelland) |
| | [62a87215b6](https://github.com/riyukuro/godot-ms2/commit/62a87215b6) | Avoid calling `particles_is_inactive` in GPUParticles3D to avoid RenderingServer stalls (from Godot, by clayjohn) |
| | [4f5cf17c71](https://github.com/riyukuro/godot-ms2/commit/4f5cf17c71) | Resize Vulkan pipeline cache array to the actual reported size (from Godot, by Skyth) |
| | [672ca30259](https://github.com/riyukuro/godot-ms2/commit/672ca30259) | Fix some Vulkan allocation issues (from Godot, by Skyth) |
| | [2a7420009a](https://github.com/riyukuro/godot-ms2/commit/2a7420009a) | Fix Vulkan validation error when creating 3D textures (from Godot, by Skyth) |
| | [0540ea05ad](https://github.com/riyukuro/godot-ms2/commit/0540ea05ad) | Optimize `HashMap` `KeyValue` allocation, avoiding copying key/value twice (from Godot, by Lukas Tenbrink) |
| | [492da8951b](https://github.com/riyukuro/godot-ms2/commit/492da8951b) | optimize multimesh fragment instance index (from Godot, by Ansraer) |
| | [09000aa075](https://github.com/riyukuro/godot-ms2/commit/09000aa075) | Fix out-of-bounds read in the vertex shader for octmap (from Godot, by Arseny Kapoulkine) |
| | [c3d744b3c2](https://github.com/riyukuro/godot-ms2/commit/c3d744b3c2) | Unlink a Dependency from its trackers in release builds too (from Godot, by Claire Blackshaw) |
| | [ebcb140615](https://github.com/riyukuro/godot-ms2/commit/ebcb140615) | Release completed WorkerThreadPool task callables before script languages finish (from Godot, by Ryan McClelland) |
| | [6d379b8c00](https://github.com/riyukuro/godot-ms2/commit/6d379b8c00) | Audio: Fix stream playbacks leaking at exit (from Godot, by Decrypt) |
| | [14ca33f395](https://github.com/riyukuro/godot-ms2/commit/14ca33f395) | Fix out-of-bounds read in AudioStreamWAV with invalid loop points (from Godot, by Rémi Verschelde) |
| | [bf7753eb31](https://github.com/riyukuro/godot-ms2/commit/bf7753eb31) | Fix Android input event pool leak that stops all input after about 600 mouse clicks (from Godot, by Vishnu Srivatsava) |
| | [8b8d3d2b43](https://github.com/riyukuro/godot-ms2/commit/8b8d3d2b43) | Avoid excessive copies of re-SPIRV data during shader creation (from Godot, by Arseny Kapoulkine) |
| | [b027989f65](https://github.com/riyukuro/godot-ms2/commit/b027989f65) | Forward+: the scene data is read from its uniform buffer, not passed by value |
| | [28045bef90](https://github.com/riyukuro/godot-ms2/commit/28045bef90) | Forward+: no ubershaders on the drivers whose compiler cannot take them |
| | [fc58cc12ce](https://github.com/riyukuro/godot-ms2/commit/fc58cc12ce) | Forward+: a pipeline the driver refuses is named in the log |
| | [e4f876cf2e](https://github.com/riyukuro/godot-ms2/commit/e4f876cf2e) | Android: the system bars stay hidden in immersive mode |
| | [9ed49dc47c](https://github.com/riyukuro/godot-ms2/commit/9ed49dc47c) | Mobile: a pipeline the driver refuses is named in the log and tried once without optimization |
| | [15193b7b56](https://github.com/riyukuro/godot-ms2/commit/15193b7b56) | Android: code compiled ahead of time for the .NET assemblies is found |
| | [84a39de218](https://github.com/riyukuro/godot-ms2/commit/84a39de218) | Android export: added libraries are compressed when the template's are |
| | [677731264d](https://github.com/riyukuro/godot-ms2/commit/677731264d) | Android 11: the status bar is also hidden by the window flag, and again each time it appears |
| | [1d8d6828c4](https://github.com/riyukuro/godot-ms2/commit/1d8d6828c4) | Pipeline cache: written beside the file and put in its place |
| | [75a1ff5559](https://github.com/riyukuro/godot-ms2/commit/75a1ff5559) | Refused pipelines: a specialized one is named on Adreno 660 too |
| | [704ff9f608](https://github.com/riyukuro/godot-ms2/commit/704ff9f608) | Pipeline cache: each process writes its own file beside the cache |
| | [23fa67092a](https://github.com/riyukuro/godot-ms2/commit/23fa67092a) | Android: the system bars are not hidden again when the keyboard has just opened |
| | [ef4314a024](https://github.com/riyukuro/godot-ms2/commit/ef4314a024) | Forward+ and Mobile: one render data object for all views and frames |
| | [d1e0a8fe75](https://github.com/riyukuro/godot-ms2/commit/d1e0a8fe75) | Android, .NET: a start that dies is followed by one without the compiled code |
| | [5263925bb7](https://github.com/riyukuro/godot-ms2/commit/5263925bb7) | Android, .NET: a start that does not count does not use up one without the compiled code |
| | [67c380339c](https://github.com/riyukuro/godot-ms2/commit/67c380339c) | Android, .NET: a game can ask how many starts failed before this one |
| | [2998af0762](https://github.com/riyukuro/godot-ms2/commit/2998af0762) | Android, .NET: a start that comes back from the background can still count as up |
| | [e56291f36a](https://github.com/riyukuro/godot-ms2/commit/e56291f36a) | Render data: the compiler checks the initial values, not a unit case |
| | [50ba866dbe](https://github.com/riyukuro/godot-ms2/commit/50ba866dbe) | RenderingDevice: a texture waits for every transfer worker its layers went to |
| | [71223ff13e](https://github.com/riyukuro/godot-ms2/commit/71223ff13e) | RenderingDevice: a transfer worker hands its layout barriers over before its operations count as done |
| | [b55b0ef3a6](https://github.com/riyukuro/godot-ms2/commit/b55b0ef3a6) | RenderingDevice: read the transfer worker index of a buffer or texture once |
| | [4baa52dd4b](https://github.com/riyukuro/godot-ms2/commit/4baa52dd4b) | RenderingDevice: give the transfer worker back when its staging buffer can't be mapped |
| | [de42f0a8fd](https://github.com/riyukuro/godot-ms2/commit/de42f0a8fd) | RenderingDevice: stop a transfer whose staging buffer can't be created |
| | [b4efcb2f71](https://github.com/riyukuro/godot-ms2/commit/b4efcb2f71) | Sounds: a stream that plays MPEG layer I and II frames from their own bytes |
| | [fd4c5aa52e](https://github.com/riyukuro/godot-ms2/commit/fd4c5aa52e) | MPEG frame sounds: no class in an engine without layers I and II |
| | [1fb0c3f773](https://github.com/riyukuro/godot-ms2/commit/1fb0c3f773) | Fix oversized staging allocation for compressed textures (from Godot, by Ryan McClelland) |
| | [5faa614b3b](https://github.com/riyukuro/godot-ms2/commit/5faa614b3b) | Visibility notifiers: ids may be handed out on any thread |
| | [f64c7a0281](https://github.com/riyukuro/godot-ms2/commit/f64c7a0281) | Visibility notifiers: the same thread-safe ids in the OpenGL renderer |
| | [9a128c3034](https://github.com/riyukuro/godot-ms2/commit/9a128c3034) | RenderingDeviceGraph: a buffer written in two frames in a row gets its barrier |
| | [4a27478f8e](https://github.com/riyukuro/godot-ms2/commit/4a27478f8e) | Occluders: ids may be handed out on any thread |
| | [36dd9234e0](https://github.com/riyukuro/godot-ms2/commit/36dd9234e0) | RenderingDeviceGraph: a texture written in two frames in a row gets its barrier |
| | [9d3a91556c](https://github.com/riyukuro/godot-ms2/commit/9d3a91556c) | Android: the render thread replaces the screen when the surface changes |
