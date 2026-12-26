using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/lamp_heads.tscn) of the lamp models' heads and sights (<see cref="FieldBuilder"/>.LampCentre),
/// which come with the model's read, on 02000001_tw_tria: no list of them is made ahead and no file is kept.
/// <list type="bullet">
/// <item>Without the prep's workers the main thread reads the 4 lamp models' heads (what the rest is compared with).</item>
/// <item>A first load takes all 4 from the workers, the main thread reads none, and its lamps (head, size, sight, turned by
/// each placement) are the same bit for bit.</item>
/// <item>A second load of the field reads none anywhere: the head stays with the model.</item>
/// <item>A field loaded without the day and night cycle and then with it (the option turned on) has its models without their
/// heads: the workers read them, the main thread none.</item>
/// <item>02020001, which places 7 auroras and 3 galaxy ribbons, takes none of them as a lamp (<see cref="NightLamps.IsCandidate"/>:
/// the effect runtime plays them), on the raster as under the path tracer.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class LampHeadCheck : Node
{
    const string XBlock = "02000001_tw_tria";
    const int TriaLampModels = 4;
    const string AuroraXBlock = "02020001_bf";
    const int AuroraEffects = 10;
    readonly List<string> fails = new();
    PackSet packs;
    Ms2.Formats.Nif.NifSpec spec;

    public override void _Ready()
    {
        try
        {
            packs = PackSet.Shared(Settings.DataDir);
            spec = ModelBuilder.SharedSpec(Settings.NifXml);
            var map = FieldMap.Load(packs, new FlatLibrary(packs), XBlock);

            NifCache.Clear();
            var here = Load("no workers", map, prep: false, cycle: true, prepped: 0, read: TriaLampModels);
            NifCache.Clear();
            var first = Load("first load", map, prep: true, cycle: true, prepped: TriaLampModels, read: 0);
            Same("first load", here, first);
            Same("second load", here, Load("second load", map, prep: true, cycle: true, prepped: 0, read: 0));
            NifCache.Clear();
            Load("without the cycle", map, prep: true, cycle: false, prepped: 0, read: 0);
            Same("the cycle turned on", here, Load("the cycle turned on", map, prep: true, cycle: true, prepped: TriaLampModels, read: 0));
            foreach (var l in here.Lamps.Where(l => l.Sight != null).DistinctBy(l => (l.Size, Show(l.Sight))))
                GD.Print($"LampHeadCheck: size {l.Size} at {l.Head}, sight [{Show(l.Sight)}]");

            // the models the effect runtime plays are no lamps
            var aurora = Load(AuroraXBlock, FieldMap.Load(packs, new FlatLibrary(packs), AuroraXBlock), prep: true, cycle: true, prepped: -1, read: 0);
            if (aurora.NightLampEffects != AuroraEffects) fails.Add($"{AuroraXBlock}: {aurora.NightLampEffects} effect models left out of the lamps, expected {AuroraEffects}");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        if (System.Environment.GetEnvironmentVariable("MS2_LAMP_COST") is { Length: > 0 } maps) Cost(int.TryParse(maps, out int most) ? MostLamps(most) : maps.Split(','));
        foreach (var f in fails) GD.PrintErr("LampHeadCheck FAIL: " + f);
        GD.Print(fails.Count == 0 ? "LampHeadCheck: OK" : $"LampHeadCheck: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The maps that place the most lamp models of different kinds, then the most lamps.</summary>
    string[] MostLamps(int count)
    {
        var assets = AssetIndex.For(packs);
        var found = new System.Collections.Concurrent.ConcurrentBag<(string Map, int Models, int Lamps)>();
        System.Threading.Tasks.Parallel.ForEach(packs.List(Ms2.Formats.World.XBlock.Archive).Where(x => x.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase)),
            () => new FlatLibrary(packs), (x, _, lib) =>
            {
                try
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(x);
                    var of = FieldMap.Load(packs, lib, name).Entities.Select(e => Ms2.Ui.FieldCollision.NifLlid(e) is { } id ? assets.Resolve(id) : default)
                        .Where(a => a.entry != null && NightGlow.LampModel(a.archive, a.entry)).Select(a => a.entry).ToList();
                    if (of.Count > 0) found.Add((name, of.Distinct().Count(), of.Count));
                }
                catch (Exception e) when (e is System.IO.IOException or FormatException or KeyNotFoundException or System.Xml.XmlException) { }
                return lib;
            }, _ => { });
        return found.OrderByDescending(f => f.Models).ThenByDescending(f => f.Lamps).ThenBy(f => f.Map).Take(count).Select(f => f.Map).ToArray();
    }

    /// <summary>MS2_LAMP_COST=map,map (or a number: the maps with the most lamps): what reading the heads adds to a field's load. Each map's models are read cold by the
    /// workers in turn with the cycle (the heads read) and without it (the same models, no heads), and the medians printed.</summary>
    void Cost(string[] maps)
    {
        foreach (var name in maps)
        {
            var map = FieldMap.Load(packs, new FlatLibrary(packs), name);
            var ms = new[] { new List<double>(), new List<double>() };
            int lamps = 0, heads = 0;
            for (int round = 0; round < 10; round++)
            {
                NifCache.Clear();
                var t = System.Diagnostics.Stopwatch.StartNew();
                var fb = Load(name, map, prep: true, cycle: round % 2 == 0, prepped: -1, read: 0, print: false);
                if (round > 1) ms[round % 2].Add(t.Elapsed.TotalMilliseconds);   // the first of each warms the files up
                if (round % 2 == 0) (lamps, heads) = (fb.Lamps.Count, fb.NightLampHeadsPrepped);
            }
            double Median(List<double> l) { l.Sort(); return (l[l.Count / 2] + l[(l.Count - 1) / 2]) / 2; }
            GD.Print($"LampHeadCheck: cost {name}: {lamps} lamps of {heads} models, {Median(ms[0]):0.0} ms with the heads, {Median(ms[1]):0.0} ms without");
        }
    }

    // a fresh field's lamps, its models from the process's cache or read; without the cycle the same pass as under the path
    // tracer, which loads the field's models too
    FieldBuilder Load(string what, FieldMap map, bool prep, bool cycle, int prepped, int read, bool print = true)
    {
        var builder = new ModelBuilder(spec, packs) { DayNight = cycle, TextureArchives = [.. FieldBuilder.FieldTextureArchives] };   // as BuildSteps sets them
        var fb = new FieldBuilder(packs, AssetIndex.For(packs), builder) { DayNight = cycle, Lights = FieldLightSet.Read(map.Entities) };
        if (prep) fb.StartPrep(map);
        foreach (var _ in fb.AddNightLamps(map.Entities, !cycle)) { }
        fb.EndPrep();
        fb.DropPrep();
        if (print) GD.Print($"LampHeadCheck: {what}: {fb.Lamps.Count} lamps, heads {fb.NightLampHeadsPrepped} from the workers, {fb.NightLampHeadReads} read on the main thread ({fb.NightLampHeadMs:0.0} ms), pass {fb.NightLampMs:0.0} ms, {fb.NightLampEffects} effect models left out");
        if ((prepped >= 0 && fb.NightLampHeadsPrepped != prepped) || fb.NightLampHeadReads != read)
            fails.Add($"{what}: heads {fb.NightLampHeadsPrepped} from the workers and {fb.NightLampHeadReads} read on the main thread, expected {prepped} and {read}");
        return fb;
    }

    void Same(string what, FieldBuilder a, FieldBuilder b)
    {
        if (a.Lamps.Count == 0 || a.Lamps.Count != b.Lamps.Count) { fails.Add($"{what}: {b.Lamps.Count} lamps, expected {a.Lamps.Count}"); return; }
        for (int i = 0; i < a.Lamps.Count; i++)
        {
            var (x, y) = (a.Lamps[i], b.Lamps[i]);
            if (x.Head != y.Head || BitConverter.SingleToInt32Bits(x.Size) != BitConverter.SingleToInt32Bits(y.Size) || !Same(x.Sight, y.Sight))
                fails.Add($"{what}: lamp {i}: {y.Head} {y.Size} [{Show(y.Sight)}], expected {x.Head} {x.Size} [{Show(x.Sight)}]");
        }
    }

    static bool Same(float[] a, float[] b) =>
        a == null || b == null ? a == b : a.Select(BitConverter.SingleToInt32Bits).SequenceEqual(b.Select(BitConverter.SingleToInt32Bits));

    static string Show(float[] s) => s == null ? "none" : string.Join(" ", s.Select(f => f.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
}
