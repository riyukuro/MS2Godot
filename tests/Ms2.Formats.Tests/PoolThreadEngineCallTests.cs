using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Every place in game/ that runs code on another thread (Task.Run, ContinueWith, a Thread, the thread pool, Parallel,
/// WorkerThreadPool, ConfigureAwait(false), a timer) is in the reviewed table below. Its body makes no direct engine call
/// (GD, ProjectSettings, OS, the servers, a deferred call, a new engine object), or the table names the gate it runs under.
/// An engine call made on a worker after the quit reached the engine's teardown and crashed the exit (SIGSEGV, exit 139):
/// Godot frees the script languages, the servers and the message queue in Main::cleanup, after the tree has left
/// (godot_linuxbsd.cpp:122-126, scene_tree.cpp:861-863, main.cpp:5259-5382, Godot 4.7.2). A new place fails here until it
/// is reviewed and added; the calls a body makes through other methods are what the review checks (the reasons below).
/// </summary>
public class PoolThreadEngineCallTests
{
    /// <summary>A reviewed place: the file under game/, a text its statement holds, and why it is safe.</summary>
    sealed record Site(string File, string Key, string Gate, string Why);

    static readonly Site[] Reviewed =
    {
        new("tests/BeforeAfter.cs", "Dispatcher.SynchronizationContext.Post(_ => Attach(), null)", null,
            "the measuring tool's start (only with MS2_BA set): the timer puts Attach on the main thread's managed queue " +
            "(a BlockingCollection, no engine), which the engine empties once a frame and no more after the quit; Attach stops the timer"),
        new("tests/BusEar.cs", "new Thread(Listen)", null,
            "a check's ear on an audio bus, also in a frame that takes long: it only reads the bus's level (the audio server's own, written by " +
            "the mixer's thread); the check disposes it before it quits, which waits for the thread"),
        new("audio/FieldAudio.cs", "SafeDecode.Try(clip, () => MpegStream.Open(clip.Mp3), out var failure)", "sink.Gate",
            "DecodeSegmentInto, every music segment made ready (the cue's, the next one's, an outgoing voice's): the bank payload " +
            "read (SoundClip.Mp3, Fsb5.ReadPayload, a file read), MpegStream, MpegFrameRun, " +
            "SafeDecode and ToBytes are Ms2.Audio (no engine); the warnings and the stream builds run under sink.Gate while " +
            "sink.Closed is unset (closed on uncarried _ExitTree, DropCarriedMusic, and MusicCarrier._ExitTree); the segment goes to the main thread"),
        new("audio/FieldAudio.cs", "if (!System.Threading.Volatile.Read(ref poolClosed)) result = work();", null,
            "OnPool, PredecodeHitSounds' attack materials read ahead (SkillDamageTable.AttackMaterials, Ms2.Ui, its load under " +
            "the table's lock), and TakeChannels' stereo sound measured at its first 3D play (the payload read, MpegStream and its decode, " +
            "Ms2.Audio, the result published on the bank's sound), no engine; skipped once _ExitTree sets poolClosed; the warning goes through EngineCalls and the " +
            "result goes to the main thread (its queue, drained in _Process)"),
        new("audio/FieldAudio.cs", "MusicLongPause.Measure(ready ?? lib.ResolveSegment(seg))", null,
            "MeasurePause, whether one music segment is a long pause: the bank payload read (SoundClip.Mp3, a file read), " +
            "MpegStream, MpegStreamCursor and MpegDecoder are Ms2.Audio (no engine); the warning goes through EngineCalls, the " +
            "answer goes into the music state's concurrent map"),
        new("audio/FieldAudio.cs", "Task.Run(PredecodeWork)", null,
            "PredecodeEvents' one reader of the sounds read ahead (PredecodeWork, PredecodeList, PredecodeOne; it stops once " +
            "_ExitTree sets poolClosed): the lists it runs (the effect files' EffectTable.SoundEvents, the file read and parse " +
            "under the table's lock, Ms2.Formats; PredecodeFootsteps' grounds, a snapshot of the field's entities, their " +
            "MapAttribute read from dictionaries built at load, GroundEffectTable.SoundsOfGrounds under its lock, Ms2.Audio; " +
            "PredecodeDropSounds' item table, ItemDropTable, Ms2.Formats, its list kept under dropSoundGate), the event lookup " +
            "(SoundLibrary.ResolveEventClips, the bank file opened by Fsb5 the first time, its caches under the library's gate), " +
            "the bank read, MpegDecoder, MpegStream and a stereo sound's channels (BankStream.Measure: published on the bank's sound), the fade-in bytes (EventFadeIn) and the channel correlation (Player3DOutput.Channels) are " +
            "Ms2.Formats and Ms2.Audio (no engine); its own state is its thread's only, the clips played first are a concurrent " +
            "map; the warnings go through EngineCalls, and the stream is built on the main thread (its own queue, drained in " +
            "_Process)"),
        new("audio/UiAudio.cs", "if (ui.asked == ask) ui.Bind(bank, tables.Sounds, tables.Cooltimes, PageKeys)", null,
            "ReadAhead, the sound bank and the two tables for the screens before the first field: SoundLibrary.Shared (Ms2.Audio, under " +
            "its lock) and the tables' parse from the pack set the main thread chose (Ms2.Formats, Ms2.Ui), no engine; the warnings go through EngineCalls, and " +
            "the bank is bound on the main thread (the queue drained in _Process), unless another was asked for since"),
        new("audio/UiAudio.cs", "if (library == bank) PredecodeHud(keys)", null,
            "ReadThenPredecode, the events of the UI's own sounds: SoundLibrary.FindEvent (the bank file opened by Fsb5 the first time, " +
            "its caches under the library's gate) is Ms2.Audio, no engine; the warning goes through EngineCalls, and the waves are asked " +
            "for on the main thread (the queue drained in _Process), unless the bank changed since"),
        new("audio/UiAudio.cs", "KeepPredecoded(batch, clip, key, baked)", null,
            "PredecodeHud, the HUD's own short system sounds read ahead: SafeDecode (MpegDecoder) and the fade-in bytes " +
            "(EventFadeIn) are Ms2.Audio (no engine); the batch's generation (PredecodeBatches, Ms2.Audio) is read with Volatile; " +
            "the warning goes through EngineCalls, and the stream is built on the main thread (KeepPredecoded, its own queue " +
            "drained in _Process)"),
        new("audio/UiAudio.cs", "LandDecoding(clip, (key, keep), d, frames, baked)", null,
            "WithWave, one UI wave for the plays that wait for it: a kept one by Bake as PredecodeHud's (SafeDecode and EventFadeIn), " +
            "another's frames read from its bank (SoundClip.Mp3 under the clip's lock, MpegStream.Open), all Ms2.Audio, no engine; " +
            "the warning through EngineCalls, and the stream is built and the play started on the main thread (LandDecoding, " +
            "the same queue drained in _Process)"),
        new("audio/AmbientSounds.cs", "SafeDecode.Try(clip, () => EventLoopPcm.Open(clip.Mp3, key.Item2), out var failure)", null,
            "MpegFrameRun into a kept buffer, or a long loop's frame offsets (MpegStream), the channel correlation and power share and the fade-in (EventLoopPcm, Ms2.Audio: no engine); the warning goes through EngineCalls"),
        new("audio/AmbientSounds.cs", "fa?.PredecodeEvent(id)", null,
            "an ambient event that does not loop, its waves decoded ahead: the event lookup and the decode are the drop sounds' " +
            "(SoundLibrary.ResolveEventClips under the library's gate, FieldAudio.PredecodeOne: no engine, the stream built on the " +
            "main thread); the warning goes through EngineCalls, and the ready mark is set on the main thread (started, drained in " +
            "_Process)"),
        new("audio/AmbientSounds.cs", "started.Enqueue(() => Start(sound, key, pcm))", null,
            "bytes only (EventLoopPcm, Ms2.Audio: no engine); the stream is built and the buffer returned on the main thread, or " +
            "returned here (EventLoopPcm.Release, no engine) when the field left while it decoded"),
        new("flow/GameFlow.cs", "SoundLibrary.Shared(dir, voice).ReadAheadCueStart(login, token)", null,
            "ReadAheadLoginBgm, the login music's first segment read ahead: the sound library (FevProject.Load, the table of " +
            "libraries under its lock), the bank open and the payload read (SoundLibrary, Fsb5, under the library's gate and the " +
            "clip's lock) are Ms2.Audio (no engine); without a table row the login field's cue (FieldAudio.FieldBgmById: " +
            "FieldData and FieldBgmSpec, Ms2.Formats PackSet reads, no engine); the table cue, voice and read ahead's token are taken on " +
            "the main thread first; the log lines go through EngineCalls"),
        new("audio/FieldAudio.cs", "SoundLibrary.Shared(dir, voice).ReadAheadCueStart(cue, token)", null,
            "ReadAheadFieldBgm, a field's music cue's first segment read ahead at its load start: the cue (FieldBgmCue: " +
            "FieldData's shared index and FieldBgmSpec, Ms2.Formats PackSet reads, no engine), the sound library, the bank " +
            "open and the payload read (Ms2.Audio, as ReadAheadLoginBgm's); the voice, the playing cue and the read ahead's token are " +
            "taken on the main thread first; the log lines go through EngineCalls"),
        new("ui/native/SignSheet.cs", "Task.Run(MakeAhead)", null,
            "the page of the signs that comes after the one just begun: one DrawableTexture2D made and set up between " +
            "EngineCalls.Enter and Leave, which the quit waits for; the drawing thread takes it from the finished task"),
        new("scripts/CacheGroup.cs", "new System.Threading.Timer(static _ => Look()", null,
            "the cache groups' look every 5 s: reads /proc and sets the two threads' processors through the C library (sched_setaffinity), " +
            "CacheGroups is Ms2.Formats (no engine); its line goes through EngineCalls"),
        new("scripts/DeviceTextures.cs", "s.Trim()", null,
            "Open, the converted textures' folder kept under its limit: TextureStore.Trim is Ms2.Formats (file times, lengths and " +
            "deletes, no engine); the folder's path is made before the task starts; the warning goes through EngineCalls"),
        new("scripts/DeviceTextures.cs", "store.Value.Write(key, t)", null,
            "Keep, one converted texture written: TextureStore.Write is Ms2.Formats (LZ4 and a file, no engine) over a byte array " +
            "nobody writes to; the store was opened by Fit's read of the same key before the task starts, its folder's path made " +
            "with the question what the device can show; then the texture's row in TextureLinks (Ms2.Formats, under its lock, a " +
            "file); the count is Interlocked and the warnings go through EngineCalls"),
        new("scripts/DeviceTextures.cs", "Task.Run(WriteLinks)", null,
            "Fit, the row of a texture found by its content: TextureLinks.Write is Ms2.Formats (its lock and a file, no engine), " +
            "the folder's path is made with the question what the device can show; the warning goes through EngineCalls"),
        new("scripts/ServerDataFiles.cs", "all.Clean(() => ServerList.Load(list)", null,
            "the loaded data packs no server of the player's list names, deleted beside the game: ServerPackStore.Clean (Ms2.Formats) and the " +
            "list's file (Ms2.Ui), no engine; the paths are made before it starts, and the warning goes through EngineCalls"),
        new("scripts/SetupScreen.cs", "UiCode.Build(data, servers, progress)", null,
            "the setup build: UiGenerator, crossgen2, src tables; the folders are read on the main thread first (UiCode.RootPath, " +
            "UiCode.ServerFolders, " +
            "Precompiled.AssemblyDirs) and its log lines go through EngineCalls (DataCache, UiCode, Precompiled.Compile too). It opens the " +
            "packs, reads the words and the loading tips (Ms2.Formats) and brings the built UI code in (UiCode.Bring)"),
        new("scripts/world/FieldContents.cs", "Npcs(packs); Regions(packs);", null,
            "src tables; the options (whose first load calls the engine) are read on the main thread first"),
        new("scripts/DataCache.cs", "GameTables.Shared(packs, language)", null,
            "ReadTables, a language's game tables: src tables; the language is the caller's and the warning goes through EngineCalls"),
        new("scripts/Field.cs", "FieldMap.Load(packs, f, fieldName)", null,
            "staged field load off-thread parse: UiCode.RootPath is initialized on the main thread first; AssetIndex.For, FlatLibrary, and FieldMap.Load are pure Ms2.Formats reads over PackSet with no engine calls; awaited on the main thread while polling NextFrame"),
        new("net/OwnDeathAhead.cs", "Run(packs, builder, tomb, language, turn)", null,
            "Start, what an own death and the revival read first (the tombstones' models, sequences and effect names, the buffs' icons): PackSet " +
            "reads and Ms2.Formats and Ms2.Ui tables behind their locks (ModelBuilder.ReadModelOff, FindTexture), no engine; the load, or the field once another tomb gem is put on, takes the finished " +
            "lists on the main thread, and a file that fails is left to its first user"),
        new("scripts/Field.cs", "_ = DateTime.Now", null,
            "the PC's time zone read ahead (TimeZoneInfo.Local: the BCL reads and parses the zone file once per process, under " +
            "its own lock); no engine call"),
        new("scripts/Field.cs", ".ContinueWith(static t => _ = t.Exception", null,
            "observes exceptions on an abandoned off-thread FieldMap load if the field exits the tree before awaiting loadTask; no engine call"),
        new("net/WebApiGet.cs", "client.GetAsync(url)", null,
            "WebApiGet.Get, the guild dialog's marks request (RequestHistoryGuildMarkToWeb): HttpClient and the callback only; the " +
            "callback (GuildDialogController.OnGuildMarksAnswer) parses the body (XDocument) into its own set under marksLock, " +
            "ignoring an answer of an older request (marksGeneration), and makes no engine call; the next Tick on the main thread " +
            "hands the marks to the page (ApplyHistoryGuildMarks)"),
        new("ui/WindowTables.cs", "tables, CancellationToken.None, TaskCreationOptions.LongRunning", null,
            "Prefetch, the window tables read on three threads of their own in the field's loading step, which waits for them: " +
            "WorldMapTable, FieldMissionTable, the guild " +
            "tables, SeasonDataTable, BanTextChecker, MailTexts, GameTables (ReadWindowTables) and QuestMapGraph (Ms2.Ui/Ms2.Quest/Ms2.Formats, " +
            "PackSet reads: no engine), published through Lazy entries; the string language (an options read) is taken on the " +
            "main thread first (Field), a failed build is dropped and built again at the window's open, and the warnings go " +
            "through EngineCalls"),
        new("scripts/NavDebug.cs", "FieldNavigation.Build(", null,
            "Ms2.Navigation (no engine)"),
        new("ui/TooltipLayer.cs", "layerModel.Tables.WarmMovies", null,
            "GameTables.WarmMovies, the indexes of the movie and image archives before the first item tooltip that names a film or a " +
            "picture: PackSet lookups only (it takes calls from any thread), no engine; the one field it sets is the data's region, " +
            "the same string from any thread"),
        new("ui/UiAssets.cs", "src.WarmLibrary(k)", null,
            "MovieSource.WarmLibrary of the shared libraries (SwfMovie and ABC parses and their library layouts, as an import " +
            "reads them; no engine objects) and the font bytes; then MovieSource.Warm of the dialogs: SwfMovie and ABC parses and " +
            "the layouts (Ms2.Avm2, the per-install layout files through LayoutCache, no engine objects; its log lines go through " +
            "EngineCalls); the source is taken on the main thread, the cache folder is read by the lobby's dialogs before any " +
            "field loads, and the warning goes through EngineCalls"),
        new("ui/UiAssets.cs", "prefetched.TryAdd(name, bytes)", null,
            "PrefetchImages, the npc balloon portraits read ahead: the archive lookup and read (PackSet, no engine) into a " +
            "concurrent map; the texture cache is checked on the main thread first, and the decode and texture stay there"),
        new("ui/UiAssets.cs", "DecodeSoon(made, region, language)", null,
            "ImageSoon, an item preview's picture: the wait for its turn (a semaphore), the archive lookup and read (PackSet, no engine) outside the gate, then the Image " +
            "decode and the CallDeferred back to the main thread under EngineCalls.Gate while EngineCalls.Closed is unset; the " +
            "region and language are taken on the main thread first, the texture is made there (Arrive), a load let go meanwhile " +
            "disposes its Image under the load's lock, and the warnings go through EngineCalls"),
        new("ui/UiAssets.cs", "Task.Run(ReadIcons)", null,
            "ReadIcons, one of the IconReaders readers of the item icons (ImageReady): the queue and the states under iconGate, the archive lookup and " +
            "read (PackSet, no engine) outside the gate, then the Image decode under EngineCalls.Gate while EngineCalls.Closed is unset; the " +
            "region and language are taken on the main thread first, the texture is made there (TakeIcon), an icon let go meanwhile disposes its " +
            "Image under iconGate, and the warnings go through EngineCalls"),
        new("ui/UiAssets.cs", "Task.Run(RunReads)", null,
            "RunReads, one of the AtlasReaders shared readers of the dialogs' read-ahead queue (ReadAtlases): AtlasCache.ReadPixels " +
            "(PackSet and the DdsPixels swizzle, or the CacheStore read and the ImageBlob LZ4 decode, into ImageCache.Buffers, no engine; the " +
            "store and its config are made on the main thread by ReadsAhead first), the queue and states under readGate; the entries are found on the main thread, " +
            "and the images and textures are made there (UiAssets.Atlas)"),
        new("ui/UiAssets.cs", "Task.Run(PackWaiting)", null,
            "PackWaiting, pixels read ahead that wait long are packed on a phone: LZ4 into an array of its own (BlockBytes, Ms2.Formats, no engine) " +
            "outside the gate; the choice and the swap are under readGate, and an atlas taken or let go meanwhile keeps its pixels and their buffers"),
        new("ui/UiAssets.cs", "px.Unpack()", null,
            "UnpackRest, the packed atlases of a dialog whose first one was taken: BlockBytes' LZ4 into ImageCache.Buffers (Ms2.Formats, no engine), " +
            "the states under readGate as RunReads'; one that fails is read again by the main thread, where the images are made"),
        new("ui/native/DrawnArt.cs", "t.Result.EndReads()", null,
            "LetGo, a page left before its pictures were made: UiAssets.DropAtlasReads takes the reads off the queue and gives their buffers back " +
            "under readGate (no engine); no picture was drawn from this art, so nothing on the main thread uses it"),
        new("video/VideoPlayerNode.cs", "Task.Run(() => Read(read, packs, archive, entry, inTurn))", null,
            "a movie's file read: the wait for its turn (a semaphore), the archive read and XOR (PackSet; a tooltip's film opens as a stream its decoder thread reads on) and the usm demux and decoder setup (Ms2.Video, no engine); " +
            "the entry is found on the main thread, a failure is a faulted task the main thread reports, and the playback, " +
            "textures and sound are made there (StartLoaded)"),
        new("video/VideoPlayerNode.cs", ".ContinueWith(static t => { if (t.IsCompletedSuccessfully) t.Result?.Dispose(); else _ = t.Exception; }", null,
            "a movie read the player let go (Stop while it ran): closes the movie it made (UsmVideo.Dispose, the pack's stream and " +
            "pooled buffers, Ms2.Video: no engine) or reads its exception"),
        new("ui/HudScene.CutSceneSwf.cs", "cutSceneSwfSoundReady.Enqueue(() => FinishCutSceneSwfSound(", null,
            "the swf cut scene's stream sound: SwfMovie parse and the PCM decode (no engine); the player is built on the main thread"),
        new("ui/HudScene.SceneHotkeys.cs", "Task.Run(() => SaveScreenshotOffThread(shot, img, done))", null,
            "game screenshot JPEG/PNG save (both the screen shot and the scene-only shot): Directory.CreateDirectory runs outside the gate, then Image.Resize to the chosen resolution, Image.SaveJpg/SavePng or SaveJpgToBuffer/SavePngToBuffer and Image.Dispose under EngineCalls.Gate while EngineCalls.Closed is unset; with details on, the buffer gets its text chunks (ScreenshotDetails, Ms2.Ui, no engine) and File.WriteAllBytes outside the gate; CallDeferred back to OnScreenshotSaved runs under the gate again while it is open; errors go through EngineCalls.Warn; a save that wrote no file gives its number back and done (the scene-only shot's ScreenshotTurns.EndCapture) runs last, both interlocked writes in Ms2.Ui (no engine)"),
        new("net/LiveSession.cs", "live: send {pk.GetType().Name} failed", null,
            "a failed send: the warning goes through EngineCalls"),
        new("net/LiveSession.cs", "live: login send {pk.GetType().Name} failed", null,
            "a failed login send: the warning goes through EngineCalls"),
        new("net/LiveSession.Balance.cs", "GameTables.Shared(packs, language).CompareBalance()", null,
            "the packet log's count of the server's other balance numbers: the shared tables (GameTables, WindowTables.GuildTables, " +
            "loaded on a worker by the window tables too) and BalanceSet.Compared (Ms2.Formats, no engine); the lines go through EngineCalls"),
        new("net/LiveSession.cs", "ContinueWith(_ => active.Dispose()", null,
            "closes the socket (Ms2.Net, no engine)"),
        new("net/RemotePoses.cs", "made = AnimBake.MakeLive(md, null, meshes: false)", null,
            "an other player's body in the engine's pose player, one per body: AnimBake.MakeLive (the module's own functions, structs and " +
            "arrays) and the first clips' kfs (PackSet reads, AddClip: the module's own functions under the model's lock); the main " +
            "thread takes the model only once the task completed, and the clips' numbers are given out on the main thread before"),
        new("net/RemotePoses.cs", "made.Result is { Refused: null } bake) foreach", null,
            "Expect, a player's cast sequences read once its body's model is made: PackSet reads and AddClip (the module's own functions " +
            "under the model's lock, no engine object); the warning goes through EngineCalls"),
        new("net/RemotePoses.cs", "Task.Run(PrepareCode", null,
            "the route's methods compiled ahead of the first spawn (RuntimeHelpers.PrepareMethod only, no call of them; the type's " +
            "static constructor already ran on the main thread)"),
        new("net/RemotePoses.cs", "Task.Run(() => MakeMesh(m))", null,
            "a worn mesh in the posed form: its ArrayMesh made of the model's arrays (NativeMeshes.Make, or ModelBuilder.MeshArrays and " +
            "AddSurfaceFromArrays) under EngineCalls.Enter; the main thread gives it its material and shows it once the task completed"),
        new("net/RemotePoses.cs", "t.Result is { } m) lock (EngineCalls.Gate)", "EngineCalls.Gate",
            "Drop, a worn mesh still being made when nobody needs it any more: once its work ends, the mesh is let go under " +
            "EngineCalls.Gate while the quit has not closed it; nothing else"),
        new("net/RemotePoses.cs", "t.Result is { } r) lock (EngineCalls.Gate)", "EngineCalls.Gate",
            "the field's exit: the body's model is let go (AnimBake.Release) once its work ended, under EngineCalls.Gate while the quit " +
            "has not closed it"),
        new("scripts/CrashReport.cs", "CrashDetails.AddTo(kept, input, written.Set)", null,
            "AddDetails, a crashed run's kept log with what the system knows of its end: CrashDetails, CrashLogText and RuntimeStderr " +
            "are Ms2.Ui (files, the system's tools as child processes with a time limit, no engine), written.Set is a .NET event; the engine's values are read " +
            "on the main thread first, the driver's name by GpuDriver's own worker"),
        new("scripts/movement/ActionAnims.cs", "Task.Run(Run)", null,
            "Prefetch, a body's cast sequences read ahead of their first play: BodySequences.Entry (Ms2.Formats), ModelBuilder.LoadKf " +
            "(PackSet read, NifFile, KfAnimation: no engine), the companion xml keys (a dictionary built with the body and only read " +
            "after) and ModelBuilder.ReadClip (the pose module reads the file's keys into its own memory, no engine object); each sequence's state is under its own lock " +
            "and the counters are Interlocked; it stops once DropPrefetch sets prefetchDropped, and the clip is built on the main " +
            "thread (TakePrefetched, ClipCache.Build)"),
        new("scripts/movement/ActionAnims.cs", ".ContinueWith(_ => Run(), TaskScheduler.Default)", null,
            "Prefetch's later batch for the same body, run after the one before it (the same Run as the Task.Run(Run) row)"),
        new("scripts/movement/ActionAnims.cs", "Task.Run(ReadKeys)", null,
            "ActTextKeys, the own body's idle bore text keys for the field's own preload: BodySequences.Entry (Ms2.Formats), the " +
            "pack set's shared kfs (KfShare, under its own lock) or ModelBuilder.LoadKf on a miss (PackSet read, NifFile, " +
            "KfAnimation: no engine) with the companion xml keys, an Interlocked count, and a new list of strings it returns"),
        new("scripts/movement/ActionAnims.cs", ".ContinueWith(_ => ReadKeys(), TaskScheduler.Default)", null,
            "ActTextKeys run after the body's queued prefetch (the same ReadKeys as the Task.Run(ReadKeys) row)"),
        new("scripts/movement/ActionAnims.cs", "try { ReadBody(packs, bodyDir); }", null,
            "WarmBody, the creation page's body read ahead of its first pose change: PackSet reads and Exists, KfmFile.LoadEntry and " +
            "KfCompanionKeys (Ms2.Formats, no engine), under the lock of its PackSet's data as every other ReadBody"),
        new("net/EffectPreload.cs", "Task.Run(() => f.Parts = table.Get(f.Xml))", null,
            "an effect file's parts ahead of its preload steps: EffectTable.Get (Ms2.Formats under its own lock, no engine)"),
        new("net/EffectPreload.cs", ".ContinueWith(_ =>\n        {\n            if (dropped) return;", null,
            "the own buffs' icon files read once: UiAssets.TouchImage (TablePath and PackSet, no engine), under the lock of the list of names"),
        new("net/EffectPreload.cs", "Task.Run(() => ParseScenes(f))", null,
            "an effect file's new scenes ahead of its preload steps: CombatLayer.ParseScene (PackSet, NifFile, EffectScene: no " +
            "engine; its warning goes through EngineCalls) and ModelBuilder.FindQuiet (PackSet lookups, no warning); the shaders " +
            "(EffectInstance.ReadyShaders) made between EngineCalls.Enter and Leave, which the quit waits for"),
        new("net/EffectPreload.cs", "Task.Run(() => DecodeTextures(f))", null,
            "an effect file's texture pixels ahead of its preload steps: ModelBuilder.DecodeOffThread reads the entry, then builds " +
            "and loads the Image under EngineCalls.Gate while the quit has not closed it (its warning goes through EngineCalls); a " +
            "preload that left the tree has the worker dispose its images under the same gate; the textures are made on the main " +
            "thread (ModelBuilder.Dds)"),
        new("net/EffectPreload.cs", "Task.Run(() => ReadChain(packs, skills, row))", null,
            "the skill and buff rows of an npc that comes in play: SkillTable and the additional table's Ahead and row reads " +
            "(PackSet, Ms2.Formats and Ms2.Ui under the tables' own locks), the string language a plain option value, no engine; the " +
            "effect files they name are listed on the main thread the frame after (ListRead)"),
        new("net/EffectInstance.Glow.cs", "GlowTexels.Emitted(packs.Read(archive, entry), alpha, 1f)", null,
            "a glowing effect part's texture emission under the path tracer (the effect glow option): ModelBuilder.FindTexture " +
            "with no warning (PackSet lookups), the archive read (PackSet) and GlowTexels.Emitted (Ms2.Formats pixels): no " +
            "engine; the result goes to a volatile field (EffectGlow.Emission.Fill) the main thread reads"),
        new("net/ProfileImageService.cs", "Task.Run(() => DecodeOffThread(g, into))", null,
            "a downloaded profile picture or guild mark: the capped file read (System.IO) and the header check (UgcImageInfo, no " +
            "engine) outside the gate, then the Image built, loaded and handed over under EngineCalls.Gate while the quit has not " +
            "closed it and the service has not left (its _ExitTree disposes the images not yet taken under the same gate); " +
            "_Process hands it to the main thread, which renames the file and makes the texture"),
        new("net/ProfileImageService.cs", "Task.Run(() => s.DecodeOffThread(g, into))", null,
            "a ranking board picture already in the download folder (Warm): the same DecodeOffThread as a download, so the capped " +
            "file read (System.IO) and the header check (UgcImageInfo, no engine) run outside the gate and the Image is built, " +
            "loaded and handed over under EngineCalls.Gate while the quit has not closed it and the service has not left; " +
            "_Process hands it to the main thread, which makes the texture (or deletes a file that is not such a picture)"),
        new("net/ProfileImageService.cs", "Task.Run(() => DecodeLookOffThread(g, into))", null,
            "a cube look (a downloaded one or one already in the folder, both through DecodeLook): the capped file read (System.IO) " +
            "and the look's DDS cut out of it (CubeLooks.LookDds, no engine) outside the gate, then the Image loaded through the " +
            "header fix (DdsPixels.ForGodotReader) and handed over under EngineCalls.Gate while the quit has not closed it and the " +
            "service has not left (its _ExitTree disposes the images not yet taken under the same gate); _Process hands it to the " +
            "main thread, which makes the texture"),
        new("net/ProfileImageService.cs", "Task.Run(() => ReadUploadFile(g))", null,
            "an off-thread UGC upload file read: the path is resolved and checked on the main thread (UgcFileService.Global) before " +
            "the task starts; ReadUploadFile (ProfileImages.ReadUploadFile) only calls System.IO.FileInfo and File.ReadAllBytes (no engine calls), " +
            "and _Process delivers the byte buffer back on the main thread"),
        new("net/ProfileImageService.cs", "Task.Run(() => svc.PrepareUploadOffThread(job))", null,
            "an off-thread UGC upload preparation: all source/destination paths are resolved and checked on the main thread " +
            "(UgcFileService.Global / GlobalUnderRoot) before the task starts; file reads, header checks (UgcImageInfo), DDS fix " +
            "(DdsPixels.ForGodotReader), managed DXT5 encoding (UgcUploadFormat.EncodeDxt5Dds), zlib compression and writes run outside " +
            "the gate; Godot Image decode/resize/SavePngToBuffer runs and disposes under EngineCalls.Gate while !dropped && !EngineCalls.Closed, " +
            "and _Process delivers the immutable UgcPrepareOutcome back on the main thread"),
        new("net/BannerImageService.cs", "Task.Run(() => DecodeOffThread(g, gen, into))", null,
            "a downloaded web banner image: capped file read and UgcImageInfo header check outside the gate, then Image decode " +
            "and handoff via BannerDecodeGate under EngineCalls.Gate while quit has not closed it and the decode generation is " +
            "still current (_ExitTree and ReleaseAll advance the generation and dispose queued images under the gate); _Process " +
            "hands it to the main thread for rename and texture"),
        new("net/NpcLayer.cs", "ReadClips(kfmEntry, folder, md, kfm, companion, live)", null,
            "the clips of an npc model read on the main thread (a row no prep had, spawned in play), from its spawn on: ReadClips, " +
            "the same read the prep's ReadModel makes (KfAnimation, NifFile and the companion keys from PackSet reads, " +
            "OffscreenAnimation.Reach over the model's bones and meshes, which nothing changes after the load; Ms2.Formats, no " +
            "engine) and the clips' bytes into the pose module (AnimBake.AddClip: NativePoses.Model, plain memory of the module, no " +
            "scene object, one worker per model); its warnings are kept in the result and pushed by the main thread when it takes the clips (TakeClipRead)"),
        new("net/EquipApplier.Prep.cs", "Work(p, () => ReadGear(batch))", null,
            "entering players' worn models ahead of the dress, each model once for every prep that lists it: KfmFile, NifFile and " +
            "ModelData from PackSet reads (ModelBuilder.ReadModelOff, Ms2.Formats, no engine; the load warnings are kept in the " +
            "model and pushed by the main thread in its first Take) and ModelBuilder.FindQuiet (PackSet lookups, no warning), the " +
            "worn items' effect files and nifs (EffectTable, EffectNif.ReadOff) and the ridden mount's files (Mount.ReadOff), read " +
            "the same way; the main thread only reads a model after the task ends; the engine meshes (NativeMeshes.Ahead) and shaders " +
            "(ModelBuilder.ReadyShaders, EffectInstance.ReadyShaders) made between EngineCalls.Enter and Leave, which the quit waits for"),
        new("net/EquipApplier.Prep.cs", "Work(p, () => MakeMorphs(make))", null,
            "a worn hair's and cap's meshes at the player's own weights: ModelMesh.AtWeight (Ms2.Formats arrays, or " +
            "the engine reader's own memory), then NativeMeshes.Ahead (its ArrayMesh made under EngineCalls.Enter); the count is Interlocked, a " +
            "failure's line goes through EngineCalls, and the main thread takes the finished copy (MorphMesh)"),
        new("net/EquipApplier.Prep.cs", "TaskCreationOptions.LongRunning", null,
            "the start of the work the player's own gear change needs, on a thread of its own so that it does not queue behind a " +
            "crowd's: it runs only what Work is given, and each of those four calls has its own row here"),
        new("net/EquipApplier.Prep.cs", "Task.Run(work)", null,
            "the same start in the pool, for everyone else's gear"),
        new("net/EquipApplier.Prep.cs", "t.RunSynchronously(TaskScheduler.Default)", null,
            "the own gear change's item table files, the reads of the row below one after the other on its thread; one that throws " +
            "keeps the exception in its task, which the lookup on the main thread reads again"),
        new("net/EquipApplier.Prep.cs", "Task.Run(read)", null,
            "the item table files of entering players' gear ahead of the models' list, each file once for every prep that needs it: " +
            "PackSet lookups, and the itemdata and itemmodel files parsed into a result of the read's own (ReadItems, ReadItem, " +
            "ReadModels; PackXml, no engine), which the main thread puts into the tables after the task ends; or ItemDataTable.Get, " +
            "which any thread may ask (each file read once behind its Lazy); or the emotion group of a new face (FaceTexture.ItemGroup)"),
        new("net/EquipApplier.Prep.cs", "Work(p, () => DecodeGear(decode))", null,
            "entering players' texture pixels ahead of the dress, each texture once for every prep that needs it: ModelBuilder." +
            "DecodeOffThread reads the entry, then builds and loads the Image under EngineCalls.Gate while the quit has not closed " +
            "it, and sets it on the texture under the same gate; a texture every prep let go meanwhile (its players or the layer " +
            "left) has the worker dispose its image under that gate; the textures are made on the main thread (ModelBuilder.Dds)"),
        new("net/NpcLayer.Prep.cs", "Task.Run(() => ReadModel(p))", null,
            "a field npc's model ahead of its prep step or spawn: KfmFile, NifFile and ModelData from PackSet reads (Ms2.Formats, " +
            "no engine; the load warnings are pushed by the main thread when it takes the model) and ModelBuilder.FindQuiet (PackSet " +
            "lookups, no warning); the layer's kfm index is only read after its constructor; the engine meshes (NativeMeshes.Ahead) and " +
            "shaders (ModelBuilder.ReadyShaders) made between EngineCalls.Enter and Leave, which the quit waits for"),
        new("net/NpcLayer.Prep.cs", "Task.Run(() => DecodeTextures(p, wanted))", null,
            "a field npc model's texture pixels ahead of its prep step or spawn, each by the one worker that comes to it first (Begun, " +
            "Interlocked): ModelBuilder.DecodeOffThread reads the entry, then builds and loads the Image under EngineCalls.Gate while " +
            "the quit has not closed it; a layer whose field left, or a texture no row wants any more, has the worker dispose the " +
            "image under the same gate; the textures are made on the main thread (ModelBuilder.Dds)"),
        new("scripts/ModelBuilder.cs", "ReadyDraws(ReadyShaders(md, plain, baked, FormUse.Later))", null,
            "the shaders and pipelines a model may draw with later (a fade, a sequence's texture transform), after the ones it draws " +
            "first: ShaderStore makes them between EngineCalls.Enter and Leave, which the quit waits for; nothing waits for the task"),
        new("scripts/ModelBuilder.cs", "ReadyDraws(ReadyShaders(md, plain: true, baked: false, FormUse.Copy))", null,
            "the shaders and pipelines of a portrait's models, before the portrait is made: ShaderStore makes them between " +
            "EngineCalls.Enter and Leave, which the quit waits for; the portrait waits for the task"),
        new("scripts/ModelBuilder.cs", "ReadyDraws(draws);", null,
            "the pipelines a model draws first, beside the rest of its read (ReadyShadersBeside): ShaderStore makes them between " +
            "EngineCalls.Enter and Leave, which the quit waits for; a body that comes in play waits for the task"),
        new("scripts/ShaderStore.cs", "try { SeenOnLayer(now); }", null,
            "the stand-ins of the forms asked before the glow view was drawn once, shown to it when it was: all of it is between " +
            "EngineCalls.Enter and Leave, which the quit waits for; nothing waits for the task"),
        new("scripts/ShaderStore.cs", "Task.Run(() => LetGoOnceSeen(rids, materials, from))", null,
            "the stand-ins the glow and shimmer passes were shown, let go two drawn frames later: all of it is between " +
            "EngineCalls.Enter and Leave, which the quit waits for; it lets them go at once when the quit has closed the calls"),
        new("scripts/NativeHeap.cs", "MallocTrim(0)", null,
            "the C library's freed memory given back after setup: malloc_trim, no engine"),
        new("scripts/FirstUseCensus.cs", "Task.Run(() => Append(block, n))", null,
            "the first-use census's rows (diagnostic): formats the rows handed over and adds them to its file; the frame thread takes that array back only when this is done"),
        new("scripts/FileCacheStart.cs", "FileCacheWarmer.Run(Groups(dir), room", null,
            "the read of the small files, at the start and at a field's load: file reads into a buffer of its own (Ms2.Formats, no " +
            "engine; the memory is asked before it starts), the layouts' folder by UiCode.DllPath, which setup's worker asks too; its log " +
            "line goes through EngineCalls, and it ends when the quit has closed them; nothing is handed over"),
        new("scripts/ShaderFormWarm.cs", "Work(self)", null,
            "setup's list of shader forms: each form's shader and pipelines are made between EngineCalls.Enter and Leave, which the " +
            "quit waits for (a form's time), none after it; the log lines go through EngineCalls. The last worker frees the shaders of the " +
            "layered forms the same way once no pipeline is being compiled (LetGoHeld)"),
        new("scripts/Ms2Bloom.cs", "MakeOnce(rd, own, System.Linq.Enumerable.Range", null,
            "the bloom's passes made once ahead of the render thread: each between EngineCalls.Enter and Leave, which the quit waits " +
            "for; the device lets any thread translate a shader and make it and its pipeline, the ids are freed on the render thread"),
        new("scripts/Ms2Bloom.cs", "MakeOnce(rd, own, System.Linq.Enumerable.SelectMany", null,
            "the passes of a field's steps, after those every effect makes at its start: the same way"),
        new("scripts/Ms2Bloom.cs", "TranslateDraws(rd, own)", null,
            "the Mobile renderer's draws translated ahead of the render thread (DrawVertexCode, DrawFragmentCode: the device lets any " +
            "thread translate a shader): each draw between EngineCalls.Enter and Leave, which the quit waits for; " +
            "their code goes into files, and no id is made"),
        new("scripts/PipelineWarmup.cs", "f.Make(rd, seed)", null,
            "the six small pipelines that have the engine save its cache: each between EngineCalls.Enter and Leave, which the quit waits " +
            "for; the device lets any thread make them, the ids are freed on the render thread"),
        new("scripts/ShaderCacheCleanup.cs", "Task.Run(() => CleanWork(", null,
            "the clean of earlier engine builds' shader files, once per new build after the graphics step: System.IO only on the " +
            "engine's cache folder, the one engine call is GD.Print (thread-safe) for the result line; no node, resource or device"),
        new("scripts/GpuDriver.cs", "Task.Run(Ask)", null,
            "the graphics driver's name: one question to the engine (it starts the system's tools, or asks the registry), between " +
            "EngineCalls.Enter and Leave, which the quit waits for; touches no object of the engine"),
        new("ui/HudScene.cs", "QuestMapGraph.SharedMeta(packs)", null,
            "the quest tables of the HUD built over frames: shared Ms2.Formats and Ms2.Ui tables read from the packs, no engine"),
        new("ui/HudScene.cs", "still = compiling()", null,
            "whether shaders or pipelines are being compiled: asked of the rendering server between EngineCalls.Enter and Leave, " +
            "which the quit waits for; ends when the quit has closed the calls"),
        new("net/PlayShaders.cs", "Task.Run(Ready)", null,
            "the shaders play draws with that no model names: made between EngineCalls.Enter and Leave (Ready, ModelBuilder.ReadyDraws), " +
            "which the quit waits for; the loading screen waits for the task"),
        new("net/SharedEffects.cs", "ModelBuilder.ReadyDraws(forms)", null,
            "the pipelines of the item effects' first copies: made between EngineCalls.Enter and Leave, which the quit waits for; the " +
            "copies are made on the main thread before"),
        new("net/DropModels.cs", "Task.Run(Read)", null,
            "the models an item can have: ItemDropTable and ModelData from PackSet reads (ModelBuilder.ReadModelOff, FindQuiet: no " +
            "engine), the warnings through EngineCalls, the shaders (ModelBuilder.ReadyShaders) between EngineCalls.Enter and Leave, " +
            "the pixels (ModelBuilder.DecodeOffThread) under EngineCalls.Gate; the main thread waits for it before it takes them"),
        new("tests/ShaderFormScan.cs", "File(packs, spec, archive, from, nif)", null,
            "the scan tool's own run: the main thread stands in Parallel.ForEach until all files are read, so no quit comes meanwhile"),
        new("tests/SpawnShadersCheck.cs", "await Task.Delay(100)", null,
            "the check's stand-in of a spawn's worker: the shaders between EngineCalls.Enter and Leave, which the quit waits for"),
        new("tests/SpawnShadersCheck.cs", "foreach (var md in first)", null,
            "the check's stand-in of the workers whose models are read before the glow view is on: the shaders between " +
            "EngineCalls.Enter and Leave, which the quit waits for"),
        new("net/RemoteLayer.GearPrep.cs", "EmotionGroup(face, gender); Ms2.Formats.World.EffectDummyTable.Load(packs);", null,
            "the tables an entering player's spawn asks: the worn face's emotions (FaceTexture.ItemGroup, a table behind its lock) and " +
            "the body's effect points (Ms2.Formats; PackSet reads, no engine)"),
        new("net/RemoteLayer.GearPrep.cs", "foreach (var b in u.Buffs) of(", null,
            "the levels of the buffs an entering player comes with: GameTables' additional effects, a table behind its lock " +
            "(Ms2.Ui; PackSet reads, no engine)"),
        new("net/RemoteLayer.CastPrefetch.cs", "tables.ReadJobAhead(ask.Job)", null,
            "a job's skill rows, read once per job (GameTables.ReadJobAhead: Ms2.Ui and Ms2.Formats, no engine)"),
        new("net/RemoteLayer.CastPrefetch.cs", "Task.Run(() => ListCasts(ask))", null,
            "the casts an entering player can make and their effect files' names: the pack's tables and a concurrent dictionary, no " +
            "engine object; the main thread takes the list only once the task completed (HandCasts)"),
        new("net/RemoteLayer.EmotionPrefetch.cs", "Task.Run(() => ListEmotions(ask))", null,
            "the emotions an entering player can play: the pack's tables and the serial lists of this one task, no engine object; the main " +
            "thread takes the list only once the task completed (HandEmotions)"),
        new("net/RemoteLayer.EmotionPrefetch.cs", "Task.Run(() => ReadEmotions(ask))", null,
            "the emotions' voices and sequences read through a buffer and not kept: files only, a failed read warns through EngineCalls.Warn, " +
            "and it ends with the field (FieldAudio.poolClosed, emotionsDropped); it stops between two files for a load or waiting casts"),
        new("net/PlayTables.cs", "Try(() => _ = StateEffects);", null,
            "the tables the first players ask in play: each behind its Lazy or its lock, PackSet reads, no engine but the warning " +
            "of a special ability table that does not read"),
        new("scripts/world/GroundEffects.cs", "steps.SoundsOfGrounds([ground]", null,
            "a ground's step file and its effect files' sound names (Ms2.Audio's tables behind their lock, PackSet reads, no engine); the " +
            "main thread asks for the ground only once the task completed"),
        new("tests/QuitShaderLoadCheck.cs", "ModelBuilder.CharacterShaderOf(\"cull_disabled\", \"\")", null,
            "the quit's check: a worker that asks for a shader on purpose while the quit waits for it, between EngineCalls.Enter and Leave"),
        new("tests/QuitShaderLoadCheck.cs", "Thread.Sleep(Most)", null,
            "the same check's watch: a sleep, then a console line and the end of the process when the quit hangs, no engine"),
        new("tests/AtlasReadAheadCheck.cs", "Task.Run(() => open.Wait())", null,
            "a check that fills the pool so that no reader of the read-ahead queue starts: the workers only wait for an event, which the check " +
            "sets before it ends (also when it fails)"),
        new("tests/AtlasReadAheadCheck.cs", "new System.Threading.Thread(() => UiAssets.WaitRead(reads))", null,
            "the same check's own thread in the place of a worker that prepares a window: UiAssets.WaitRead waits for the queue's readers " +
            "(a lock and a pulse, no engine); a background thread, so a wait that never ends does not hold the quit"),
        new("tests/QuitSignPageCheck.cs", "Thread.Sleep(Most)", null,
            "the same watch for the quit while a page of the signs is made"),
        new("scripts/CrowdTables.cs", "Task.Run(() => MakeForm(code))", null,
            "a character shader's form for the shared draw tables: its text rewritten (DrawTables.TableCode) and the shader made of it between " +
            "EngineCalls.Enter and Leave, which the quit waits for; the main thread gives it to materials only once the task completed"),
        new("scripts/ModelBuilder.cs", "Task.Run(() => DecodeOffThread(archive, entry, true))", null,
            "a texture entry an actor waits for (an npc face's emotion frames, TextureEntryLoaded): ModelBuilder.DecodeOffThread " +
            "reads the entry, then builds and loads the Image under EngineCalls.Gate while the quit has not closed it; the main " +
            "thread takes the done task, makes the texture (Stage, TextureEntry) or disposes a done one nobody asked for again " +
            "(SweepPreloads)"),
        new("scripts/ModelBuilder.cs", "ContinueWith(static t =>\n", "EngineCalls.Gate",
            "DropPreloads, a texture entry still decoding when the field leaves: once its worker ends, its Image is disposed " +
            "under EngineCalls.Gate while the quit has not closed it, and an Interlocked count; nothing else"),
        new("scripts/FieldBuilder.Prep.cs", "Task.Run(() => PrepLoop(decoded))", null,
            "the field build's model prep, two workers a bounded window ahead of the build: FieldBuilder.ReadAsset (NifFile, " +
            "ModelData, KfAnimation, EffectScene, PhysXCollision from PackSet reads, Ms2.Formats, and Godot structs only: the " +
            "collision shapes are made by the main thread, which also pushes the read's warnings; a lamp's head and sight with them, " +
            "LampHead, GlowTexels, LampGrid: Ms2.Formats, arrays) and ModelBuilder.FindQuiet " +
            "(PackSet lookups, no warning); ModelBuilder.DecodeOffThread reads the entry, then builds and loads the Image under " +
            "EngineCalls.Gate while the quit has not closed it, and the worker hands it over or, once the prep ended " +
            "(EndPrep sets prepDropped under the same gate), disposes it there; the textures are made on the main thread " +
            "(ModelBuilder.Dds); a failed read's line goes through EngineCalls"),
        new("audio/StreamFeed.cs", "new Thread(Run)", null,
            "StreamFeeder, the streamed voices' feeder: the decode is Ms2.Audio (MpegStreamCursor, no engine); its engine calls " +
            "(the playbacks' frame counts and pushes, the deferred drain call) run under lock (EngineCalls.Gate) while EngineCalls.Closed " +
            "is unset, and a voice is taken off (StreamFeed.Stop) before its player is freed"),
        new("audio/InstrumentAudio.cs", "new Thread(FeederLoop)", null,
            "InstrumentAudio's MIDI feeder thread: MidiOutput.OnTimer and MidiSynth.Mix are Ms2.Audio (no engine) using a thread-safe " +
            "non-engine clock; its engine calls (playback frame counts, PushBuffer, deferred idle stop) run under lock (EngineCalls.Gate) " +
            "while EngineCalls.Closed is unset, and _ExitTree stops playback and joins the feeder before freeing"),
        new("scripts/FieldLights.cs", "grid.BuildLattice();", null,
            "the lamp grid's left-out light, baked from the dusk: LampGrid.BuildLattice is Ms2.Formats (no engine) and reads the " +
            "cells and the lights that do not cycle, which nothing sets after the build; the time and the allocation count are " +
            "System calls; the textures and the shader globals are made on the main thread (FieldLights.PollLattice)"),
        new("scripts/SkySight.cs", "SkyVisibility.Bake(tris, cuts, token, albedo: albedo)", null,
            "the night sky visibility's bake: the cutout meshes' triangles and alpha maps (RtCasterSet, CutoutMaps, Ms2.Formats) " +
            "and SkyVisibility.Bake (TriangleBvh, Ms2.Formats) use no engine; the base maps come from ModelBuilder.DecodeQuiet " +
            "(FindQuiet's PackSet lookups, then DecodeOffThread builds and loads the Image under EngineCalls.Gate while the quit " +
            "has not closed it), and SkySight.Pixels reads, converts and disposes each one under the same gate while the quit has " +
            "not closed it; the texture and the shader globals are made on the main thread (SkySight.Poll)"),
        new("scripts/SkySight.cs", ".ContinueWith(_ => cancel.Dispose())", null,
            "SkySight.Release on a bake still running: disposes the cancel source once the bake ends (no engine call)"),
        new("scripts/StallRecorder.cs", "new Thread(sampler.Run)", null,
            "the stall recorder's sampler (off unless MS2_STALL is set): reads /proc and writes its TSV, no engine call; the recorder stops and joins it when it leaves the tree"),
        new("scripts/SpeedProbe.cs", "new Thread(() => Run(OutPath, main))", null,
            "a test build's packet and frame times: a queue, counters behind a lock, the runtime's own numbers and /proc; no engine call"),
        new("scripts/SpeechDispatcher.cs", "Task.Run(Answers)", null,
            "whether Linux's speech service answers: libspeechd loaded, one connection opened and closed (native calls that touch no " +
            "engine object); the main thread reads the answer from the task (ServiceVoices) and makes the engine's own calls, so one " +
            "left at the quit asks nothing of the engine"),
        new("scripts/GameUpdate.cs", "Task.Run(() => Swap(quiet, token))", null,
            "the new version's files into their place: renames and copies through Ms2.Formats.Update, lines through EngineCalls.Print/Warn; the quit cancels it and waits for the file it is at"),
        new("scripts/GameUpdate.cs", "Task.Run(() => GetAsync(tag, repository, loopback, token))", null,
            "the download the player asked for, its check and unpacking: HTTPS, files and one xz process in Ms2.Formats.Update, lines through EngineCalls.Print/Warn; the banner reads its state each frame; the quit cancels it and waits"),
        new("scripts/UpdateCheckHost.cs", "Task.Run(() => RunCheckOffThread(", null,
            "daily GitHub release update check: plain HTTPS GET and JSON/cache read/write in Ms2.Formats outside the gate, then stores result in a volatile holder and runs CallDeferred back to CheckCompleted under EngineCalls.Gate while EngineCalls.Closed is unset"),
        new("ui/UiAssets.cs", "f.GetHeight(16)", "EngineCalls.Gate",
            "ReadTextFonts, the system font every text falls back to: made and measured once under EngineCalls.Gate while EngineCalls.Closed " +
            "is unset, for its file is found and opened by that; the main thread has the font only through the task's result (Fallback), " +
            "and makes its own when the quit came first"),
        new("ui/UiAssets.cs", "Task.Run(() => { foreach (var f in FontCache.TextFonts)", null,
            "ReadTextFonts, the bytes of the text fonts: the install's TTF file or its build from the font library (FontCache, TtfWriter, " +
            "SwfMovie; no engine), published through Lazy entries; the engine's fonts are made of them on the main thread"),
        new("ui/LoginPicture.cs", "Task.Run(static () => CodeAhead.Compile(", null,
            "code compiled ahead of its first run, as LauncherScene's CompileBackdrop"),
        new("ui/LoginPicture.cs", "var film = NativePictures.FilmOf(assets, Movie)", null,
            "the moving picture behind the login: the movie's layout as a film (NativePictures.FilmOf: lists of rectangles, colours and maths " +
            "structs, no engine call), the names of its atlases given to the readers' queue (ReadAtlases: pack lookups under its locks) and the " +
            "times of its events read from the movie's code (LoginTitleEvents, no engine); the task waits for those readers, and the nodes and " +
            "textures are made on the main thread from its result"),
        new("ui/LoginPicture.cs", "ContinueWith(_ => UiAssets.DropAtlasReads(gone.reads))", null,
            "a login picture let go while it is still read: takes its files back out of the readers' queue under that queue's lock (no engine call)"),
        new("tests/LoginPictureCheck.cs", "Task.Run(() => NativePictures.FilmOf(assets, name))", null,
            "a check that measures how long a login picture's film takes to read, off the main thread as the game reads it (LoginPicture)"),
        new("ui/LauncherScene.cs", "Task.Run(() => DecodePicture(store, hash))", null,
            "a server's picture for the server list: the kept file's read and its header check (ServerPictureStore, no engine), then the " +
            "Image decoded and its smaller sizes made between EngineCalls.Enter and Leave, so the quit waits for it and none starts " +
            "after; the page makes the texture on the main thread and lets the Image go, also when the page has left"),
        new("ui/LauncherScene.cs", "store.Clean(read.Pictures())", null,
            "the pictures no server of the list has any more: the list file read and the picture files deleted (Ms2.Ui, System.IO " +
            "only); the list's path and the picture store are taken on the main thread before"),
        new("ui/LauncherScene.cs", "Task.Run(CompileBackdrop)", null,
            "code compiled ahead of its first run (CodeAhead: RuntimeHelpers.PrepareMethod only, which calls none of it and runs no " +
            "static initialiser)"),
        new("ui/LauncherScene.cs", "Task.Run(phone ? CompilePhone : CompileDesktop)", null,
            "code compiled ahead of its first run, as CompileBackdrop"),
        new("ui/HudScene.Achieve.cs", "Task.Run(CompileLevelUp)", null,
            "the code of a first level up, as CompileBackdrop, and default comparers run on default values of structs (Rid, Transform2D " +
            "and Rect2I among them: their managed Equals and GetHashCode, no call into the engine)"),
        new("ui/HudScene.PvpNative.cs", "Task.Run(phone ? CompileBattlePages : CompileBattlePanels)", null,
            "the battles' windows, which come up by themselves in the middle of a fight, compiled ahead of the first open, as CompileBackdrop"),
        new("ui/PhoneUi.cs", "Task.Run(CompileShop)", null,
            "the npc shop's phone page and the parts all phone windows share, compiled ahead of the first open, as CompileBackdrop"),
        new("ui/native/NativeWindowArt.cs", "Task.Run(() => new NativeWindowArt(assets, movie, ask))", null,
            "a native window's pictures laid out before its first open: reads the movie's layout (UiAssets.ReadLayout under its lock: " +
            "one copy for all of them, read only, its symbols kept in a concurrent map) " +
            "and fills lists of rectangles, atlas file names and maths structs; textures, atlases and fonts are taken on the main " +
            "thread after it took the task (Finish), no engine call; a main thread that needs them first runs it itself (AheadTask)"),
        new("ui/native/NativeWindowArt.cs", "var art = new NativeWindowArt(assets, movie, ask)", null,
            "the same for a window that opens at once, which gives the names of its atlases to the readers' queue as well " +
            "(ReadAtlases: pack lookups under its locks)"),
        new("ui/native/NativeWindowArt.cs", "Task.Run(() => new NativeWindowArt(assets, movie, ask, stays: true))", null,
            "the same for a part of the HUD (StartPart); it only notes for the main thread that the atlases stay read"),
        new("ui/native/NativeWindowArt.cs", "Task.Run(() => new NativeWindowArt(assets, movie, ask, whileShown: true))", null,
            "the same for a notice (StartNotice); it only notes for the main thread that the atlases stay read while it shows"),
        new("ui/native/NativeWindowArt.cs", "Task.Run(() => new NativeWindowArt(assets, movie, ask, late: true))", null,
            "the same for a window made long before it shows (StartLate); it only notes for the main thread that no atlas is read before that"),
        new("ui/native/NativeWindowArt.cs", "var art = new NativeWindowArt(assets, movie, ask, stays: true)", null,
            "the same for the item tooltip and the note of a whisper (StartKept), which gives the names of its atlases to the readers' queue as well " +
            "(ReadAtlases, ReadRest: pack lookups and lists under the readers' lock)"),
        new("ui/native/HeadSignArt.cs", "LayOut(pics)", null,
            "a gauge over the heads whose first one comes in a fight (tomb, shield, taming), laid out by the worker that read its movie: " +
            "frames, rectangles and transforms from the pictures its Ask named, inside NativePictures.Prepare, which takes no texture; " +
            "the frame that first needs it waits for the task (Finish) and takes the atlas pages itself"),
        new("ui/LobbyArt.cs", "t.Result.EndReads()", "EngineCalls.Gate",
            "a lobby window left before its pictures were laid out: once they are, the atlases read ahead for them are let go " +
            "(UiAssets.DropAtlasReads, under the readers' lock; its perf log line prints), under EngineCalls.Gate while the quit has " +
            "not closed it"),
        new("ui/HudScene.CutSceneFilmNative.cs", "t.Result.EndReads()", "EngineCalls.Gate",
            "a cut scene film left before its pictures were laid out: once they are, the atlases read ahead for them are let go, as those " +
            "of a lobby window (ui/LobbyArt.cs)"),
        new("ui/native/NativePictures.Later.cs", "new NativePictures(new NativeArt(art.Assets), movie)", null,
            "the symbols and backgrounds of players' names laid out when a sign first asks for them, one task after the other with a maker " +
            "of their own (NativePictures.Alone: no texture is asked for): reads the layouts as NativeWindowArt does and fills lists of " +
            "rectangles, no engine call; the bytes it took are counted in a concurrent queue, the main thread takes the pictures from the " +
            "task and gives them their textures"),
        new("ui/native/NativePictures.Later.cs", "ShapesOf(t.Result.Pictures)", null,
            "behind the task that lays the pictures out: the outlines of a picture's clips made into meshes (ClipShapes.Of: Geometry2D's triangles, RenderingServer meshes nothing else knows " +
            "yet) between EngineCalls.Enter and Leave, which the quit waits for; none are made once the quit has closed the calls, and the main " +
            "thread takes them from the task"),
        new("ui/native/NativePictures.Later.cs", "ShapesOf(pictures)", null,
            "the outlines of a picture's clips made into meshes (ClipShapes.Of: Geometry2D's triangles, RenderingServer meshes nothing else knows " +
            "yet) between EngineCalls.Enter and Leave, which the quit waits for; none are made once the quit has closed the calls, and the main " +
            "thread takes them from the task"),
        new("ui/native/ClipShapes.cs", "Of(picture)", null,
            "the outlines of a picture's clips made into meshes (ClipShapes.Of: Geometry2D's triangles, RenderingServer meshes nothing else knows " +
            "yet) between EngineCalls.Enter and Leave, which the quit waits for; none are made once the quit has closed the calls, and the main " +
            "thread takes them from the task"),
        new("tests/EmoticonShapesCheck.cs", "ClipShapes.Of(p)", null,
            "the outlines of a picture's clips made into meshes (ClipShapes.Of: Geometry2D's triangles, RenderingServer meshes nothing else knows " +
            "yet) between EngineCalls.Enter and Leave, which the quit waits for; none are made once the quit has closed the calls, and the check " +
            "waits for the task"),
        new("tests/EmoticonShapesCheck.cs", "ClipShapes.Of(all[n])", null,
            "the same check's case of a quit in the middle of it: four workers go on making them on purpose, each picture between " +
            "EngineCalls.Enter and Leave, and make none once the quit has closed the calls"),
        new("ui/native/NativePictures.Later.cs", "UiAssets.WaitRead(r)", null,
            "waits for the atlases of those pictures, which the shared readers read (a wait on their gate), no engine call; the textures are " +
            "made on the main thread"),
        new("ui/native/PhoneArt.cs", "Task.Run(() => new PhoneArt(assets, m, names)", null,
            "the phone windows' frames and icons made larger before the first open: reads the layouts as NativeWindowArt does and the atlas " +
            "pages from the pack set, scales them in its own byte arrays; each Image it makes for that is built, used and disposed under " +
            "EngineCalls.Gate while the quit has not closed it (Gated; the work ends there otherwise); the textures are made on the main " +
            "thread when a frame or an icon is first drawn (Stretched.Texture, Icon)"),
        new("tests/LampHeadCheck.cs", "() => new FlatLibrary(packs), (x, _, lib) =>", null,
            "a check's search for the maps with the most lamps: FieldMap, AssetIndex and NightGlow.LampModel (Ms2.Formats, PackSet reads, a " +
            "library per worker), the finds in a concurrent bag; no engine, nothing printed"),
        new("tests/ShaderCompileCheck.cs", "Thread.Sleep((int)((LimitSeconds + 60) * 1000))", null,
            "the shader compile check scene's watchdog: sleeps past the scene's own time limit, then ends the process if the scene has not finished; no engine call"),
        new("tests/ShaderCompileCheck.cs", "Thread.Sleep(20000)", null,
            "the shader compile check scene's exit timer: ends the process 20 s after the scene's quit if the engine's own shutdown stalls; no engine call"),
        new("tests/ShaderCompileCheck.cs", "Task.Run(() => c.Record(\"worker error\"))", null,
            "the shader compile check scene's self-check: logs a made-up error from a pool thread into its own error log (a list of strings under a lock) and waits for it; no engine call"),
        new("tests/ShaderCompileCheck.cs", "Task.Run(() => capture.Record(\"injected error (show)\"))", null,
            "the shader compile check scene's SHADERCHECK_INJECT=show hook (a test of the check itself): logs a made-up error from a pool thread into the scene's error log and waits for it; no engine call"),
        new("tests/ShaderCompileCheck.cs", "Task.Run(() => capture.Record(\"injected error (late)\"))", null,
            "the shader compile check scene's SHADERCHECK_INJECT=late hook: the same, after the batch was judged; no engine call"),
        new("tests/ItemIdleCheck.cs", "if (mb.FindQuiet(Name) != plain)", null,
            "the item idle check's worker lookup scene (WorkerLookupKeepsOutOfEffectBuilds): the worker only calls ModelBuilder.FindQuiet " +
            "(FindTexture with no effect folder and no warning, then the static FindTexture over PackSet.FindByFileName under the " +
            "pack set's lock, Ms2.Formats: no GD, ProjectSettings, OS, server, deferred call or new engine object) and counts with " +
            "Interlocked/Volatile on a plain int array; the scene sets its stop flag and waits for the task before it goes on"),
        new("tests/ShopBannersAndDesignerCheck.cs", "Task.Run(Accept)", null,
            "the shop banner check's own loopback proxy: accepts connections and answers with picture bytes made on the main thread " +
            "before it starts (System.Net.Sockets, counters by Interlocked, no engine); it ends when the check stops its listener"),
        new("tests/UpdateCheckScene.cs", "Task.Run(Serve)", null,
            "the update check scene's own loopback release feed: answers each request with bytes made before it starts " +
            "(System.Net.Sockets, a volatile counter, no engine); it ends when the check stops its listener"),
        new("tests/PlayerFilesCheck.cs", "using var client = listener.AcceptTcpClient()", null,
            "the web answer check's own loopback server: it accepts one connection and writes the answer (System.Net.Sockets, no " +
            "engine), and the check waits for it before it goes on"),
        new("tests/RemoteGearChangeCheck.cs", "free.Wait()", null,
            "the gear change check: a thousand tasks that only wait, so that the pool is busy on purpose; the check lets them go " +
            "in its finally before it goes on"),
        new("tests/NativeEventsCheck.cs", "var xml = KfCompanionKeys.Load(packs, archive, KfCompanionKeys.XmlEntry(e))", null,
            "the animation event check scene's reading of the kfm and kf files: KfmFile, KfAnimation and KfCompanionKeys (Ms2.Formats, " +
            "PackSet reads), the key texts as plain objects in a concurrent bag; the clips and the engine's players are made on the main " +
            "thread afterwards"),
        new("tests/OptionsThreadsCheck.cs", "new Thread(() =>", null,
            "the options-threads check scene: reads the options from 8 threads on purpose and joins them before it quits"),
        new("tests/FieldMaterialFormCheck.cs", "GC.WaitForPendingFinalizers()", null,
            "the field material list check: the worker only collects and waits for the finalizers, so that unused material copies are " +
            "destroyed off the main thread while the main thread goes through the list (the case it checks); the scene waits for the " +
            "task in every round"),
        new("tests/NativePoseCheck.cs", "try { Model(packs, spec, e); }", null,
            "the poses' check: one model per worker, its files from PackSet reads (KfmFile, NifFile, ModelData, KfAnimation) and the " +
            "pose module's own model, clips and poses (plain memory of the module, no scene object); the main thread waits for all"),
        new("tests/NativeMeshCheck.cs", "ModelData.Load(NifFile.Load(spec, packs.Read(archive, batch.Span[i])))", null,
            "the mesh reader's check: 64 models at a time read by both readers (PackSet, NifFile, ModelData and the mesh module's " +
            "own geometry, no scene object); the main thread waits for them and makes the meshes itself"),
        new("tests/TextureUploadTurnsCheck.cs", "ModelBuilder.InTurn(0, _ => { began.Set()", null,
            "the upload turns' check: a worker that holds the turn on purpose (two events, no engine) while the main thread takes " +
            "its own; the scene joins it"),
        new("tests/TextureUploadTurnsCheck.cs", "each(i)", null,
            "the upload turns' check: threads that decode textures (ModelBuilder.DecodeOffThread, its Image and texture under " +
            "EngineCalls' gate as the effect preload's worker) and make meshes ahead (NativeMeshes.Ahead, as the npc preparation's " +
            "worker); the scene joins them all before it goes on, so none is left at the quit"),
        new("tests/UiAssetsShareCheck.cs", "new Ui.Native.NativeArt(new UiAssets(packs))).Symbol(movie", null,
            "the shared layout check: four readers on purpose at once, as NativeWindowArt's worker reads (UiAssets.ReadLayout under " +
            "its lock, LayoutSymbols; pack reads and JSON, no engine); the check waits for all four"),
        new("tests/OptionNativeCheck.cs", "copy.SavePng(path)", null,
            "the options window check: packs a picture into its file from a copy of the bytes that only the worker has; the check " +
            "waits for all of them before it quits, and one that could not be written fails it"),
        new("tests/EffectSameCheck.cs", "has[k] = sc.Meshes", null,
            "an effect file read into plain data (EffectScene) on a worker, its kinds of mesh kept as texts, a place of the array each"),
        new("tests/InstanceBudgetCheck.cs", "blocks.Add((Ms2.Formats.Model.EffectScene.Load", null,
            "an effect file read into plain data, its meshes counted by EffectInstance.DrawsSame, which reads fields only: the class, whose " +
            "start asks the engine for the renderer, is started on the main thread before"),
        new("tests/ClipKeysCheck.cs", "Kfm(packs, spec, w.Archive, w.Entry)", null,
            "the sweep's readers: PackSet reads, KfmFile, KfAnimation and ModelData (no engine), the curves of SampledClip, and " +
            "NativeClips.Read, whose calls into the pose module make no engine object; the clips it puts on an Animation are its own"),
        new("tests/WornMotionCheck.cs", "row.Descendants(\"slot\")", null,
            "which item models name a nif with controllers: PackSet reads, NifFile and KfAnimation.FromControllers, no engine"),
        new("tests/SortOrderCheck.cs", "NativeSort.Sphere(ids[i]", null,
            "the draw order's check: four tasks that give sort spheres on purpose while the renderer draws, as the client's workers " +
            "may (the renderer queues the call, and an instance that is gone is left out); awaited before the draws are freed, so none is " +
            "left at the quit"),
        new("tests/CharacterAlphaSortCheck.cs", "CharacterAlphaSort.SpheresOf(m, skin)", null,
            "the check of two bodies built side by side: eight threads ask for one mesh's spheres, which read the bind poses of a skin " +
            "nothing else holds (Skin.GetBindPose, no scene tree); joined before the check goes on, so none is left at the quit"),
        new("tests/RenderWaitsCheck.cs", "got = Names(s2)", null,
            "the check of the waits on the render thread: a worker asks a new shader's uniform list on purpose, as ShaderStore's does, " +
            "while the render thread is held; joined in the same statement"),
        new("tests/WrapperRaceCheck.cs", "body(n)", null,
            "the wrappers' race check: eight threads that make engine calls on purpose (a shader material's shader read back, one " +
            "shader file loaded), as the race between them is what it tests; Run joins every thread before the check goes on, so " +
            "none is left at the quit"),
        new("tests/WrapperRaceCheck.cs", "GC.Collect(); collections++", null,
            "the same check's collector, garbage collections only, no engine; joined before the check goes on"),
        new("scripts/AndroidFiles.cs", "work.GetConsumingEnumerable()", null,
            "the one thread that speaks to Android's Java classes through the engine's bridge (JavaClassWrapper): each piece of work, a " +
            "folder listed, a file opened or deleted, runs between EngineCalls.Enter and Leave, which the quit waits for, and none " +
            "begins once the quit has closed the engine calls (Ask); the copy itself reads by file descriptors, no engine"),
        new("scripts/AndroidFiles.cs", "TellMainThread(act)", null,
            "only the wait before a call on the main thread: the call itself is handed to the thread above (Tell), which asks for " +
            "nothing once the quit has closed the engine calls"),
        new("tests/WrapperRaceCheck.cs", "GC.Collect(0)", null,
            "the collector beside the same check's third part, garbage collections only, no engine; joined before the check goes on"),
    };

    // Work(p, ...) is EquipApplier's own start of a worker: what it is given is reviewed where it is called
    static readonly Regex Entry = new(
        @"Task\.Run\(|Task\.Factory\.StartNew\(|\.ContinueWith\(|new (System\.Threading\.)?Thread\(|ThreadPool\.\w*QueueUserWorkItem\(|" +
        @"Parallel\.(For|ForEach|Invoke)\w*\(|WorkerThreadPool\.\w+\(|\.ConfigureAwait\(false\)|new (System\.Threading\.)?Timer\(|(?<![\w.])Work\(p, ");

    static readonly Regex EngineCall = new(
        @"\b(GD|ProjectSettings|OS|Engine|ResourceLoader|RenderingServer|DisplayServer|AudioServer|PhysicsServer[23]D|Input|Time)\.\w+|" +
        @"CallDeferred|Callable\.From|EmitSignal|\bGetTree\(\)|new (Godot\.)?\w*(Texture\w*|Image|AudioStream\w*|Mesh|Material|Shader|Node\w*)\b");

    [Test]
    public void EveryWorkerThreadEntryIsReviewedAndMakesNoDirectEngineCall()
    {
        var game = GameDir();
        var found = new List<(string File, int Line, string Body)>();
        foreach (var path in Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(game, path).Replace(Path.DirectorySeparatorChar, '/');
            if (rel.StartsWith(".godot/", StringComparison.Ordinal) || rel.Contains("/obj/")) continue;
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            foreach (Match m in Entry.Matches(text))
                found.Add((rel, text[..m.Index].Count(c => c == '\n') + 1, Statement(text, m.Index)));
        }

        var problems = new List<string>();
        var used = new HashSet<Site>();
        foreach (var (file, line, body) in found)
        {
            var sites = Reviewed.Where(s => s.File == file && body.Contains(s.Key, StringComparison.Ordinal)).ToList();
            if (sites.Count != 1)
            {
                problems.Add($"game/{file}:{line}: {(sites.Count == 0 ? "a worker-thread entry not in the reviewed table" : "matches several table rows")}");
                continue;
            }
            var site = sites[0];
            used.Add(site);
            if (site.Gate != null)
            {
                if (!body.Contains($"lock ({site.Gate})", StringComparison.Ordinal))
                    problems.Add($"game/{file}:{line}: the engine calls are not under lock ({site.Gate})");
            }
            else if (EngineCall.Match(body) is { Success: true } call)
                problems.Add($"game/{file}:{line}: a direct engine call on the worker: {call.Value}");
        }
        foreach (var s in Reviewed.Where(s => !used.Contains(s)))
            problems.Add($"game/{s.File}: the table row \"{s.Key.Split('\n')[0]}\" matches no entry (removed or changed: update the table)");

        Assert.That(found, Has.Count.EqualTo(Reviewed.Length), string.Join("\n", problems));
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    /// <summary>What asks which thread it is on may run on a worker, after the quit too: it asks EngineCalls.OnMainThread, not the engine.</summary>
    [Test]
    public void NoCodeAsksTheEngineWhichThreadItIsOn()
    {
        var game = GameDir();
        var asks = Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(game, f).StartsWith(".godot", StringComparison.Ordinal))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\bOS\.Get(ThreadCallerId|MainThreadId)\b"))
            .Select(f => Path.GetRelativePath(game, f)).ToList();
        Assert.That(asks, Is.Empty);
    }

    /// <summary>The tables that follow the string language are read on a worker (LanguageTable, whose Task.Run stands in src): their
    /// loads make no engine call and read no option (the language is their argument).</summary>
    [Test]
    public void TheLanguageTablesLoadsMakeNoDirectEngineCall()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "scripts", "TextTables.cs")).Replace("\r\n", "\n");
        var loads = Regex.Matches(text, @"readonly LanguageTable<\w+> (\w+) = new\(").Select(m => (Name: m.Groups[1].Value, Body: Statement(text, m.Index + m.Length - 1))).ToList();
        Assert.That(loads, Is.Not.Empty);
        Assert.That(loads, Has.Count.EqualTo(Regex.Count(text, @"static readonly LanguageTable<")));
        foreach (var (name, body) in loads)
        {
            Assert.That(EngineCall.Match(body).Value, Is.Empty, name);
            Assert.That(Regex.Match(body, @"\bGameOptions\.\w+|UiCode\.RootPath").Value, Is.Empty, name);
        }
    }

    /// <summary>The statement from the entry to the close of its argument list (comments and string contents skipped for the count).</summary>
    static string Statement(string text, int at)
    {
        int open = text.IndexOf('(', at);
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { i = text.IndexOf('\n', i); if (i < 0) break; continue; }
            if (c == '"' || c == '\'')
            {
                for (i++; i < text.Length && text[i] != c; i++) if (text[i] == '\\') i++;
                continue;
            }
            if (c == '(') depth++;
            else if (c == ')' && --depth == 0) return text[at..(i + 1)];
        }
        return text[at..];
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null!;
    }
}
