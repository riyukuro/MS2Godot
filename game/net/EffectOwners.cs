using Godot;
using Ms2.Formats.World;

namespace Ms2Godot.Net;

/// <summary>
/// The owner an effect is inserted for (CEffectService's NoticeMessage target), as CEffectParam::vfunc_7 @0x14119e940
/// (effectservice.cpp:245-259) and CSoundEventEffect::vfunc_3 @0x141776760 (soundeventmgr.cpp:456-494) read it.
/// STILL-OPEN: another PC's or an npc's gender and job code are not passed to the effect plays yet, so for them only the kind
/// and the target are tested (<see cref="EffectPart.SkippedFor"/>).
/// </summary>
public static class EffectOwners
{
    /// <summary>The buff list of each other PC's nodes (<see cref="Register"/>): the bound owner's GetSoundPitch is read from it.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Node3D, Ms2.Ui.Skills.AdditionalBuffList> remoteBuffs = new();

    /// <summary>Another PC's nodes an effect can be played on (its body and visual) read <paramref name="buffs"/> for the
    /// sound pitch (PCBase::GetSoundPitch, PC AdditionalCliList): FieldAddUser's list. The table holds the nodes weakly.</summary>
    public static void Register(Ms2.Ui.Skills.AdditionalBuffList buffs, Node3D body, Node3D visual)
    {
        if (buffs == null) return;
        if (body != null) remoteBuffs.AddOrUpdate(body, buffs);
        if (visual != null) remoteBuffs.AddOrUpdate(visual, buffs);
    }

    /// <summary>Nodes an effect is placed on for another node (a tail link for its PC, <see cref="ActAs"/>).</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Node3D, Node3D> standIns = new();

    /// <summary>The effects played on <paramref name="node"/> are for <paramref name="owner"/>: a tail link's node, whose
    /// request names the owner PC as the actor (SetActor of the owner's object id, taileffectobject.cpp:177-180) while its effect hangs on
    /// the link. <see cref="Of"/> reads the owner in its place. The table holds the nodes weakly.</summary>
    public static void ActAs(Node3D node, Node3D owner)
    {
        if (node != null && owner != null) standIns.AddOrUpdate(node, owner);
    }

    /// <summary>The owner of an effect of caster kind <paramref name="casterKind"/> (SoundMusicEffectState: 1 the own PC) on
    /// <paramref name="actor"/> (null for one at a place; a node of <see cref="ActAs"/> reads as its owner): the target is the
    /// own PC when the actor is its body or its visual root, and then the own PC's sound pitch is the owner's; another PC's
    /// sound pitch (<see cref="Register"/>) is the owner's for an actor that is its node. The own PC's gender and job code
    /// are the owner's when it is the caster or the actor: GetOwnerGender / GetOwnerJobCode read the bound owner, the
    /// actor's object (noticemessageaccessors.cpp:28-46, :193-194), whatever the kind, so a kind 0 request on the own PC
    /// (a tail link, the glide effect) tests them too.</summary>
    public static EffectOwner Of(int casterKind, Node3D actor)
    {
        if (actor != null && standIns.TryGetValue(actor, out var stood)) actor = stood;
        var live = LiveSession.Instance;
        var me = live?.OwnPlayer;
        bool targetMine = actor != null && me != null && GodotObject.IsInstanceValid(me) && (actor == me || actor == me.Visual);
        // the sound parts' object code: the bound owner's (the actor's) GetSoundPitch (noticemessageaccessors.cpp:47-53)
        int pitch = targetMine ? live.OwnBuffList?.SoundPitch ?? 0
            : actor != null && remoteBuffs.TryGetValue(actor, out var theirs) ? theirs.SoundPitch : 0;
        if ((casterKind == EffectOwner.KindMyPc || targetMine) && live?.Me.User is { } u) return new EffectOwner(casterKind, u.Gender, u.JobCode, targetMine, SoundPitch: pitch);
        return EffectOwner.OfKind(casterKind, targetMine) with { SoundPitch = pitch };
    }
}
