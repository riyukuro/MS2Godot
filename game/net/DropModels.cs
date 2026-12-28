using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2Godot.Net;

/// <summary>
/// The models a dropped item can have (<see cref="ItemDropTable.Assets"/>: the mesos, the orbs and one per grade), read beside a field's load on
/// a worker, with their shaders ready, so that the first drop of a kind costs its frame no read, decode or compile. The
/// models are kept for the process, their pixels for the field that asked.
/// </summary>
internal sealed class DropModels
{
    static readonly string[] Archives = { "Resource/Model/Item", "Resource/Model/Effect", "Resource/Model/Map" };
    static readonly ConditionalWeakTable<PackSet, ConcurrentDictionary<string, ModelData>> read = new();

    readonly PackSet packs;
    readonly ModelBuilder builder;
    readonly ConcurrentDictionary<string, ModelData> models;
    readonly Task work;
    readonly List<(string Key, Image Pixels)> pixels = new();
    ItemDropTable table;

    /// <summary>The drop table, read by the worker.</summary>
    internal ItemDropTable Table { get { Finish(); return table ??= new ItemDropTable(packs); } }

    /// <summary>Starts the worker (main thread, at a field load's start).</summary>
    internal DropModels(PackSet packs, ModelBuilder builder)
    {
        this.packs = packs; this.builder = builder;
        models = read.GetValue(packs, static _ => new(StringComparer.OrdinalIgnoreCase));
        ModelBuilder.LoadShaderFiles();   // before the worker: Finish waits for it on this thread
        work = Task.Run(Read);
    }

    void Read()
    {
        table = new ItemDropTable(packs);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in table.Assets())
        {
            if (Of(asset) is not { } md) continue;
            ModelBuilder.TextureNames(md, names);
            ModelBuilder.ReadyShaders(md, plain: true, baked: false);
        }
        var keys = new HashSet<string>();
        foreach (var n in names)
        {
            if (builder.FindQuiet(n) is not { Entry: not null } at) continue;
            string key = ModelBuilder.TextureKey(at.Archive, at.Entry);
            if (keys.Add(key) && !NifCache.HasTexture(packs, key) && builder.DecodeOffThread(at.Archive, at.Entry, true) is { } img) pixels.Add((key, img));
        }
    }

    /// <summary>The model of an asset name, read on the first ask; null without one. Any thread.</summary>
    internal ModelData Of(string asset) => string.IsNullOrEmpty(asset) ? null : models.GetOrAdd(asset, static (asset, me) => me.Load(asset), this);

    ModelData Load(string asset)
    {
        string file = asset + ".nif", lower = file.ToLowerInvariant();
        foreach (var archive in Archives)
        {
            string entry = packs.Exists(archive, lower) ? lower : packs.FindByFileName(archive, file);
            if (entry == null) continue;
            var warnings = new List<string>();
            try
            {
                var md = builder.ReadModelOff(archive, entry, warnings);
                foreach (var w in warnings) EngineCalls.Warn(w);
                return md;
            }
            catch (Exception e) { EngineCalls.Warn($"drop model {asset}: {e.Message}"); }
        }
        return null;
    }

    bool finished;

    /// <summary>Waits for the worker and hands its pixels to the builder (main thread, behind the loading screen).</summary>
    internal void Finish()
    {
        if (finished) return;
        finished = true;
        try { work.Wait(); }
        catch (AggregateException e) { GD.PushWarning($"drop models: {e.InnerException?.Message}"); }
        foreach (var (key, img) in pixels) builder.Stage(key, img);
    }

    /// <summary>The pixels no texture took (another user of the texture was first) are let go.</summary>
    internal void Built()
    {
        foreach (var (key, _) in pixels) builder.Unstage(key)?.Dispose();
        pixels.Clear();
    }
}
