using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CMagic::FUN_14145de80 (magicdata.cpp:799-804): after its end a magic stays in state 3 for its path row's destroyTime, the
/// scene effect FUN_14145e960 started still shown, and only at state 4 FUN_141460640 (:1367-1376) stops it.
/// </summary>
[DataFixture]
public class MagicDestroyStateTests
{
    const int T = 1000;
    const int Target = 9;
    static readonly Vector3 At = new(300, 0, 0);

    static readonly HitCandidate Me = new()
    {
        Id = 42, Position = Vector3.Zero, Body = SkillHit.PlayerBody(Vector3.Zero, 0), IsOwner = true, Kind = HitKind.Pc, Team = 1, Hp = 1,
    };

    static readonly HitCandidate Mob = new()
    {
        Id = Target, Position = At, Body = SkillHit.NpcBody(100, 80, 120, At, 0), Kind = HitKind.Npc, Hp = 100,
    };

    static readonly MagicOwner Owner = new(Vector3.Zero, 0, false, false, false, Pc: true);

    /// <summary>Ticks every 10 ms from the start up to 60 s until the magic is in state 3 or gone; the tick it got there,
    /// or -1.</summary>
    static int TickToEnd(OwnTagMagics m, HitCandidate[] objects)
    {
        for (int t = T; t <= T + 60000; t += 10)
        {
            m.Tick(t, 0, Owner, objects, null, null, null, () => 0, null);
            if (m.Count == 0 || m.Flight(0).State == 3) return t;   // not state 5, the turn back
        }
        return -1;
    }

    // a list per call: the two data sets' cases run on parallel threads (and in a GMS2 run both read the same data in step), so
    // a list shared between them let one case's Clear empty the other's before it counted
    static bool Shows(OwnTagMagics m)
    {
        var scene = new List<MagicSceneEffect>();
        m.SceneEffects(scene);
        return scene.Count != 0;
    }

    [Test]
    public void AnEndedArrowKeepsItsSceneEffectForDestroyTime()
    {
        var paths = new MagicPathTable(XDocument.Parse(
            "<ms2><type id=\"600\"><move vel=\"1000\" distance=\"200\" lifeTime=\"0.1\" destroyTime=\"0.5\"/></type></ms2>"));
        var a = new SkillAttackData { AttackMethodType = 1, MagicPathId = 600 };
        a.Arrow.Effect = "Eff/x.xml";
        a.Range.Shape = 1; a.Range.Width = 100; a.Range.Distance = 200; a.Range.Height = 100;
        var m = new OwnTagMagics();
        var objects = new[] { Me, Mob };
        Assert.That(m.Add(null, a, new CastRecord { CastId = 5 }, new List<SkillDamageTarget> { new(7, Target, 0, Array.Empty<SkillDamageLink>()) },
            T, paths, _ => Vector3.Zero, ownerId: 42, objects: objects), Is.EqualTo(1));
        int end = TickToEnd(m, objects);
        Assert.That(end, Is.EqualTo(T + 100), "lifeTime 0.1 ends it");
        m.Tick(end + 499, 0, Owner, objects, null, null, null, () => 0, null);
        Assert.That(m.Count, Is.EqualTo(1), "state 3 until destroyTime passed");
        Assert.That(Shows(m), Is.True, "the scene effect is shown through state 3");
        m.Tick(end + 500, 0, Owner, objects, null, null, null, () => 0, null);
        Assert.That(m.Count, Is.EqualTo(0), "state 4: gone");
        Assert.That(Shows(m), Is.False);
    }

    /// <summary>
    /// Whole list: every skill attack of the data whose magic path's first row has a destroyTime, aimed at an npc 300 ahead:
    /// once it ends (state 3) the magic, and its scene effect when it has one, stays until destroyTime passed, then goes.
    /// Counted: the attacks, those with a scene effect, the magicControl ones not made and those that never end in 60 s.
    /// </summary>
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryMagicStaysThroughItsDestroyTime(string env)
    {
        // The session-shared pack set and tables: the sweep only reads them, and a private PackSet would parse the whole skill table again
        var packs = TestData.Packs(DataSets.DirOf(env));
        var tables = GameTables.Shared(packs, "en");
        var paths = tables.MagicPaths;
        int attacks = 0, withEffect = 0, skipped = 0, noEnd = 0;
        var bad = new List<string>();
        var objects = new[] { Me, Mob };
        foreach (var skill in tables.Skills.Skills.Values)
        foreach (var level in skill.Levels)
        foreach (var motion in level.Motions)
        foreach (var a in motion.Attacks)
        {
            var d = paths.Get(a.MagicPathId, 0);
            if (d == null || MagicPathTable.Ms(d.DestroyTime) <= 10) continue;
            int control = skill.MagicControlEnable;
            if (!a.ArrowRecord && control == 2) { skipped++; continue; }
            var m = new OwnTagMagics();
            var tags = new List<SkillDamageTarget> { new(7, Target, 0, Array.Empty<SkillDamageLink>()) };
            if (m.Add(skill, a, new CastRecord { CastId = 5 }, tags, T, paths, _ => Vector3.Zero, ownerId: 42, objects: objects) != 1)
            {
                bad.Add($"{skill.Id}: no magic");
                continue;
            }
            attacks++;
            bool effect = OwnTagMagics.MagicEffect(a).Length != 0;
            if (effect) withEffect++;
            int end = TickToEnd(m, objects);
            if (end < 0) { noEnd++; if (noEnd <= 8) TestContext.Out.WriteLine($"no end: {skill.Id} {a.MagicPathId} method {a.AttackMethodType} life {d.LifeTime} state {m.Flight(0).State}"); continue; }
            int destroy = MagicPathTable.Ms(d.DestroyTime);
            m.Tick(end + destroy - 10, 0, Owner, objects, null, null, null, () => 0, null);
            if (m.Count != 1 || Shows(m) != effect)
                bad.Add($"{skill.Id} {a.MagicPathId}: before destroyTime count {m.Count}, effect {Shows(m)} (has {effect})");
            m.Tick(end + destroy, 0, Owner, objects, null, null, null, () => 0, null);
            if (m.Count != 0 || Shows(m)) bad.Add($"{skill.Id} {a.MagicPathId}: after destroyTime count {m.Count}");
        }
        TestContext.Out.WriteLine($"{env}: attacks with destroyTime {attacks}, scene effect {withEffect}, magicControl skipped {skipped}, " +
            $"no end in 60 s {noEnd}, wrong {bad.Count}");
        Assert.That(attacks, Is.GreaterThan(0));
        Assert.That(withEffect, Is.GreaterThan(0));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
    }
}
