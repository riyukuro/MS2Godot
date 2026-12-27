using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;

namespace Ms2Godot;

/// <summary>
/// A field mount posed by the engine (<see cref="NativePoses"/>), as an npc's body is: it plays the client's keyframe files, its
/// AnimationPlayer stays the clock and plays the tracks that move no bone, and what reads a bone (the seat, a hold, an effect) gets
/// the pose drawn. A mount with nothing to pose, one of a dialog and every one in an engine without the module stay on the skeleton.
/// </summary>
public sealed partial class Mount
{
    /// <summary>Mounts built on the engine's poses and on the skeleton (for logs and checks).</summary>
    public static int PosedMounts, SkeletonMounts;

    BakedPlayer posed;
    /// <summary>The mount's sequences in the engine by their animation key: the kfm's id and the clip's loop.</summary>
    readonly Dictionary<string, (int Id, int Loop)> poseSeqs = new(StringComparer.Ordinal);
    string poseKey;
    float poseBlend, poseSpeed;
    bool poseDue;
    int skelChildren;
    /// <summary>What another player's mount throws and plays; the own one's is <see cref="Keys"/>'.</summary>
    internal KeyTrack Track;

    /// <summary>The engine poses the mount.</summary>
    public bool Posed => posed != null;

    /// <summary>The engine's form of a mount model, its nif's own controllers with it; null for none. No engine object: a worker may run it.</summary>
    static AnimBake LiveOf(PackSet packs, Ms2.Formats.Nif.NifSpec spec, string archive, string kfmEntry, KfmFile kfm, ModelData md)
    {
        if (!NativePoses.On || kfm == null || md.Bones.Count == 0) return null;
        var live = AnimBake.MakeLive(md, kfm.Root);
        if (live.Refused != null) return null;
        try { if (FreeControllers.Of(packs, spec, archive, kfmEntry[..kfmEntry.LastIndexOf('/')], KfmNif(kfmEntry, kfm), kfm, md) is { } free) live.SetFree(free); }
        catch (Exception e) { EngineCalls.Warn($"{kfmEntry} controllers: {e.Message}"); }
        return live;
    }

    /// <summary>The mount's nodes: its meshes in the engine's form where it has one, else the skeleton's with the nif's own controllers beside it.</summary>
    void BuildBody(string archive, string nifEntry)
    {
        var live = mb.Keeps || !NativePoses.On ? null : shared.LiveForm(packs, archive, kfmEntry);
        var place = live?.FinishLive(mb) == true ? NativePoses.Slot.Of(live.Live) : null;
        Visual = place != null ? mb.Build(shared.Md, "Mount", live.StandIns) : BuildVisual(mb, shared);
        Anim = Visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");   // perf-ok: once per mount
        Skeleton = Visual.GetNode<Skeleton3D>($"Model/{ModelBuilder.SkeletonName}");
        model = Visual.GetNodeOrNull<Node3D>("Model");   // perf-ok: once per mount
        if (place == null)
        {
            SkeletonMounts++;
            FreeControllers.PlayOn(Visual, packs, mb.Spec, archive, folder, nifEntry, kfm, md);   // the ugc jaguar's objects on their paths
            return;
        }
        PosedMounts++;
        posed = live.Apply(Visual, place);
        posed.Bind(Skeleton);
        skelChildren = Skeleton.GetChildCount();
        Visual.AddChild(new MountPose { Of = this, Name = "Pose" });
    }

    /// <summary>The sequence <paramref name="key"/> was played with a blend of <paramref name="blend"/> seconds of its player's time
    /// (after its AnimationPlayer's Play).</summary>
    internal void Begun(string key, float blend)
    {
        if (posed == null || key == null) return;
        poseKey = key; poseBlend = blend; poseDue = true;
        if (posed.Current == null) Follow();   // drawn in its first sequence from the first frame on
    }

    /// <summary>A posed mount's frame, after its AnimationPlayer's: the engine takes that player's clip, position and speed.</summary>
    internal void Follow()
    {
        double now = AnimClock.Now;
        if (poseKey != null && poseSeqs.TryGetValue(poseKey, out var seq))
        {
            posed.Follow(Anim, (Track ?? Keys.Track)?.State ?? default, seq.Id, seq.Loop, ref poseSpeed, now, poseDue ? poseBlend : 0f);
            poseDue = false;
        }
        if (!Visual.IsInsideTree()) return;
        var at = Visual.GlobalTransform;
        posed.Place(at.Origin, at.Basis.Column0.Length());
        if (posed.Bake.PosesSkeleton || Net.NpcLayer.Hung(Skeleton, skelChildren)) BakedPlayer.Pose(Skeleton);
    }

    static int LoopOf(Animation a) => a.LoopMode switch
    {
        Animation.LoopModeEnum.Linear => AnimBake.LoopRepeat,
        Animation.LoopModeEnum.Pingpong => AnimBake.LoopPingPong,
        _ => AnimBake.LoopHold,
    };

    /// <summary>A posed mount's step each frame, after the AnimationPlayers (0) and before what follows bones (1000).</summary>
    sealed partial class MountPose : Node
    {
        internal Mount Of;
        public override void _Ready() => ProcessPriority = 500;
        public override void _Process(double delta) { AnimClock.Tick(delta); Of.Follow(); }
        public override void _Notification(int what) { if (what == NotificationPredelete) Of?.posed?.Leave(); }
    }
}
