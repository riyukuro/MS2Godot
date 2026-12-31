using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/texture_upload_turns.tscn, headless or in a window) of the textures and meshes workers hand to the renderer
/// (ModelBuilder.DecodeOffThread, FlipsOffThread; NativeMeshes.Ahead):
/// - never more than one worker at a time does so, whatever number of them decodes, so the renderer keeps one staging buffer for them;
/// - every texture and mesh still comes;
/// - the main thread does not wait while a worker has its turn.
/// It prints the time of <c>MS2_UPLOADS</c> textures (default 200) on eight threads and the renderer's memory after them.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class TextureUploadTurnsCheck : Node
{
    const int Threads = 8;

    public override async void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        if (!NativeMeshes.On) fails.Add("the engine's own mesh reader is off: workers make no textures");
        int count = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_UPLOADS"), out int n) ? n : 200;
        // spread over the whole archive: small and large ones
        var every = packs.List(ModelBuilder.TextureArchive).Where(static e => e.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).ToList();
        int step = Math.Max(1, every.Count / Math.Max(1, count));
        var names = every.Where((_, i) => i % step == 0).Take(count).ToList();
        if (names.Count < Threads) fails.Add($"only {names.Count} textures in the data");

        // each hand-over takes a while: workers that do not wait for each other are inside together
        ModelBuilder.UploadsAtOnce = 0;
        ModelBuilder.Uploading = static () => Thread.Sleep(2);
        var few = Decode(mb, names.Take(Threads * 4).ToList(), out _);
        ModelBuilder.Uploading = null;
        if (few.Any(static i => i == null)) fails.Add($"{few.Count(static i => i == null)} of {few.Count} textures did not come");
        if (ModelBuilder.UploadsAtOnce != 1) fails.Add($"{ModelBuilder.UploadsAtOnce} workers handed a texture to the renderer at the same time");
        foreach (var i in few) i?.Dispose();

        var nifs = packs.List(ModelBuilder.ModelArchive).Where(static e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).ToList();
        int far = Math.Max(1, nifs.Count / (Threads * 4));
        var models = nifs.Where((_, i) => i % far == 0).Select(e => mb.ReadModelOff(ModelBuilder.ModelArchive, e, [])).Where(static m => m != null).ToList();
        ModelBuilder.UploadsAtOnce = 0;
        int before = NativeMeshes.MadeAhead;
        ModelBuilder.Uploading = static () => Thread.Sleep(2);
        OnThreads(models.Count, i => NativeMeshes.Ahead(models[i]));
        ModelBuilder.Uploading = null;
        int meshes = NativeMeshes.MadeAhead - before;
        if (meshes < Threads) fails.Add($"only {meshes} meshes of {models.Count} models were made");
        if (ModelBuilder.UploadsAtOnce != 1) fails.Add($"{ModelBuilder.UploadsAtOnce} workers handed a mesh to the renderer at the same time");

        // a worker keeps its turn until the main thread has had its own, or for two seconds
        using var began = new ManualResetEventSlim();
        using var through = new ManualResetEventSlim();
        bool waited = false;
        var holder = new Thread(() => ModelBuilder.InTurn(0, _ => { began.Set(); return waited = !through.Wait(2000); }));
        holder.Start();
        began.Wait();
        ModelBuilder.InTurn(0, static x => x);
        through.Set();
        holder.Join();
        if (waited) fails.Add("the main thread waited for a worker's turn");

        var all = Decode(mb, names, out double ms);
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print($"texture_upload_turns: {all.Count} textures on {Threads} threads in {ms:0.0} ms, at once {ModelBuilder.UploadsAtOnce}, renderer memory {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) >> 10} KB");
        foreach (var i in all) i?.Dispose();
        foreach (var f in fails) GD.PrintErr("texture_upload_turns: FAIL " + f);
        if (fails.Count == 0) GD.Print("texture_upload_turns: ok");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static List<Image> Decode(ModelBuilder mb, List<string> names, out double ms)
    {
        var made = new Image[names.Count];
        long t0 = Stopwatch.GetTimestamp();
        OnThreads(names.Count, i => made[i] = mb.DecodeOffThread(ModelBuilder.TextureArchive, names[i], true));
        ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        return [.. made];
    }

    static void OnThreads(int count, Action<int> each)
    {
        int next = -1;
        var threads = Enumerable.Range(0, Threads).Select(_ => new Thread(() => { for (int i; (i = Interlocked.Increment(ref next)) < count;) each(i); })).ToList();
        foreach (var t in threads) t.Start();
        foreach (var t in threads) t.Join();
    }
}
