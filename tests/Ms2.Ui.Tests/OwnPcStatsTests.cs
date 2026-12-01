using System.Numerics;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own PC among another's magic's objects is WorldService's MyPC itself: the target filter (FilterTarget,
/// basecollision.cpp:784) and the stat sort (basecollision.cpp:376-404) read its own hp pair, buff list and state, as for the
/// other players. Client space: z up.
/// </summary>
public class OwnPcStatsTests
{
    const int Caster = 7, Other = 8, Me = 42;

    static HitCandidate Pc(int id, float x, long hp, long max, bool owner = false) => new()
    {
        Id = id, Position = new Vector3(x, 0, 0), Body = SkillHit.PlayerBody(new Vector3(x, 0, 0), 0), Kind = HitKind.Pc, Team = 1,
        Hp = hp, HpMax = max, IsOwner = owner,
    };

    static HitCandidate Own(long hp, long max, AdditionalBuffList buffs = null, int state = 0, bool dead = false)
    {
        var me = Pc(Me, 100, 0, 0);
        SkillHit.OwnPcStats(ref me, hp, max, buffs, state, dead);
        return me;
    }

    static List<int> LowestRatioFirst(params HitCandidate[] objects)
    {
        var shape = new SkillHitShape { Shape = 2, CylinderCenter = Vector3.Zero, Radius = 1000, Height = 500 };
        var range = new SkillRange { TargetStatCompare = 4, TargetStatCompareFunction = 3 };
        var targets = new List<int>();
        SkillHit.Detect(shape, Vector3.Zero, Vector3.Zero, 0, false, false, objects, () => 0, targets, range, objects[0]);
        return targets;
    }

    [Test]
    public void TheOwnHpPairSortsTheOwnPcAmongAnothersTargets()
    {
        Assert.That(LowestRatioFirst(Pc(Caster, 0, 500, 1000, owner: true), Pc(Other, -100, 900, 1000), Own(100, 1000)),
            Is.EqualTo(new[] { Me, Other }), "the own PC at a tenth of its hp is the lowest ratio");
        Assert.That(LowestRatioFirst(Pc(Caster, 0, 500, 1000, owner: true), Pc(Other, -100, 100, 1000), Own(900, 1000)),
            Is.EqualTo(new[] { Other, Me }));
    }

    [Test]
    public void AnOwnPcWithNoHpIsNoFriendlyTarget()
    {
        var caster = Pc(Caster, 0, 500, 1000, owner: true);
        Assert.That(SkillHit.FilterTarget(caster, Own(1, 1000), 2, 0), Is.True);
        Assert.That(SkillHit.FilterTarget(caster, Own(0, 1000), 2, 0), Is.False, "FilterTarget's hp test reads the own hp");
    }

    [Test]
    public void TheOwnBuffListStateAndDeathAreCarried()
    {
        var buffs = new AdditionalBuffList((_, _) => null);
        var me = Own(500, 1000, buffs, state: 0x19, dead: true);
        Assert.That(me.Buffs, Is.SameAs(buffs), "the range's buff filter reads the own list");
        Assert.That((me.StateId, me.Dead, me.Hidden, me.Invincible, me.PvpOnOff, me.ForceApplyTarget), Is.EqualTo((0x19, true, false, 0, false, 0)));
        Assert.That((me.Hp, me.HpMax), Is.EqualTo((500L, 1000L)));
    }
}
