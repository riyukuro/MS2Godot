using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Net;

/// <summary>
/// The hits, splashes and projectile ends of other players whose files no play has read yet: the file goes to the head of the
/// field's effect preload (<see cref="EffectPreload.Urgent"/>: read, parsed and decoded on workers) and the effect plays a few
/// frames later, instead of being read in the frame of the hit (a ranger's splash nif alone took over 100 ms). These effects are
/// inserts nobody holds, so there is no handle: one that comes too late, or whose actor left, is not played.
/// </summary>
public sealed partial class CombatLayer
{
    /// <summary>The field's effect preload; null (a view, a check, a replayed gate run) plays every effect in the frame that asks.</summary>
    internal EffectPreload Preload;
    /// <summary>A hit's effect later than this after its hit is not played.</summary>
    internal static double LateMs = 500;
    /// <summary>The main thread's time a frame gives to the effects that waited (at least one a frame).</summary>
    const double LateBudgetMs = 1;
    /// <summary>Effects that waited for their files and played, and those that did not play.</summary>
    public int LatePlayed, LateDropped;

    readonly record struct Waiting(string Xml, Godot.Vector3 At, Basis Rotation, int Kind, Node3D Actor, EffectOpacityGroup Group, bool OwnerHidden, long Asked);
    readonly List<Waiting> waiting = new();
    public int LateWaiting => waiting.Count;

    /// <summary>Whether an effect waits for its files: another player's only, and not behind a loading screen, which waits for the preload itself.</summary>
    bool Waits(string xmlPath, Godot.Vector3 at, Basis rotation, int casterKind, Node3D actor, EffectOpacityGroup group, bool ownerHidden)
    {
        if (Preload is not { AtOnce: false } || casterKind != Ms2.Audio.SoundMusicEffectState.CasterOtherPc || World.FieldContents.CoverOpaque || Preload.Ready(xmlPath)) return false;
        Preload.Urgent(xmlPath, casterKind);
        waiting.Add(new Waiting(xmlPath, at, rotation, casterKind, actor, group, ownerHidden, Stopwatch.GetTimestamp()));
        return true;
    }

    /// <summary>Plays the waiting effects whose files are ready, in the order of their asks; one on an actor plays where the actor is now.</summary>
    void PlayWaiting()
    {
        if (waiting.Count == 0) return;
        long t0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < waiting.Count;)
        {
            var w = waiting[i];
            bool onActor = w.Actor is not null;
            if (onActor && (!GodotObject.IsInstanceValid(w.Actor) || w.Actor.IsQueuedForDeletion() || !w.Actor.IsInsideTree() || RemoteLayer.HasLeft(w.Actor))
                || Stopwatch.GetElapsedTime(w.Asked).TotalMilliseconds > LateMs)
            {
                waiting.RemoveAt(i);
                LateDropped++;
                continue;
            }
            if (!Preload.Ready(w.Xml)) { i++; continue; }
            waiting.RemoveAt(i);
            LatePlayed++;
            Play(w.Xml, onActor ? w.Actor.GlobalPosition : w.At, w.Rotation, w.Kind, w.Actor, false, w.Group, w.OwnerHidden);
            if (Stopwatch.GetElapsedTime(t0).TotalMilliseconds >= LateBudgetMs) return;
        }
    }
}
