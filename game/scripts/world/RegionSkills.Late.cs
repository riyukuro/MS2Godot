using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.World;

/// <summary>
/// Effects on other players whose files no play has read yet: the file goes to the head of the field's effect preload (its parts,
/// scenes and pixels read on workers, <see cref="EffectPreload.Urgent"/>) and the effect starts a few frames later, instead of being
/// read and decoded in the frame that asks (a flight effect's nif alone took 50-250 ms). Its handle is the caller's at once; what is
/// asked of it meanwhile (hidden, faded, let go) holds when it starts.
/// </summary>
public partial class RegionSkills
{
    /// <summary>The field's effect preload, once it is made; null (a view, a check, a replayed gate run) plays every effect in the frame that asks.</summary>
    internal EffectPreload Preload;
    /// <summary>An effect let go of before it started is not started later than this after its ask: a hit's flash long after the hit.</summary>
    internal static double LateMs = 500;
    /// <summary>The main thread's time a frame gives to starting waiting effects (at least one a frame).</summary>
    const double LateBudgetMs = 1;
    /// <summary>Effects that waited for their files, and those of them that never started.</summary>
    public int LateStarted, LateDropped;

    enum Let { Kept, Released, ReleasedFromState, Stopped }

    sealed class Waiting
    {
        public int Handle, Kind;
        public string Effect;
        public Node3D Actor;
        public bool NoCull, OwnerHidden, Hidden;
        public EffectOpacityGroup Group;
        public Let Let;
        public long Asked;
    }

    readonly List<Waiting> waiting = new();
    public int LateWaiting => waiting.Count;

    Waiting WaitingOf(int handle)
    {
        for (int i = 0; i < waiting.Count; i++) if (waiting[i].Handle == handle && waiting[i].Let == Let.Kept) return waiting[i];
        return null;
    }

    /// <summary>Whether an effect waits for its files (<see cref="Preload"/>): not behind a loading screen, which waits for the preload itself.</summary>
    bool Waits(string effect, int kind)
    {
        if (Preload is not { AtOnce: false } || string.IsNullOrEmpty(effect) || FieldContents.CoverOpaque || Preload.Ready(effect)) return false;
        Preload.Urgent(effect, kind);
        return true;
    }

    int Wait(string effect, Node3D actor, int kind, bool noCull, bool ownerHidden, EffectOpacityGroup group)
    {
        int h = nextHandle++;
        waiting.Add(new Waiting { Handle = h, Effect = effect, Actor = actor, Kind = kind, NoCull = noCull, OwnerHidden = ownerHidden, Group = group, Asked = Stopwatch.GetTimestamp() });
        kept[h] = new List<Node3D>();
        keptOn[h] = actor;
        return h;
    }

    /// <summary>The caller lets a waiting effect go: its handle is gone, and it plays as let go when its files are there. False when the handle does not wait.</summary>
    bool LetGo(int handle, Let how)
    {
        if (waiting.Count == 0 || WaitingOf(handle) is not { } w) return false;
        w.Let = how;
        Forget(handle);
        return true;
    }

    void Forget(int handle)
    {
        kept.Remove(handle);
        keptOn.Remove(handle);
        keptOpacityOwners.Remove(handle);
    }

    /// <summary>Starts the waiting effects whose files are ready, in the order of their asks.</summary>
    void StartWaiting()
    {
        if (waiting.Count == 0) return;
        using var part = SpawnCost.In(SpawnCost.Part.Kept);
        long t0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < waiting.Count;)
        {
            var w = waiting[i];
            bool gone = !IsInstanceValid(w.Actor) || w.Actor.IsQueuedForDeletion() || RemoteLayer.HasLeft(w.Actor);
            bool late = w.Let != Let.Kept && Stopwatch.GetElapsedTime(w.Asked).TotalMilliseconds > LateMs;
            if (gone || late)
            {
                waiting.RemoveAt(i);
                if (w.Let == Let.Kept) Forget(w.Handle);
                LateDropped++;
                continue;
            }
            if (!w.Actor.IsInsideTree() || !Preload.Ready(w.Effect)) { i++; continue; }
            waiting.RemoveAt(i);
            Start(w);
            if (Stopwatch.GetElapsedTime(t0).TotalMilliseconds >= LateBudgetMs) return;
        }
    }

    void Start(Waiting w)
    {
        // stopped meanwhile: only a part that plays on after a stop shows (CNifEffect::vfunc_5's notForceStop)
        if (w.Let == Let.Stopped && !(table.Get(w.Effect)?.Exists(static p => NifEffectFade.SurvivesStop(p.NotForceStop, p.Loop)) ?? false)) { LateDropped++; return; }
        int h = w.Handle;
        var nodes = Play(w.Effect, Identity, true, h, w.Actor, w.Kind, noCull: w.NoCull, ownerHidden: w.OwnerHidden, opacityGroup: w.Group);
        if (nodes == null) { if (w.Let == Let.Kept) Forget(h); LateDropped++; return; }
        LateStarted++;
        kept[h] = nodes;
        keptOn[h] = w.Actor;
        if (w.Hidden) SetVisible(h, false);
        switch (w.Let)
        {
            case Let.Released: Release(h); break;
            case Let.ReleasedFromState: ReleaseFromState(h); break;
            case Let.Stopped: FadeOut(h, 0); break;
        }
    }

    /// <summary>The waiting effects on <paramref name="layer"/> or a node under it (null: all) never start.</summary>
    void DropWaiting(Node layer)
    {
        for (int i = waiting.Count - 1; i >= 0; i--)
        {
            var w = waiting[i];
            if (layer != null && IsInstanceValid(w.Actor) && w.Actor != layer && !layer.IsAncestorOf(w.Actor)) continue;
            waiting.RemoveAt(i);
            if (w.Let == Let.Kept) Forget(w.Handle);
            LateDropped++;
        }
    }
}
