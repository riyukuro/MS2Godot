using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CSceneStateGame::FUN_14171c1d0 (scenestategame.cpp:5578-5584) makes a CMagicModel for each root of another owner's
/// SkillDamage mode 0, whatever its attack's kind; CMagicModel::Init (magicdata.cpp:2605-2620) makes the magic whenever the
/// attack has a path row. A record that is not an arrow one then flies and ends for that owner, its end effects played, while
/// its fill and registration do nothing (the owner is not the local player). Client space: z up.
/// </summary>
[DataFixture]
public class RemoteRegionMagicTests
{
    const int OwnerId = 5, T = 1000;
    const long Uid = 0x1122334455L;

    static readonly HitCandidate[] Objects =
    {
        new() { Id = OwnerId, Position = Vector3.Zero, Body = SkillHit.PlayerBody(Vector3.Zero, 0), IsOwner = true, Kind = HitKind.Pc, Team = 1, Hp = 1 },
    };

    static readonly MagicOwner Owner = new(Vector3.Zero, 0, false, false, false, Pc: true);

    static SkillDamage Damage() => new()
    {
        Mode = 0, OwnerId = OwnerId, CastUid = Uid, Motion = 0, AttackPoint = 0, Position = new Vector3S(0, 0, 0),
        MagicDirection = new Vector3(0, -1, 0), FromServer = true,
        Projectiles = new List<SkillDamageTarget> { new(7, 0, 0, Array.Empty<SkillDamageLink>()) },
    };

    [Test]
    public void AnotherOwnersRegionMagicEndsWithItsRemainEffect()
    {
        var doc = XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"/><level value=\"1\"><motion sequenceName=\"A\">"
            + "<attack point=\"Hit_01\" targetCount=\"1\" attackMethodType=\"0\" magicPathID=\"600\">"
            + "<range rangeType=\"box\" distance=\"200\" height=\"100\" width=\"100\" applyTarget=\"1\"/>"
            + "<arrow effectRemain=\"Eff/remain.xml\"/></attack>"
            + "</motion></level></skill></ms2>");
        var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
        var skill = t.GetSkillData(100);
        var attack = skill.GetLevelData(1).Motions[0].Attacks[0];
        var paths = new MagicPathTable(XDocument.Parse("<ms2><type id=\"600\"><move lifeTime=\"0.2\" destroyTime=\"0.1\"/></type></ms2>"));
        var r = new RemoteTagMagics();
        Assert.That(r.OnDamage(Damage(), skill, attack, paths, T, null, Objects), Is.EqualTo(1), "a magic for the method 0 record");
        var fx = new List<MagicEndEffect>();
        for (int now = T; now <= T + 400; now += 10) r.Tick(OwnerId, false, now, Owner, Objects, () => 0, null, fx);
        Assert.That(fx.Select(e => e.File), Is.EqualTo(new[] { "Eff/remain.xml" }), "FUN_14145f570's effectRemain at the lifeTime end");
        Assert.That(r.Count(OwnerId), Is.EqualTo(0), "gone after destroyTime");
    }

    /// <summary>
    /// Whole list: every skill attack of the data with a path row (magic control as CMagic::Init allows): another owner's
    /// record makes the same magics the own one does (<see cref="OwnTagMagics.Add"/>). Counted: the attacks, the arrow ones,
    /// the others, those that lay path segments and those with an effectRemain.
    /// </summary>
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryRecordWithAPathRowMakesAMagicForAnotherOwner(string env)
    {
        using var packs = new PackSet(DataSets.DirOf(env));
        var tables = GameTables.Shared(packs, "en");
        var paths = tables.MagicPaths;
        int attacks = 0, arrows = 0, others = 0, rays = 0, remain = 0;
        var bad = new List<string>();
        var tags = new List<SkillDamageTarget> { new(7, 0, 0, Array.Empty<SkillDamageLink>()) };
        foreach (var skill in tables.Skills.Skills.Values)
        foreach (var level in skill.Levels)
        foreach (var motion in level.Motions)
        foreach (var a in motion.Attacks)
        {
            if (paths.Get(a.MagicPathId, 0) == null) continue;
            attacks++;
            int own = new OwnTagMagics().Add(skill, a, new CastRecord { CastId = 5 }, tags, T, paths, _ => Vector3.Zero, ownerId: OwnerId,
                objects: Objects);
            int other = new OwnTagMagics().AddRemote(skill, a, Uid, 0, Vector3.Zero, new Vector3(0, -1, 0), tags, true, T, paths, OwnerId,
                null, Objects, null);
            if (a.ArrowRecord) arrows++;
            else
            {
                others++;
                if (a.RaySegments) rays++;
                if (own != 0 && a.Arrow.EffectRemain.Length != 0) remain++;
            }
            if (other != own) bad.Add($"{skill.Id} attack {a.MagicPathId} method {a.AttackMethodType}: other {other}, own {own}");
        }
        TestContext.Out.WriteLine($"{env}: attacks with a path row {attacks}, arrow {arrows}, other {others} (path segments {rays}, " +
            $"effectRemain {remain}), wrong {bad.Count}");
        Assert.That(others, Is.GreaterThan(0));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
    }
}
