using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/offscreen_animation.tscn) of world/OffscreenAnimation, the gate that stops field npc, actor and
/// prop animation players while nothing they move can be seen.
/// <list type="bullet">
/// <item>The reach: on 02000001 (Tria) every npc and actor the field places is registered, and over 33 poses of the sequence it
/// plays (its rest pose when it plays none) no vertex of its meshes, skinned or rigid, lies further from its model node than
/// the reach the gate tests with (OffscreenAnimation.Reach, a tenth wider; the frustum margin not counted).</item>
/// <item>The catch-up: two of those npcs with a twin each that is not registered, all started on the same frame: one out of
/// the camera's view, one in view but hidden. Both stop; when the camera turns to the first and the second is shown, both
/// run again from the pose their twin has on that frame (play position and every bone's pose).</item>
/// <item>A sequence change while stopped: an out-of-view npc and its unregistered twin both start a new sequence on the same
/// frame; when the camera turns to it, it shows its twin's pose (a started sequence's first frame takes no time).</item>
/// <item>The sun: a caster out of view whose shadow can fall into it keeps running; the same model with its shadow off, and
/// a caster whose shadow falls away from the view, stop.</item>
/// <item>Only pose players stop: a player holding a method track and a player with a listener on its finished signal are not
/// registered, and a registered player that is given a sequence with a method track runs every frame from then on.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class OffscreenAnimationCheck : Node3D
{
    const int FieldId = 2000001;
    const int Samples = 32;
    readonly List<string> fails = new();
    static readonly Vector3 Base = new(0, 20000, 0);

    OffscreenAnimation gate;
    Camera3D cam;
    AnimationPlayer outA, hiddenE, control, shadowC, shadowOffC, awayD, changed, changedTwin;
    Node3D hiddenRoot;
    int frame;

    public override void _Ready()
    {
        ProcessPriority = int.MaxValue;   // after the players; the gate (a child) comes after this node in the same priority
        try { Build(); }
        catch (Exception e) { fails.Add(e.ToString()); gate = null; }
        if (gate == null) Finish();   // no scene to run: report now; otherwise the frames below add theirs
    }

    void Build()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var fd = FieldData.FindById(packs, FieldId) ?? throw new InvalidOperationException($"no field {FieldId}");
        var map = FieldMap.Load(packs, new FlatLibrary(packs), fd.XBlock);
        var people = new Node3D { Name = "Characters" };
        AddChild(people);
        var placed = new OffscreenAnimation();   // not in the tree: only registers
        var fnpcs = new FieldNpcs(packs, AssetIndex.For(packs), builder) { Gate = placed };
        fnpcs.PlaceActors(people, map);
        fnpcs.SpawnNpcs(people, map, new NpcTable(packs), FieldId);

        // the reach
        int players = 0, posed = 0;
        double worst = 0;
        string worstName = "";
        var bodies = new List<(Node3D root, AnimationPlayer player)>();
        for (int i = 0; i < people.GetChildCount(); i++)
        {
            if (people.GetChild(i) is not Node3D root || root.GetNodeOrNull<AnimationPlayer>("Body/Model/AnimationPlayer") is not { } player) continue;
            if (!placed.Has(player)) { fails.Add($"{root.Name}: not registered"); continue; }
            players++;
            var space = root.GetNode<Node3D>("Body/Model");
            float bound = placed.RadiusOf(player) - OffscreenAnimation.Margin;
            var anim = player.CurrentAnimation.IsEmpty ? null : player.GetAnimation(player.CurrentAnimation);
            double far = 0;
            int n = anim == null ? 0 : Samples;
            for (int k = 0; k <= n; k++)
            {
                if (anim != null) player.Seek(anim.Length * k / Samples, true);
                far = Math.Max(far, Furthest(space));
                posed++;
            }
            if (anim != null) player.Seek(0, true);
            if (far > bound) fails.Add($"{root.Name}: a vertex {far:0.0} from its model node, past the reach {bound:0.0}");
            if (bound > 0 && far / bound > worst) { worst = far / bound; worstName = root.Name; }
            if (anim != null && anim.Length > 0.5f && space.FindChildren("*", nameof(Skeleton3D), true, false).Count > 0) bodies.Add((root, player));
        }
        GD.Print($"offscreen animation check: {players} players on {fd.XBlock}, {posed} poses; furthest vertex {worst:P1} of the reach ({worstName})");
        if (players < 20) fails.Add($"{players} players registered on {fd.XBlock}");
        if (bodies.Count < 2) { fails.Add("fewer than 2 npcs with an idle sequence"); return; }

        // the scene: a camera looking straight down at Base from 1000 above, a sun whose light travels +x and down
        cam = new Camera3D { Fov = 60, Far = 4000, Position = Base + new Vector3(0, 1000, 0), Rotation = new Vector3(-Mathf.Pi / 2, 0, 0) };
        AddChild(cam);
        cam.MakeCurrent();
        var sun = new DirectionalLight3D { ShadowEnabled = true, DirectionalShadowMaxDistance = 4000 };
        sun.Transform = new Transform3D(Basis.LookingAt(new Vector3(0.8f, -0.6f, 0), Vector3.Forward), Vector3.Zero);
        AddChild(sun);
        gate = new OffscreenAnimation { Sun = sun };

        var (src, _) = bodies[0];
        AnimationPlayer Twin(Node3D from, Vector3 at, bool? casts, out Node3D root)
        {
            root = (Node3D)from.Duplicate();
            root.Position = at;
            AddChild(root);
            if (casts is bool c)
                foreach (var g in root.FindChildren("*", nameof(GeometryInstance3D), true, false))
                    ((GeometryInstance3D)g).CastShadow = c ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            var p = root.GetNode<AnimationPlayer>("Body/Model/AnimationPlayer");
            p.Play("idle");
            p.Seek(0, true);
            return p;
        }
        float reach = placed.RadiusOf(src.GetNode<AnimationPlayer>("Body/Model/AnimationPlayer")) - OffscreenAnimation.Margin;
        void Register(AnimationPlayer p) => gate.Add(p, p.GetParent<Node3D>(), reach / 1.1f);

        control = Twin(src, Base + new Vector3(-3000, 0, 3000), null, out _);
        outA = Twin(src, Base + new Vector3(3000, 500, 0), false, out _);
        hiddenE = Twin(src, Base + new Vector3(3000, 500, 0), false, out hiddenRoot);
        hiddenRoot.Visible = false;
        shadowC = Twin(src, Base + new Vector3(-1300, 900, 0), true, out _);
        shadowOffC = Twin(src, Base + new Vector3(-1300, 900, 0), false, out _);
        awayD = Twin(src, Base + new Vector3(2500, 0, 2500), true, out _);
        changedTwin = Twin(src, Base + new Vector3(-3000, 0, -3000), null, out _);
        changed = Twin(src, Base + new Vector3(3000, 500, 0), false, out _);
        foreach (var p in new[] { outA, hiddenE, shadowC, shadowOffC, awayD, changed }) Register(p);
        // the new sequence: a copy of the idle (it starts from its first frame), in a library of each player's own
        var again = (Godot.Animation)changed.GetAnimation("idle").Duplicate();
        foreach (var p in new[] { changed, changedTwin })
        {
            var lib = new AnimationLibrary();
            lib.AddAnimation("again", again);
            p.AddAnimationLibrary("seq", lib);
        }
        // the change comes before the players run, as a live trigger packet does (the session processes before the field)
        AddChild(new BeforePlayers { Run = ChangeSequence });

        // only pose players stop
        var method = new Godot.Animation { Length = 1 };
        int mt = method.AddTrack(Godot.Animation.TrackType.Method);
        method.TrackSetPath(mt, new NodePath("."));
        method.TrackInsertKey(mt, 0.5, new Godot.Collections.Dictionary { ["method"] = "get_name", ["args"] = new Godot.Collections.Array() });
        var withMethod = Twin(src, Base + new Vector3(0, 0, 3000), null, out _);
        var own = new AnimationLibrary();   // its own library: the twins share the source's
        own.AddAnimation("cue", method);
        withMethod.AddAnimationLibrary("extra", own);
        Register(withMethod);
        if (gate.Has(withMethod)) fails.Add("a player holding a method track is registered");
        var listened = Twin(src, Base + new Vector3(0, 0, 3000), null, out _);
        listened.AnimationFinished += _ => { };
        Register(listened);
        if (gate.Has(listened)) fails.Add("a player with a finished listener is registered");
        if (gate.Count != 6) fails.Add($"{gate.Count} players registered, not 6");
        AddChild(gate);
        if (players > 0) GD.Print($"offscreen animation check: twins of {src.Name}, reach {reach:0.0}");
    }

    /// <summary>The furthest vertex of the meshes under <paramref name="space"/> from its origin, in its units, as drawn now.</summary>
    static double Furthest(Node3D space)
    {
        var inv = space.GlobalTransform.AffineInverse();
        double far = 0;
        foreach (var n in space.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mi = (MeshInstance3D)n;
            if (mi.Mesh == null || (mi.Mesh is ArrayMesh am && am.GetBlendShapeCount() > 0)) continue;   // morphs: the reach takes their targets' box
            var skel = mi.Skin != null ? mi.GetNodeOrNull<Skeleton3D>(mi.Skeleton) : null;
            Transform3D[] binds = null;
            if (skel != null)
            {
                binds = new Transform3D[mi.Skin.GetBindCount()];
                for (int b = 0; b < binds.Length; b++)
                {
                    int bone = mi.Skin.GetBindBone(b);
                    if (bone < 0) bone = skel.FindBone(mi.Skin.GetBindName(b));
                    binds[b] = skel.GlobalTransform * (bone >= 0 ? skel.GetBoneGlobalPose(bone) : Transform3D.Identity) * mi.Skin.GetBindPose(b);
                }
            }
            var world = mi.GlobalTransform;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var arrays = mi.Mesh.SurfaceGetArrays(s);
                var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int[] bones = binds != null ? arrays[(int)Mesh.ArrayType.Bones].AsInt32Array() : null;
                float[] weights = binds != null ? arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array() : null;
                int per = bones != null && verts.Length > 0 ? bones.Length / verts.Length : 0;
                for (int v = 0; v < verts.Length; v++)
                {
                    Vector3 p;
                    if (per > 0)
                    {
                        p = Vector3.Zero;
                        for (int j = 0; j < per; j++)
                        {
                            float w = weights[v * per + j];
                            if (w != 0) p += w * (binds[bones[v * per + j]] * verts[v]);
                        }
                    }
                    else p = world * verts[v];
                    far = Math.Max(far, (inv * p).Length());
                }
            }
        }
        return far;
    }

    public override void _Process(double delta)
    {
        if (gate == null) return;
        frame++;
        if (frame == 40)
        {
            Expect(outA, true, "out of view");
            Expect(hiddenE, true, "in view, hidden");
            Expect(awayD, true, "a caster whose shadow falls away from the view");
            Expect(shadowOffC, true, "out of view, its shadow off");
            Expect(shadowC, false, "a caster whose shadow can fall into the view");
            // the camera turns to the first, the second is shown: the gate (after this node) runs them again this frame
            cam.Position = outA.GetParent<Node3D>().GlobalPosition + new Vector3(0, 1000, 0);
            hiddenRoot.Visible = true;
        }
        else if (frame == 41)
        {
            Expect(outA, false, "in view after the turn");
            Expect(hiddenE, false, "shown");
            Same(outA, "the player back in view");
            Same(hiddenE, "the player shown again");
            Expect(changed, false, "in view after the turn, its sequence changed");
            Same(changed, changedTwin, "the player whose sequence changed while stopped");
            // a clip's tracks are read once, however often it is played
            using (var alpha = new Godot.Animation { Length = 1 })
            {
                alpha.TrackSetPath(alpha.AddTrack(Godot.Animation.TrackType.Value), new NodePath($"Mesh:{ModelBuilder.SeqAlphaProperty}"));
                gate.Widen(awayD, 0, alpha);
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                for (int k = 0; k < 10; k++) gate.Widen(awayD, 0, alpha);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - b0;
                if (bytes > 0 || !gate.Has(awayD)) fails.Add($"a clip played again: {bytes} B in 10 plays, registered {gate.Has(awayD)}");
            }
            // a sequence with a method track takes a player out of the gate
            var method = new Godot.Animation { Length = 1 };
            method.AddTrack(Godot.Animation.TrackType.Method);
            gate.Widen(awayD, 0, method);
            if (gate.Has(awayD) || awayD.ProcessMode != ProcessModeEnum.Inherit) fails.Add("a player given a method track sequence still stops");
            GD.Print($"offscreen animation check: catch-up at frame {frame}, play position {outA.CurrentAnimationPosition:0.0000} of {control.CurrentAnimationLength:0.000}");
            Finish();
        }
    }

    /// <summary>On the 20th frame, as TriggerActor.PlayAnimation does: settle, play, tell the gate; the twin plays the same.</summary>
    void ChangeSequence(int n)
    {
        if (n != 20) return;
        Expect(changed, true, "out of view before its sequence changes");
        gate.Settle(changed);
        changed.Play("seq/again");
        gate.Played(changed);
        changedTwin.Play("seq/again");
    }

    /// <summary>Runs <see cref="Run"/> with its frame count each frame before the players (process priority -1).</summary>
    sealed partial class BeforePlayers : Node
    {
        public Action<int> Run;
        int n;
        public BeforePlayers() { ProcessPriority = -1; }
        public override void _Process(double delta) => Run?.Invoke(++n);
    }

    void Expect(AnimationPlayer p, bool paused, string what)
    {
        if (gate.IsPaused(p) != paused || (p.ProcessMode == ProcessModeEnum.Disabled) != paused)
            fails.Add($"{what}: {(paused ? "runs" : "stopped")} at frame {frame}, should be {(paused ? "stopped" : "running")}");
    }

    /// <summary>The player's play position and bone poses are the never-stopped twin's.</summary>
    void Same(AnimationPlayer p, string what) => Same(p, control, what);

    void Same(AnimationPlayer p, AnimationPlayer control, string what)
    {
        if (p.CurrentAnimation != control.CurrentAnimation) fails.Add($"{what}: plays {p.CurrentAnimation}, its twin {control.CurrentAnimation}");
        double dp = Math.Abs(p.CurrentAnimationPosition - control.CurrentAnimationPosition);
        if (dp > 1e-4) fails.Add($"{what}: play position {p.CurrentAnimationPosition:0.00000}, its twin {control.CurrentAnimationPosition:0.00000}");
        var a = p.GetParent().GetNodeOrNull<Skeleton3D>("Skeleton3D") ?? p.GetParent().FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().FirstOrDefault();
        var b = control.GetParent().GetNodeOrNull<Skeleton3D>("Skeleton3D") ?? control.GetParent().FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().FirstOrDefault();
        if (a == null || b == null) { fails.Add($"{what}: no skeleton"); return; }
        float worst = 0;
        for (int i = 0; i < a.GetBoneCount(); i++)
        {
            var x = a.GetBonePose(i); var y = b.GetBonePose(i);
            worst = Math.Max(worst, (x.Origin - y.Origin).Length());
            worst = Math.Max(worst, (x.Basis.X - y.Basis.X).Length() + (x.Basis.Y - y.Basis.Y).Length() + (x.Basis.Z - y.Basis.Z).Length());
        }
        if (worst > 1e-3f) fails.Add($"{what}: a bone pose differs from its twin's by {worst}");
    }

    sealed class Scene { public Vector3? At() => Vector3.Zero; }

    /// <summary>A field's contents with a player of theirs, which something else goes on holding (as a pool or a queued call does).</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    (WeakReference Scene, FieldContents Contents) Played(AnimationPlayer player, Node3D space)
    {
        var scene = new Scene();
        var contents = new FieldContents();
        contents.Animations.Focus = scene.At;
        contents.Animations.Add(player, space, 10);
        if (!contents.Animations.Has(player)) fails.Add("the leaving field: its player is not registered");
        AddChild(contents);
        return (new WeakReference(scene), contents);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Leave((WeakReference Scene, FieldContents Contents) of) { of.Contents.GetParent().RemoveChild(of.Contents); of.Contents.Free(); }

    /// <summary>A field that has gone is let go though a player of it is still held: the character list stayed for the whole play.</summary>
    void Leaves()
    {
        var space = new Node3D();
        var player = new AnimationPlayer();
        space.AddChild(player);
        AddChild(space);
        var scene = LeftScene(player, space);
        for (int i = 0; i < 3 && scene.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        if (scene.IsAlive) fails.Add("the leaving field: its scene is held by a player that outlived it");
        GC.KeepAlive(player);
        space.QueueFree();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    WeakReference LeftScene(AnimationPlayer player, Node3D space)
    {
        var of = Played(player, space);
        Leave(of);
        return of.Scene;
    }

    void Finish()
    {
        try { Leaves(); } catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"offscreen animation check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
