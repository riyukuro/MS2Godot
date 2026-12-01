using System.Collections.Generic;
using Godot;
using Ms2.Net.Replay;

namespace Ms2Godot.Net;

// StateGrabTarget's grabber (statedatagrabtarget.cpp vfunc_3) and PCBase's grab nodes (m_unk_bb8, FUN_141675980).
public sealed partial class RemoteLayer
{
    /// <summary>
    /// PCBase::FUN_141675980 (@0x141675980, pcbase.cpp:3075-3121): the names m_unk_bb8 may hold, "%s%02d" of
    /// s_partNames (pcbase.cpp:773: Head, Body, Back, RHand, LHand, RFoot, LFoot, Tail, Hold_Point) and 00 to 29, the model's
    /// nodes of those names; FUN_1416758a0's lookup by any other name finds nothing.
    /// </summary>
    static readonly HashSet<string> GrabNodeNames = MakeGrabNodeNames();

    static HashSet<string> MakeGrabNodeNames()
    {
        var n = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var part in (string[])["Head", "Body", "Back", "RHand", "LHand", "RFoot", "LFoot", "Tail", "Hold_Point"])
            for (int j = 0; j < 30; j++) n.Add(part + j.ToString("D2", System.Globalization.CultureInfo.InvariantCulture));
        return n;
    }

    /// <summary>
    /// StateGrabTarget::vfunc_3's grabber (@0x141024680, statedatagrabtarget.cpp:118-144): WorldService::FUN_141bd1200 over
    /// the field's users, the own pc (<see cref="SelfPc"/>) and the npcs; its IsDead; its buff list's FUN_1409709b0 (the
    /// other player's <c>Buffs</c>, the own <see cref="LiveSession.OwnBuffList"/>, an npc's <see cref="NpcBuffStunned"/>); and
    /// FUN_1416758a0(<paramref name="node"/>), the body's skeleton bone of that grab node name, its world rotation and
    /// translate in MS2 axes.
    /// </summary>
    public HoldTarget FindGrabTarget(int id, string node)
    {
        var t = default(HoldTarget);
        Node3D visual;
        if (users.TryGetValue(id, out var r))
        {
            t.Kind = HoldKind.Pc; visual = r.Visual;
            t.Dead = r.Pc?.States.Dead ?? false;
            t.Stunned = r.Buffs?.IsStunned ?? false;
        }
        else if (SelfPc?.Invoke(id) is { } self && IsInstanceValid(self))
        {
            t.Kind = HoldKind.Pc; visual = self.Visual;
            t.Dead = self.DeadFlag;
            t.Stunned = LiveSession.Instance?.OwnBuffList?.IsStunned ?? false;
        }
        else if (npcs.HoldInfo(id, out int npcId, out bool dead, out visual))
        {
            t.Kind = HoldKind.Npc; t.NpcId = npcId; t.Dead = dead;
            t.Stunned = NpcBuffStunned(id);
        }
        else return t;
        if (string.IsNullOrEmpty(node) || !GrabNodeNames.Contains(node)) return t;
        if (visual == null || !IsInstanceValid(visual) || visual.GetNodeOrNull<Skeleton3D>(HoldSkeletonPath) is not { } sk) return t;
        var key = (sk.GetInstanceId(), node);
        if (!holdBones.TryGetValue(key, out int bone)) holdBones[key] = bone = sk.FindBone(node);
        if (bone < 0) return t;
        SetNode(ref t, sk.GlobalTransform * sk.GetBoneGlobalPose(bone), null);
        return t;
    }

    /// <summary>
    /// CSceneStateGame::FUN_14171e860 (@0x14171e860, scenestategame.cpp:7127-7143), SkillDamage mode 7: each listed id that
    /// WorldService::FindPCById finds among the field's other players lets go when its StateGrabTarget holds
    /// <paramref name="grabberId"/> (<see cref="RemotePcStates.Release"/>).
    /// </summary>
    void ReleaseGrabbed(int grabberId, List<int> released)
    {
        if (released == null) return;
        foreach (int id in released)
            if (users.TryGetValue(id, out var r)) r.Pc?.States.Release(grabberId);
    }
}
