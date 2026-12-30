using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Replay;

namespace Ms2Godot.Net;

/// <summary>
/// The body of a held player, made in pieces while nobody sees it: its new meshes one by one, the skeleton, each worn item, its items'
/// effects. A frame gives it what <see cref="ArrivalTime"/> has left; when the last piece is on, the player is shown whole
/// (<see cref="Spawn"/>, which makes the pieces that are missing when a packet asks for the player before). One body is made at a time:
/// the party's first, then the nearest. A player who leaves meanwhile leaves nothing behind.
/// </summary>
public sealed partial class RemoteLayer
{
    internal sealed class BodyWork
    {
        public EquipApplier.GearPrep Gear;
        public Ms2.Formats.Model.ModelData Model;
        public List<(string Key, ModelBuilder.ClipKeys Keys)> Clips;
        public Node3D Visual;
        public Ms2.Ui.Hud.PcItemUse.WornRule Rule;
        public Ms2.Ui.Hud.PcItemUse.Pc ItemUse;
        public List<EquipItem> Worn;
        public IEnumerator<bool> Steps;
        public bool Built;
    }

    /// <summary>Past this wait of a ready player for its turn, a frame gives the bodies twice the time: the last of a crowd comes little
    /// later than when each frame dressed a whole player.</summary>
    public const double TurnMs = 250;
    /// <summary>The most a frame gives the bodies, as a multiple of <see cref="DressMs"/>.</summary>
    const double ShareMost = 4;
    /// <summary>Checks: the pieces made, the most time one piece took and the bodies let go unfinished.</summary>
    public static int BodySteps, BodiesLetGo;
    public static double BodyStepMaxMs;
#if MS2_TESTHOOKS
    /// <summary>Of each player shown in play: the frames and the ms from its files being here to its being shown, when that was (a
    /// Stopwatch timestamp) and its object id.</summary>
    public static readonly List<(int Frames, double Ms, long Since, int ObjectId)> Turns = new();
    /// <summary>The workers are done with a held player's files (their steps go on while <see cref="GearPrepPaused"/> holds it).</summary>
    public bool FilesHere(int objectId) => heldUsers.TryGetValue(objectId, out var h) && gearPreps.TryGetValue(h.Add, out var p) && equip.Advance(p, false);
#endif

    /// <summary>Checks: each body is made in one go, one a frame when the time is spent (the rule before the pieces).</summary>
    public static bool BodiesWhole;

    /// <summary>Players fight each other here: who comes is dressed in one go, one a frame when the time is spent, and what others do
    /// shows in the frame of its packet (<see cref="EffectPreload.AtOnce"/>), as an enemy's does.</summary>
    bool duel;
    internal Func<bool> IsDuel;
    bool Whole => BodiesWhole || duel;
    bool DuelField() => LiveSession.Instance is { } live
        && (live.FieldMapType is 3 or 9 || live.GlobalSurvivalKind != 0 || live.OwnPvp.HasPoint || FieldPkMode() != 0
            || live.WaterGunInfos.Count > 0 || live.HasHideAndSeekRecords);
#if MS2_TESTHOOKS
    /// <summary>Checks: called before each piece of a body; what it throws is the piece's fault.</summary>
    internal Action<BodyWork> BodyStepping;
#endif

    /// <summary>The body <see cref="TakeHeld"/> hands to its add.</summary>
    BodyWork takenBody;
    int steps;             // this frame's pieces
    double frameShare;     // this frame's time for them
    double frameMs1, frameMs2;   // the last frame's length and the one's before
    bool readyInQueue;     // the queue brought a player whose files are here

    /// <summary>A long frame would be seen: no loading cover is up, and it is no replayed gate run.</summary>
    static bool Seen => !double.IsPositiveInfinity(DressMs) && !Ms2.Ui.FieldMoveCover.Up && !World.FieldContents.CoverUp;
    /// <summary>Bodies are made over several frames: in the frame's own drain, where a long one would be seen.</summary>
    bool Spreads => inFrame && Seen && !GearPrepOff;

