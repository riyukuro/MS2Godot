using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/drop_still.tscn) of the drops drawn with their model's own meshes: <see cref="ModelBuilder.BuildStill"/>
/// gives every model a drop can have the same meshes at the same places as <see cref="ModelBuilder.Build(ModelData, string)"/>, with
/// the same materials, layers, shadow casts, marks, glow and shadow twins and sort entries, and no node that moves nothing; and
/// <see cref="DropLayer"/> makes a pile of mesos without a skeleton or an animation player, while a pet's drop keeps the player
/// that runs its model's animations. Prints the nodes, time and bytes of both. Quits with 0 when all hold, else 1.
/// </summary>
public partial class DropStillCheck : Node3D
{
    const int Meso = 90000001, Pet = 60000001, First = 1000, Pile = 60;

    readonly List<string> fails = new();
    readonly List<(string Asset, ModelData Model, Node3D Whole, Node3D Still)> pairs = new();
    readonly Dictionary<ModelMesh, ArrayMesh> meshes = new();
    readonly Dictionary<ModelMesh, Material> glows = new();
    ModelBuilder builder;
    PackSet packs;
    int frame;

    static IEnumerable<Node> Tree(Node n) => n.GetChildren().SelectMany(Tree).Prepend(n);
    static IEnumerable<T> Under<T>(Node n) where T : Node => Tree(n).OfType<T>();
    static bool Moves(Node n) => n is Skeleton3D or BoneAttachment3D or AnimationPlayer;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        GlowPass.Wanted = true;
        FieldShadows.Begin(packs, 0);
        FieldShadows.ApplyLevel(packs, 2);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var models = new DropModels(packs, builder);
        foreach (var asset in models.Table.Assets().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (models.Of(asset) is not { } md) continue;
            var pair = (asset, md, builder.Build(md, "DropItemNIF", meshes, glows), builder.BuildStill(md, "DropItemNIF", meshes, glows));
            AddChild(pair.Item3);
            AddChild(pair.Item4);
            pairs.Add(pair);
        }
        models.Built();
    }

    public override void _Process(double delta)
    {
        if (++frame < 4) return;   // the bone attachments have followed their bones
        SetProcess(false);
        try { Compare(); Layer(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails.Take(40)) GD.PrintErr("drop still: " + f);
        GD.Print(fails.Count == 0 ? "drop still: OK" : $"drop still: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static string Marks(Node n) => string.Join(' ', n.GetMetaList().Select(k => $"{k}={(n.GetMeta(k) is var v && v.VariantType != Variant.Type.Object ? v.ToString() : v.AsGodotObject() is Resource r ? r.GetInstanceId().ToString() : v.AsGodotObject()?.GetType().Name)}").Order());

    /// <summary>All a mesh node draws by, without its place.</summary>
    static string Look(MeshInstance3D m) => $"{m.Mesh?.GetInstanceId()} {m.MaterialOverride?.GetInstanceId()} {m.Layers} {m.CastShadow} {m.Visible} {m.Transparency} {m.SortingOffset} {m.CustomAabb} {Marks(m)}";

    void Compare()
    {
        if (pairs.Count == 0) fails.Add("no drop model");
        var sorted = CharacterAlphaSort.Listed().Select(static kv => kv.Key.GetInstanceId()).ToHashSet();
        int whole = 0, still = 0, drawn = 0, skinned = 0, sorts = 0;
        float off = 0;
        foreach (var (asset, md, a, b) in pairs)
        {
            whole += Tree(a).Count(); still += Tree(b).Count();
            bool skin = md.Meshes.Any(static m => m.Skinned);
            if (skin) skinned++;
            else if (Tree(b).FirstOrDefault(Moves) is { } mover) fails.Add($"{asset}: a {mover.GetClass()} in the still model");
            var (ma, mb) = (Under<MeshInstance3D>(a).ToList(), Under<MeshInstance3D>(b).ToList());
            if (ma.Count != mb.Count) { fails.Add($"{asset}: {mb.Count} mesh nodes for {ma.Count}"); continue; }
            if (md.Meshes.Count > 0 && ma.Count == 0) fails.Add($"{asset}: no mesh node");
            for (int i = 0; i < ma.Count; i++)
            {
                drawn++;
                var (x, y) = (ma[i], mb[i]);
                if (Look(x) != Look(y)) fails.Add($"{asset} {x.Name}: {Look(y)} for {Look(x)}");
                if (sorted.Contains(x.GetInstanceId()) != sorted.Contains(y.GetInstanceId())) fails.Add($"{asset} {x.Name}: sorted by its bound in one build only");
                else if (sorted.Contains(x.GetInstanceId())) sorts++;
                var (p, q) = (x.GlobalTransform, y.GlobalTransform);
                float d = Mathf.Max((p.Origin - q.Origin).Length(), 100 * Mathf.Max((p.Basis.X - q.Basis.X).Length(), Mathf.Max((p.Basis.Y - q.Basis.Y).Length(), (p.Basis.Z - q.Basis.Z).Length())));
                off = Mathf.Max(off, d);
                if (!(d < 0.01f)) fails.Add($"{asset} {x.Name}: at {q} for {p}");   // a hundredth of a unit, the turn taken 100 units out
            }
            if (a.GetNodeOrNull("Model") == null) fails.Add($"{asset}: the whole build has no Model node");
        }
        GD.Print($"drop still: {pairs.Count} models ({skinned} with a skinned mesh, built whole), {drawn} mesh nodes, {sorts} sorted; {still} nodes for {whole}; furthest apart {off:0.000000}");
        foreach (var (what, make) in new (string, Func<ModelData, Node3D>)[] { ("whole", md => builder.Build(md, "DropItemNIF", meshes, glows)), ("still", md => builder.BuildStill(md, "DropItemNIF", meshes, glows)) })
        {
            var made = new List<Node3D>();
            long bytes = GC.GetAllocatedBytesForCurrentThread(), t = Stopwatch.GetTimestamp();
            for (int i = 0; i < 20; i++) foreach (var p in pairs) made.Add(make(p.Model));
            GD.Print($"drop still: {made.Count} {what} builds, {Stopwatch.GetElapsedTime(t).TotalMilliseconds * 1000 / made.Count:0.0} us and {(GC.GetAllocatedBytesForCurrentThread() - bytes) / made.Count} B each");
            foreach (var n in made) n.Free();
        }
    }

    /// <summary>The layer's own drops: piles of every amount and a pet.</summary>
    void Layer()
    {
        var field = new FieldStub(packs);
        AddChild(field);
        var layer = new DropLayer(field, builder, 1, static _ => true, static id => id == Pet, static _ => null);
        layer.SetProcess(false);
        for (int i = 0; i < Pile; i++)
            layer.Add(new FieldAddItem { ObjectId = First + i, ItemId = Meso, Amount = 1 << i % 24, Rarity = 1, OwnerType = 2, FixedThrow = true, Position = default });
        layer.Add(new FieldAddItem { ObjectId = First + Pile, ItemId = Pet, Amount = 1, Rarity = 1, OwnerType = 2, FixedThrow = true, Position = default });
        if (layer.Count != Pile + 1) { fails.Add($"{layer.Count} drops of {Pile + 1}: {layer.Skipped} skipped, {layer.NoModel} without a model"); return; }
        int nodes = 0, drawn = 0;
        for (int i = 0; i < Pile; i++)
        {
            var root = layer.GetNode($"Drop{First + i}");
            nodes += Tree(root).Count();
            drawn += Under<MeshInstance3D>(root).Count();
            if (Tree(root).FirstOrDefault(Moves) is { } mover) fails.Add($"mesos {1 << i % 24}: a {mover.GetClass()} in a drop that never moves");
        }
        if (drawn < Pile) fails.Add($"{drawn} mesh nodes in {Pile} meso drops");
        if (!Under<AnimationPlayer>(layer.GetNode($"Drop{First + Pile}")).Any()) fails.Add("a pet's drop has no animation player");
        GD.Print($"drop still: {Pile} meso drops of {nodes} nodes, {drawn} of them meshes");
    }
}
