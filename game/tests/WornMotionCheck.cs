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
/// Every rigid item whose nif moves its own meshes (a propeller, a ring, a cloud), worn on each body its assets are for, twice in
/// one run: with the file's keys in the engine (<see cref="NativeClips"/>) and with the motion the game samples. At each time the
/// sampled motion has a key, every mesh must stand at the same place under its attach node: within 1 unit, 1 degree and 0.01 of
/// scale. Prints the largest differences and how many meshes only the engine's way carries (controllers that hold one place).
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

    readonly record struct Case(int Id, EquipSlot Slot, bool Male, bool Female);

    async Task Run(List<string> fails)
    {
        if (!NativeClips.On) { fails.Add("the engine does not play the files' keys"); return; }
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var cases = Cases(packs);
        GD.Print($"worn motion: {cases.Count} items with a nif that has controllers");
        int bodies = 0, moved = 0, only = 0, frames = 0;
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
                if (!(gender == 0 ? c.Male : c.Female)) continue;
                var item = new EquipItem { Id = c.Id, Uid = 9001, Slot = c.Slot };
                async Task<Dictionary<string, List<Transform3D>>> Wear(bool sampled, List<double> times)
                {
                    NativeClips.Off = sampled;
                    try { equip.Reapply(v, new[] { item }); }
                    finally { NativeClips.Off = false; }
                    await Frame();
                    var players = skel.FindChildren("motion", "AnimationPlayer", true, false).Cast<AnimationPlayer>().Where(p => !p.IsQueuedForDeletion()).ToList();
                    var at = new Dictionary<string, List<Transform3D>>();
                    if (times.Count == 0 && players.Count > 0)
                    {
                        double len = players.Max(p => p.GetAnimation(p.Autoplay).Length);
                        int n = Math.Max(2, (int)Math.Round(len * 30) + 1);
                        for (int f = 0; f < n; f += Math.Max(1, n / 40)) times.Add(len * f / (n - 1));
                    }
                    foreach (double t in times)
                    {
                        foreach (var p in players) { p.Play(p.Autoplay); p.Seek(Math.Min(t, p.CurrentAnimationLength), true); }
                        foreach (var m in skel.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
                        {
                            if (m.IsQueuedForDeletion()) continue;
                            Node att = m, carrier = null;
                            while (att.GetParent() != skel && att.GetParent() is { } up) { if (att.Name.ToString().EndsWith("_motion")) carrier = att; att = up; }
                            if (att is not Node3D a || att == m) continue;
                            var place = Transform3D.Identity;
                            for (Node n = m; n != a; n = n.GetParent()) place = ((Node3D)n).Transform * place;
                            string key = $"{att.Name}/{m.Name}";
                            if (!at.TryGetValue(key, out var l)) at[key] = l = new();
                            l.Add(place);
                            if (carrier != null && t == times[0]) at.TryAdd("carried " + key, null);
                        }
                    }
                    equip.Reapply(v, Array.Empty<EquipItem>());
                    await Frame();
                    return at;
                }
                var times = new List<double>();
                var now = await Wear(false, times);
                if (times.Count == 0) continue;
                bodies++;
                var before = await Wear(true, times);
                foreach (var (key, l) in now)
                {
                    if (l == null) { moved++; if (!before.ContainsKey(key)) only++; continue; }
                    string who = $"{dir} {c.Id} {key}";
                    if (!before.TryGetValue(key, out var o) || o == null || o.Count != l.Count) { fails.Add($"{who}: drawn one way only"); continue; }
                    for (int i = 0; i < l.Count; i++)
                    {
                        frames++;
                        Transform3D x = l[i], y = o[i];
                        double dp = x.Origin.DistanceTo(y.Origin), ds = (x.Basis.Scale - y.Basis.Scale).Length();
                        bool gone = x.Basis.Scale.Length() < 1e-4 && y.Basis.Scale.Length() < 1e-4;
                        double dr = gone || x.Basis.Determinant() == 0 || y.Basis.Determinant() == 0 ? 0
                            : Mathf.RadToDeg(2 * Math.Acos(Math.Min(1.0, Math.Abs((double)x.Basis.Orthonormalized().GetRotationQuaternion().Dot(y.Basis.Orthonormalized().GetRotationQuaternion())))));
                        if (dp > pos) { pos = dp; posAt = $"{who} t {times[i]:F3}"; }
                        if (dr > rot) { rot = dr; rotAt = $"{who} t {times[i]:F3}"; }
                        if (ds > scale) { scale = ds; scaleAt = $"{who} t {times[i]:F3}"; }
                        if (!(dp <= 1 && dr <= 1 && ds <= 0.01)) { fails.Add($"{who} t {times[i]:F3}: {dp:G4} units, {dr:G4} degrees, {ds:G4} scale"); break; }
                    }
                }
                foreach (var key in before.Keys) if (!now.ContainsKey(key)) fails.Add($"{dir} {c.Id} {key}: only the sampled way has it");
            }
            v.QueueFree();
            await Frame();
        }
        GD.Print($"worn motion: {bodies} worn items with a motion, {moved} carried meshes ({only} only the engine's way), {frames} places compared");
        GD.Print($"worn motion: largest difference {pos:G4} units ({posAt}), {rot:G4} degrees ({rotAt}), {scale:G4} scale ({scaleAt})");
        if (bodies < 5) fails.Add($"only {bodies} worn items with a motion");
    }

    static List<Case> Cases(PackSet packs)
    {
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var animated = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        bool Animated(string asset)
        {
            const string root = "data/resource/model/item/";
            string e = asset.Trim().Replace('\\', '/').ToLowerInvariant();
            if (!e.StartsWith(root) || !e.EndsWith(".nif") || !packs.Exists("Resource/Model/Item", e[root.Length..])) return false;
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
                bool male = false, female = false;
                foreach (var a in slot.Descendants("asset"))
                    if (Animated((string)a.Attribute("name") ?? ""))
                    {
                        string g = ((string)a.Attribute("gender") ?? "2").Trim();
                        male |= g != "1"; female |= g != "0";
                    }
                if (male || female) found.Add(new((int)row.Attribute("id"), s, male, female));
            }
        });
        return found.Distinct().OrderBy(c => c.Id).ThenBy(c => c.Slot).ToList();
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
}