    BodyWork StartBody(UserAddedEvent add)
    {
        var w = new BodyWork { Gear = TakeGear(add) };
        w.Steps = MakeBody(w, add.User);
        return w;
    }

    /// <summary>The next piece; false when the body is whole.</summary>
    bool StepBody(BodyWork w)
    {
        if (w.Built) return false;
        long t0 = Stopwatch.GetTimestamp();
        SpawnCost.Enter(SpawnCost.Part.Dress);
        try
        {
#if MS2_TESTHOOKS
            BodyStepping?.Invoke(w);
#endif
            if (w.Steps.MoveNext()) { BodySteps++; return true; }
        }
        finally
        {
            SpawnCost.Leave();
            BodyStepMaxMs = Math.Max(BodyStepMaxMs, Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }
        return !(w.Built = true);
    }

    IEnumerator<bool> MakeBody(BodyWork w, FieldAddUser u)
    {
        if (w.Gear != null) while (equip.WarmStep(w.Gear)) yield return true;
        byte gender = u.User.Gender;
        string dir = BodyDir(gender);
        bodies.TryGetValue(gender, out var body);
        var md = w.Model = body.md ?? equip.BodyOf(dir, BodyNif(gender), out w.Clips) ?? builder.LoadModel($"{dir}/{BodyNif(gender)}");
        if (!bodyMeshes.TryGetValue(gender, out var meshes))
        {
            bodyMeshes[gender] = meshes = new BuilderMeshes();
            ModelBuilder.ReadyLater(md, plain: true, baked: equip.Posed);   // the first of this gender: no worker may have read the body
        }
        foreach (var m in md.Meshes) if (builder.MakeMesh(m, meshes.For(builder))) yield return true;
        w.Visual = builder.Build(md, gender == 0 ? "Male" : "Female", meshes.For(builder));
        yield return true;
        w.Rule = RuleOf(u, out w.ItemUse);
        w.Worn = WornOf(u).ToList();   // perf-ok: once per player who comes into view
        var dress = equip.DressSteps(w.Visual, md, gender, w.Worn, u.Skin.Primary, u.Skin.Secondary, null, null, w.Rule);
        while (dress.MoveNext()) yield return true;
    }

    /// <summary>The body of an add that runs: the pieces missing are made now, and what the player's tab setting shows by now is on it.</summary>
    void FinishBody(BodyWork w, FieldAddUser u)
    {
        bool begun = w.Built || w.Visual != null;
        try { while (StepBody(w)) { } }
        catch { DropBody(w); throw; }
        if (!begun) return;
        var worn = WornOf(u).ToList();   // perf-ok: once per player who comes into view
        if (!worn.SequenceEqual(w.Worn)) equip.Reapply(w.Visual, worn);
    }

    /// <summary>A body whose player is not shown after all.</summary>
    void DropBody(BodyWork w)
    {
        if (w == null) return;
        w.Steps.Dispose();
        if (w.Visual != null && IsInstanceValid(w.Visual)) w.Visual.Free();   // it was never in the tree
        w.Visual = null;
        BodiesLetGo++;
        if (w.Gear != null) equip.Drop(w.Gear);
    }

    /// <summary>The held players whose files are here get the pieces of their bodies, each frame before the queue and after it when it
    /// brought one, as far as the frame's time goes; one whose body is whole is shown.</summary>
    void TakeReadyHeld()
    {
        readyInQueue = false;
        try
        {
            foreach (var h in heldUsers.Values) if (h.Body != null || GearReady(h.Add)) readyHeld.Add(h);
            if (readyHeld.Count == 0) return;
            if (readyHeld.Count > 1) SortReady();
            foreach (var h in readyHeld)
            {
                if (!heldUsers.TryGetValue(h.Add.User.ObjectId, out var cur) || cur != h) continue;   // a handler of one before took it
                if (!BodyDone(h)) break;
                TakeHeld(h, ready: true);
            }
        }
        finally { readyHeld.Clear(); }
    }

    /// <summary>The one being made, then the party's and those who fight, then the nearest; those as near as each other as they came.</summary>
    void SortReady()
    {
        var own = ViewerPosition;
        long now = Stopwatch.GetTimestamp();
        foreach (var h in readyHeld)
        {
            if (h.ReadySince == 0) { h.ReadySince = now; h.ReadyFrame = Engine.GetProcessFrames(); }
            h.Rank = h.Body != null ? 0 : h.Add.User.InBattle || IsPartyMember(h.Add.User.ObjectId) ? 1 : 2;
            h.Away = own is { } at ? at.DistanceSquaredTo(G(h.Add.User.Position)) : 0;
        }
        readyHeld.Sort(static (a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Away != b.Away ? a.Away.CompareTo(b.Away) : a.Order.CompareTo(b.Order));
    }

    /// <summary>Makes the held player's next pieces; true when it can be shown in this frame. Showing it is one piece of its own (its name
    /// tag, buffs and sounds), which waits once for a frame that has not given half its time yet.</summary>
    bool BodyDone(HeldUser h)
    {
        if (!Spreads || (h.Bare ??= !WearsAny(h.Add.User))) return true;
        if (h.ReadySince == 0) h.ReadySince = Stopwatch.GetTimestamp();
        if (h.ReadyFrame == 0) h.ReadyFrame = Engine.GetProcessFrames();
        if (h.Body == null)
        {
            if (DressLater()) return false;
            long t0 = Stopwatch.GetTimestamp();
            h.Body = StartBody(h.Add);
            ArrivalTime.Add(t0);
        }
        while (!h.Body.Built)
        {
            if (DressLater()) return false;
            long t0 = Stopwatch.GetTimestamp();
            try { while (StepBody(h.Body) && Whole) { } }
            catch (Exception ex)
            {
                // the player is shown all the same, dressed in one go, and its packets run
                DropBody(h.Body);
                h.Body = null;
                EventFault("a player's body", ex);
                return true;
            }
            finally { ArrivalTime.Add(t0); steps++; }
        }
        if (h.Waited || Whole || ArrivalTime.Ms <= frameShare / 2)
        {
#if MS2_TESTHOOKS
            Turns.Add(((int)(Engine.GetProcessFrames() - h.ReadyFrame), Stopwatch.GetElapsedTime(h.ReadySince).TotalMilliseconds, h.ReadySince, h.Add.User.ObjectId));
#endif
            return true;
        }
        h.Waited = true;
        DressesPutOff++;
        return false;
    }

    /// <summary>A held player's files are here (<see cref="ArrivalTime.PlayersWait"/>).</summary>
    bool AnyReady()
    {
        foreach (var h in heldUsers.Values) if (h.ReadySince != 0) return true;
        return false;
    }

    /// <summary>The frame's time for bodies: <see cref="DressMs"/>, where frames are long that much for each 16 ms past the first half
    /// (a slow machine's frames give as large a part as short ones; the shortest of the last three counts, so that one long frame
    /// does not make the next one long too), and twice that while a ready player has waited past <see cref="TurnMs"/>. Where only one or two wait it doubles with
    /// each frame they waited, so that they are whole in the third at most.</summary>
    void StartShare(double frameMs)
    {
        if (Whole) { frameShare = DressMs; return; }
        double shortest = Math.Min(frameMs, Math.Min(frameMs1, frameMs2));
        (frameMs1, frameMs2) = (frameMs, frameMs1);
        double times = Math.Clamp((shortest - 8) / 16, 1, ShareMost);
        long first = 0;
        ulong firstFrame = 0;
        int waiting = 0;
        foreach (var h in heldUsers.Values)
        {
            if (h.ReadySince == 0) continue;
            waiting++;
            if (first == 0 || h.ReadySince < first) { first = h.ReadySince; firstFrame = h.ReadyFrame; }
        }
        if (waiting is 1 or 2) times *= 1 << (int)Math.Min(Engine.GetProcessFrames() - firstFrame, 2);
        else if (waiting > 2 && Stopwatch.GetElapsedTime(first).TotalMilliseconds > TurnMs) times *= 2;
        frameShare = DressMs * Math.Min(times, ShareMost);
    }
}
