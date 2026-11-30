using System.Numerics;
using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// A skill attack &lt;range&gt;'s target filter and stat sort: Unk_RangeProperty::LoadElement @0x140800b50
/// (unit_1408001f0_skillrangeandtarget.cpp:160-170) reads them, CBaseCollision::Detect @0x1409fc6c0 (basecollision.cpp:316-503)
/// applies them in the area pick and the bounce chain (StateSkill::FUN_1417f3e80). Client space: z up, a caster at rotation
/// z 0 faces -y; the box reaches 1000 in front, so the hits sort nearest first (direction 3).
/// </summary>
public class SkillRangeFilterTests
{
    static SkillAttackData Attack(string range, string arrow = "")
    {
        var doc = XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"/><level value=\"1\"><motion sequenceName=\"A\">"
            + "<attack point=\"Hit_01\" targetCount=\"8\"><range rangeType=\"box\" distance=\"1000\" height=\"100\" width=\"1000\""
            + " applyTarget=\"2\" " + range + "/>" + arrow + "</attack></motion></level></skill></ms2>");
        var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
        return t.GetSkillData(100).GetLevelData(1).Motions[0].Attacks[0];
    }

    const int OwnerId = 1;

    static HitCandidate Owner(long party = 0, string guild = null) => new()
    {
        Id = OwnerId, IsOwner = true, Position = new Vector3(0, 1000, 0), Body = SkillHit.PlayerBody(new Vector3(0, 1000, 0), 0),
        Team = 1, Hp = 100, HpMax = 100, PartyId = party, GuildName = guild,
    };

    /// <summary>A PC <paramref name="distance"/> in front of the caster (which stands at the origin, facing -y).</summary>
    static HitCandidate Pc(int id, float distance, long hp = 100, long hpMax = 100, long party = 0, string guild = null,
        AdditionalBuffList buffs = null, HitKind kind = HitKind.Pc)
    {
        var p = new Vector3(0, -distance, 0);
        return new HitCandidate { Id = id, Position = p, Body = SkillHit.PlayerBody(p, 0), Kind = kind, Team = 1, Hp = hp,
            HpMax = hpMax, PartyId = party, GuildName = guild, Buffs = buffs };
    }

    static AdditionalBuffList Buffs(int owner, params (uint Id, int Caster, byte Enabled)[] effects)
    {
        var list = new AdditionalBuffList((id, level) => new AdditionalLevelData { Level = level });
        int key = 100;
        foreach (var e in effects)
            list.Apply(new BuffPacket(BuffPacket.Add, owner, key++, e.Caster, 0, new BuffState(0, 1000, e.Id, 1, 1, e.Enabled), 0));
        return list;
    }

    static List<int> Detect(SkillAttackData a, in HitCandidate owner, params HitCandidate[] targets)
    {
        var objs = targets.Append(owner).ToArray();
        SkillHit.AreaPose(a, Vector3.Zero, Vector3.Zero, out var pos, out var r);
        var shape = SkillHitShape.Pose(a.Range, 0, pos, r);
        var list = new List<int>();
        SkillHit.Detect(shape, pos, r, a.Direction, a.Range.IncludeCaster != 0, false, objs, () => 0, list, a.Range, owner);
        return list;
    }

    [Test]
    public void TheRangeReadsItsTargetFilterOnlyWithASelectType()
    {
        var r = Attack("targetSelectType=\"3\" targetHasBuffID=\"70\" targetHasBuffOverlapCount=\"2\" targetHasNotBuffID=\"71\""
            + " targetHasBuffOwner=\"1\" targetSelectParty=\"1\" targetSelectGuild=\"true\" targetStatCompare=\"4\""
            + " targetStatCompareFunction=\"3\"").Range;
        Assert.That((r.TargetSelectType, r.TargetHasBuffId, r.TargetHasBuffOverlapCount, r.TargetHasNotBuffId, r.TargetHasBuffOwner),
            Is.EqualTo((3, 70u, 2u, 71u, 1)));
        Assert.That((r.TargetSelectParty, r.TargetSelectGuild, r.TargetStatCompare, r.TargetStatCompareFunction),
            Is.EqualTo((true, true, 4, 3)));
        var none = Attack("targetHasBuffID=\"70\" targetHasBuffOwner=\"1\" targetSelectParty=\"1\" targetSelectGuild=\"1\""
            + " targetStatCompare=\"4\" targetStatCompareFunction=\"1\"").Range;
        Assert.That((none.TargetSelectType, none.TargetHasBuffId, none.TargetHasBuffOwner, none.TargetSelectParty, none.TargetSelectGuild),
            Is.EqualTo((0, 0u, 0, false, false)), "the filter's attributes are read only with a select type (:161)");
        Assert.That((none.TargetStatCompare, none.TargetStatCompareFunction), Is.EqualTo((4, 1)), "the stat sort's always (:169)");
    }

    [Test]
    public void SelectTypeTwoKeepsOnlyTheTargetsThatPass()
    {
        var a = Attack("targetSelectType=\"2\" targetHasBuffID=\"70\"");
        var owner = Owner();
        Assert.That(Detect(a, owner, Pc(2, 100), Pc(3, 200, buffs: Buffs(3, (70, 9, 1))), Pc(4, 300)), Is.EqualTo(new[] { 3 }));
        Assert.That(Detect(a, owner, Pc(2, 100), Pc(3, 200, buffs: Buffs(3, (70, 9, 0)))), Is.Empty,
            "none pass (a disabled effect does not count): none are left");
    }

    [Test]
    public void SelectTypeThreeKeepsThePassedOnesOnlyWhenOnePasses()
    {
        var a = Attack("targetSelectType=\"3\" targetHasBuffID=\"70\"");
        var owner = Owner();
        Assert.That(Detect(a, owner, Pc(2, 100), Pc(3, 200, buffs: Buffs(3, (70, 9, 1))), Pc(4, 300)), Is.EqualTo(new[] { 3 }));
        Assert.That(Detect(a, owner, Pc(2, 100), Pc(3, 200, buffs: Buffs(3, (71, 9, 1))), Pc(4, 300)), Is.EqualTo(new[] { 2, 3, 4 }),
            "none pass: every target stays");
    }

    [TestCase(1)]
    [TestCase(4)]
    public void AnyOtherSelectTypePutsThePassedOnesFirst(int mode)
    {
        var a = Attack($"targetSelectType=\"{mode}\" targetHasBuffID=\"70\"");
        var owner = Owner();
        Assert.That(Detect(a, owner, Pc(2, 100), Pc(3, 200, buffs: Buffs(3, (70, 9, 1))), Pc(4, 300), Pc(5, 400, buffs: Buffs(5, (70, 9, 1)))),
            Is.EqualTo(new[] { 3, 5, 2, 4 }), "the passed ones nearest first, then the rest nearest first");
    }

    [Test]
    public void TheBuffFromTheOwnerNeedsTheOwnersCast()
    {
        var a = Attack("targetSelectType=\"2\" targetHasBuffID=\"70\" targetHasBuffOwner=\"1\"");
        Assert.That(Detect(a, Owner(), Pc(2, 100, buffs: Buffs(2, (70, 9, 1))), Pc(3, 200, buffs: Buffs(3, (70, OwnerId, 1)))),
            Is.EqualTo(new[] { 3 }));
    }

    [Test]
    public void ThePartyFilterNeedsTheOwnersPartyOnPcsOnly()
    {
        var a = Attack("targetSelectType=\"2\" targetSelectParty=\"1\"");
        var targets = new[] { Pc(2, 100, party: 8), Pc(3, 200, party: 7), Pc(4, 300, kind: HitKind.Npc), Pc(5, 400) };
        Assert.That(Detect(a, Owner(party: 7), targets), Is.EqualTo(new[] { 3, 4 }), "a PC of the party, and the npc (not a PC)");
        Assert.That(Detect(a, Owner(party: 0), targets), Is.EqualTo(new[] { 4 }), "no own party: no PC passes");
        var npcOwner = Owner(party: 7);
        npcOwner.Kind = HitKind.Npc;
        Assert.That(Detect(a, npcOwner, targets), Is.EqualTo(new[] { 2, 3, 4, 5 }), "an npc owner skips the party test");
    }

    [Test]
    public void TheGuildFilterNeedsTheOwnersGuildOnPcsOnly()
    {
        var a = Attack("targetSelectType=\"2\" targetSelectGuild=\"1\"");
        var targets = new[] { Pc(2, 100, guild: "Other"), Pc(3, 200, guild: "Ours"), Pc(4, 300, kind: HitKind.Pet), Pc(5, 400) };
        Assert.That(Detect(a, Owner(guild: "Ours"), targets), Is.EqualTo(new[] { 3, 4 }));
        Assert.That(Detect(a, Owner(guild: ""), targets), Is.EqualTo(new[] { 4 }), "no own guild: no PC passes");
    }

    [Test]
    public void TheStatSortTakesTheFirstTargetOnceForEachPlace()
    {
        // hp 5, 1, 3 nearest first; function 1 swaps when the kept first one is above: 5>1 swap (1, 5, 3), 5>3 swap (3, 5, 1)
        // with the first one still read as 5 (pA is not taken again); then 5>1 swap: 3, 1, 5
        var owner = Owner();
        var t = new[] { Pc(2, 100, hp: 5), Pc(3, 200, hp: 1), Pc(4, 300, hp: 3) };
        Assert.That(Detect(Attack("targetStatCompare=\"4\" targetStatCompareFunction=\"1\""), owner, t), Is.EqualTo(new[] { 4, 3, 2 }));
        Assert.That(Detect(Attack("targetStatCompare=\"4\" targetStatCompareFunction=\"2\""), owner, t), Is.EqualTo(new[] { 2, 4, 3 }));
    }

    [Test]
    public void TheRatioStatSortUsesTheHpTotal()
    {
        var owner = Owner();
        // ratios 0.5, 0.2, 0.9 nearest first
        var t = new[] { Pc(2, 100, hp: 50, hpMax: 100), Pc(3, 200, hp: 200, hpMax: 1000), Pc(4, 300, hp: 90, hpMax: 100) };
        Assert.That(Detect(Attack("targetStatCompare=\"4\" targetStatCompareFunction=\"3\""), owner, t), Is.EqualTo(new[] { 3, 2, 4 }));
        Assert.That(Detect(Attack("targetStatCompare=\"4\" targetStatCompareFunction=\"4\""), owner, t), Is.EqualTo(new[] { 4, 2, 3 }));
    }

    [Test]
    public void TheStatSortReplacesTheDistanceSortAndKeepsTheFilterFront()
    {
        var owner = Owner();
        var t = new[] { Pc(2, 100, hp: 90), Pc(3, 200, hp: 20), Pc(4, 300, hp: 10, buffs: Buffs(4, (70, 9, 1))), Pc(5, 400, hp: 30) };
        // function 3, the kept first one 90 above every later one: each swap brings the later one to the front, giving 5, 4, 3, 2
        Assert.That(Detect(Attack("targetStatCompare=\"4\" targetStatCompareFunction=\"3\""), owner, t), Is.EqualTo(new[] { 5, 4, 3, 2 }),
            "the stat sort's order, not nearest first");
        // function 2: 2, 5, 3, 4; the passed one (4) still goes first
        Assert.That(Detect(Attack("targetSelectType=\"1\" targetHasBuffID=\"70\" targetStatCompare=\"4\" targetStatCompareFunction=\"2\""),
            owner, t), Is.EqualTo(new[] { 4, 2, 5, 3 }));
    }

    [Test]
    public void TheCasterIsNeitherFilteredNorSorted()
    {
        var a = Attack("includeCaster=\"1\" targetSelectType=\"2\" targetSelectParty=\"1\" targetStatCompare=\"4\" targetStatCompareFunction=\"1\"");
        Assert.That(Detect(a, Owner(party: 7), Pc(2, 100, hp: 5, party: 7), Pc(3, 200, hp: 1, party: 7), Pc(4, 300, hp: 1, party: 8)),
            Is.EqualTo(new[] { OwnerId, 3, 2 }));
    }

    [Test]
    public void TheBounceChainAppliesTheFilter()
    {
        var a = Attack("targetSelectType=\"2\" targetSelectParty=\"1\"",
            "<arrow bounceType=\"1\" bounceCount=\"1\" bounceRadius=\"500\" bounceOverlap=\"0\"/>");
        var objs = new[] { Pc(2, 100, party: 7), Pc(3, 150, party: 8), Pc(4, 300, party: 7), Owner(party: 7) };
        long serial = 0;
        var links = SkillHit.Chain(a, 1, 2, objs, () => 0, () => ++serial);
        Assert.That(links.Select(l => l.TargetId), Is.EqualTo(new[] { 4 }), "the party member, past the nearer stranger");
    }
}
