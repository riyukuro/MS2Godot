using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// frame_share's --looks FILE [--looks-shots DIR]: at ten moments of the recorded stay (--every seconds apart, default 4) how each other player
/// in view looks, one line each: its object id, whether it is drawn, its height over the ground's origin, the clip it plays, its meshes with their surfaces.
/// Two builds that play the same stay are compared line by line. The end says how long the players took from their packet to their body.
/// --looks-shots writes the window beside it (a run that draws), seen from a camera over the thickest of the crowd.
/// </summary>
public partial class FrameShareCheck
{
    string looks, shots;
    double every = 4;
    int looked;
    readonly Dictionary<int, long> coming = new();
    readonly List<double> took = new();
    int goneUnseen;

    void Came(int id) => coming[id] = Stopwatch.GetTimestamp();
    void Went(int id) { if (coming.Remove(id)) goneUnseen++; }

    void Looks(double at)
    {
        if (looks == null) return;
        foreach (int id in coming.Keys.ToList())
            if (others.HasUser(id)) { took.Add(Stopwatch.GetElapsedTime(coming[id]).TotalMilliseconds); coming.Remove(id); }
        if (shots != null && looked < 10 && at > looked * every) AimAtCrowd();
        if (looked >= 10 || at < 1 + looked * every) return;
        looked++;
        using var to = new StreamWriter(looks, looked > 1);
        foreach (var s in others.ShownPcs.OrderBy(static s => s.ObjectId))
        {
            var root = others.NodeOf(s.ObjectId);
            if (root == null) { to.WriteLine($"{looked} {s.ObjectId} no node"); continue; }
            var meshes = root.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()
                .Where(static m => m.Mesh != null && !m.Name.ToString().Contains("_FA ")).Select(static m => $"{m.GetParent()?.GetParent()?.Name}/{m.GetParent()?.Name}/{m.Name}:{m.Mesh.GetSurfaceCount()}{(m.IsVisibleInTree() ? "" : "-")}").Order(StringComparer.Ordinal);
            var anim = root.FindChildren("AnimationPlayer", "AnimationPlayer", true, false).Cast<AnimationPlayer>().FirstOrDefault();
            to.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{looked} {s.ObjectId} {(root.IsVisibleInTree() ? "drawn" : "hidden")} y {root.GlobalPosition.Y / 100:0.0} plays {anim?.CurrentAnimation} | {string.Join(' ', meshes)}"));
        }
        if (shots != null) GetViewport().GetTexture().GetImage().SavePng(Path.Combine(shots, $"{looked:00}.png"));
    }

    Camera3D over;

    /// <summary>The camera of the pictures looks at the player with the most others within eight metres.</summary>
    void AimAtCrowd()
    {
        var at = others.ShownPcs.OrderBy(static s => s.ObjectId).Select(s => others.NodeOf(s.ObjectId)).Where(static n => n != null).Select(static n => n.GlobalPosition).ToList();
        if (at.Count == 0) return;
        var to = at.MaxBy(p => at.Count(q => q.DistanceTo(p) < 800));
        if (over == null) AddChild(over = new Camera3D { Fov = 45, Near = 10, Far = 30000 });
        over.LookAtFromPosition(to + new Vector3(0, 750, 1050), to + new Vector3(0, 80, 0));
        over.MakeCurrent();
    }

    void SayLooks()
    {
        if (looks == null) return;
        took.Sort();
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"frame share: {took.Count} players took {(took.Count > 0 ? took[took.Count / 2] : 0):0} ms from the packet to the body, 95 % {(took.Count > 0 ? took[took.Count * 95 / 100] : 0):0}, longest {(took.Count > 0 ? took[^1] : 0):0}; {goneUnseen} left before, {coming.Count} still wait"));
    }
}
