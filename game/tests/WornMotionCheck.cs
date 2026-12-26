using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Every rigid item whose nif moves its own meshes (a propeller, a ring, a cloud), worn on each body its assets are for and played
/// from the file's keys in the engine (<see cref="NativeClips"/>). At up to 41 times of the motion every carried mesh must stand
/// where the nodes over it put it by the C# reader's curves (<see cref="SampledClip.Motion"/>): within 1 unit, 1 degree and 0.01
/// of scale; a mesh no controller moves has no carrier. Prints the largest differences.
/// Headless; needs MS2_DATA and MS2_NIFXML. Quits with 0 when all hold, else 1.
/// </summary>
public partial class WornMotionCheck : Node3D
{
    public override async void _Ready()
    {
        var fails = new List<string>();
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails.Take(25)) GD.Print("FAIL " + f);
        GD.Print($"worn motion: {(fails.Count == 0 ? "OK" : $"FAILED ({fails.Count})")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>One item in one slot, with its item nifs that have controllers: the file, its self node, its gender (2: both).</summary>
    readonly record struct Case(int Id, EquipSlot Slot, List<(string Entry, string Self, string Gender)> Assets);

    async Task Run(List<string> fails)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var cases = Cases(packs);
        GD.Print($"worn motion: {cases.Count} items with a nif that has controllers");
        int bodies = 0, moved = 0, still = 0, frames = 0;
        double pos = 0, rot = 0, scale = 0;
        string posAt = "", rotAt = "", scaleAt = "";
        foreach (int gender in new[] { 0, 1 })
        {
            string dir = gender == 0 ? "male" : "female";
            var md = builder.LoadModel($"{dir}/{(gender == 0 ? "m_body.nif" : "f_body.nif")}");
            var v = builder.Build(md, dir);
            AddChild(v);
            var equip = new EquipApplier(packs, builder);
            equip.Apply(v, md, gender, new List<EquipItem>());
            var skel = v.GetNode<Skeleton3D>("Model/" + ModelBuilder.SkeletonName);
            foreach (var c in cases)
            {
                var assets = c.Assets.FindAll(a => a.Gender != (gender == 0 ? "1" : "0"));
                if (assets.Count == 0) continue;
                var item = new EquipItem { Id = c.Id, Uid = 9001, Slot = c.Slot };
                equip.Reapply(v, new[] { item });
                await Frame();
                var players = skel.FindChildren("motion", "AnimationPlayer", true, false).Cast<AnimationPlayer>().Where(p => !p.IsQueuedForDeletion()).ToList();
                // what the reader's curves give each mesh of that name: more than one with a name twice in the nifs
                var want = new Dictionary<string, List<Func<double, Transform3D>>>(StringComparer.Ordinal);
                foreach (var (entry, self, _) in assets)
                {
                    var im = builder.LoadModel("Resource/Model/Item", entry);
                    if (ModelBuilder.ControllersOf(im) is not { } kf) { fails.Add($"{c.Id} {entry}: no controllers"); continue; }
                    foreach (var m in im.Meshes)
                    {
                        if (m.Skinned) continue;
                        string name = m.FileName ?? m.Name;
                        if (!want.TryGetValue(name, out var l)) want[name] = l = new();
                        var motion = SampledClip.Motion(kf, im, m, self);
                        // a player stops at its own end, where a clip that repeats stands at its start again
                        bool repeats = ClipCache.LoopMode(kf.Cycle) == Animation.LoopModeEnum.Linear;
                        l.Add(motion == null ? null : t => motion(t < kf.Duration - 1e-4 ? t : repeats ? 0 : kf.Duration));
                    }
                }
                var times = new List<double>();
                if (players.Count > 0)
                {
                    double len = players.Max(p => p.GetAnimation(p.Autoplay).Length);
                    int n = Math.Max(2, (int)Math.Round(len * 30) + 1);
                    for (int f = 0; f < n; f += Math.Max(1, n / 40)) times.Add(len * f / (n - 1));
                    bodies++;
                }
                var got = new Dictionary<MeshInstance3D, List<Transform3D>>();
                foreach (double t in times)
                {
                    foreach (var p in players) { p.Play(p.Autoplay); p.Seek(Math.Min(t, p.CurrentAnimationLength), true); }
                    foreach (var m in skel.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
                        if (!m.IsQueuedForDeletion() && Carrier(m) is { } carrier)
                        {
                            var place = Transform3D.Identity;
                            for (Node n = m; n != carrier; n = n.GetParent()) place = ((Node3D)n).Transform * place;
                            if (!got.TryGetValue(m, out var l)) got[m] = l = new();
                            l.Add(place);
                        }
                }
                foreach (var m in skel.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
                {
                    if (m.IsQueuedForDeletion() || got.ContainsKey(m) || !want.TryGetValue(m.GetMeta("mesh", "").AsString(), out var l)) continue;
                    still++;
                    if (!l.Contains(null)) fails.Add($"{dir} {c.Id} {m.Name}: a controller moves it, but it stands still");
                }
                foreach (var (m, places) in got)
                {
                    moved++;
                    string who = $"{dir} {c.Id} {m.Name}";
                    var from = want.GetValueOrDefault(m.GetMeta("mesh", "").AsString())?.FindAll(x => x != null);
                    if (from is not { Count: > 0 }) { fails.Add($"{who}: carried, but no controller moves it"); continue; }
                    var best = from.Select(x => Off(places, times, x)).MinBy(o => o.Pos + o.Rot + 100 * o.Scale);
                    frames += places.Count;
                    if (best.Pos > pos) { pos = best.Pos; posAt = who; }
                    if (best.Rot > rot) { rot = best.Rot; rotAt = who; }
                    if (best.Scale > scale) { scale = best.Scale; scaleAt = who; }
                    if (!(best.Pos <= 1 && best.Rot <= 1 && best.Scale <= 0.01)) fails.Add($"{who}: {best.Pos:G4} units, {best.Rot:G4} degrees, {best.Scale:G4} scale");
                }
                equip.Reapply(v, Array.Empty<EquipItem>());
                await Frame();
            }
            v.QueueFree();
            await Frame();
        }
        GD.Print($"worn motion: {bodies} worn items with a motion, {moved} carried meshes, {still} still ones, {frames} places compared");
        GD.Print($"worn motion: largest difference {pos:G4} units ({posAt}), {rot:G4} degrees ({rotAt}), {scale:G4} scale ({scaleAt})");
        if (bodies < 5) fails.Add($"only {bodies} worn items with a motion");
    }

    /// <summary>The node a mesh's motion hangs under, null for a mesh that has none.</summary>
    static Node Carrier(Node n)
    {
        for (; n != null; n = n.GetParent()) if (n.Name.ToString().EndsWith("_motion")) return n;
        return null;
    }

    /// <summary>The largest differences over the times.</summary>
    static (double Pos, double Rot, double Scale) Off(List<Transform3D> got, List<double> times, Func<double, Transform3D> want)
    {
        double dp = 0, dr = 0, ds = 0;
        for (int i = 0; i < got.Count; i++)
        {
            Transform3D x = got[i], y = want(times[i]);
            bool gone = !y.IsFinite();      // a NaN key: nothing drawn, whatever the place
            if (gone) { ds = Math.Max(ds, x.Basis.Scale.Length()); continue; }
            dp = Math.Max(dp, x.Origin.DistanceTo(y.Origin));
            ds = Math.Max(ds, (x.Basis.Scale - y.Basis.Scale).Length());
            if (x.Basis.Determinant() == 0 || y.Basis.Determinant() == 0) continue;
            var d = x.Basis.Orthonormalized().GetRotationQuaternion().Inverse() * y.Basis.Orthonormalized().GetRotationQuaternion();
            dr = Math.Max(dr, Mathf.RadToDeg(2 * Math.Atan2(new Vector3(d.X, d.Y, d.Z).Length(), Math.Abs(d.W))));
        }
        return (dp, dr, ds);
    }

    static List<Case> Cases(PackSet packs)
    {
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var animated = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        bool Animated(string asset, out string entry)
        {
            entry = null;
            const string root = "data/resource/model/item/";
            string e = asset.Trim().Replace('\\', '/').ToLowerInvariant();
            if (!e.StartsWith(root) || !e.EndsWith(".nif") || !packs.Exists("Resource/Model/Item", e[root.Length..])) return false;
            entry = e[root.Length..];
            return animated.GetOrAdd(e, _ =>
            {
                try { return KfAnimation.FromControllers(Ms2.Formats.Nif.NifFile.Load(spec, packs.Read("Resource/Model/Item", e[root.Length..]))) != null; }
                catch (Exception x) when (x is System.IO.InvalidDataException or System.IO.EndOfStreamException) { return false; }
            });
        }
        var rows = new List<XElement>();
        for (int prefix = 100; prefix < 130; prefix++)      // worn gear; a weapon has its own nodes and no motion clip
        {
            var x = packs.Exists("Xml", $"itemmodel/{prefix}.xml") ? PackXml.Parse(packs.Read("Xml", $"itemmodel/{prefix}.xml")) : Ms2.Formats.World.PerFileTable.ItemModels(packs, prefix);
            if (x != null) rows.AddRange(x.Descendants("ItemModel"));
        }
        var found = new ConcurrentBag<Case>();
        Parallel.ForEach(rows, new ParallelOptions { MaxDegreeOfParallelism = 8 }, row =>
        {
            foreach (var slot in row.Descendants("slot"))
            {
                if (!Enum.TryParse<EquipSlot>((string)slot.Attribute("name"), out var s)) continue;
                var assets = new List<(string, string, string)>();
                foreach (var a in slot.Descendants("asset"))
                    if (Animated((string)a.Attribute("name") ?? "", out string entry))
                        assets.Add((entry, (string)a.Attribute("selfnode"), ((string)a.Attribute("gender") ?? "2").Trim()));
                if (assets.Count > 0) found.Add(new((int)row.Attribute("id"), s, assets));
            }
        });
        return found.DistinctBy(c => (c.Id, c.Slot)).OrderBy(c => c.Id).ThenBy(c => c.Slot).ToList();
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
}
