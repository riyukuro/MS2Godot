using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc row's &lt;nodeCollisions&gt; boxes (CNpc::BuildCollision m_arrE68, posed by CNpc::vfunc_50) in the area pick
/// (CBaseCollision::Detect, basecollision.cpp:259-276), swept over the whole npc table: with its parts posed away from the
/// body, an area over the body misses, and an area at each row's box hits.
/// </summary>
[DataFixture]
public class SkillHitNodeBoxDataTests
{
    static SkillAttackData Area()
    {
        var doc = XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"/><level value=\"1\"><motion sequenceName=\"A\">"
            + "<attack point=\"Hit_01\" targetCount=\"5\"><range rangeType=\"box\" distance=\"200\" height=\"100\" width=\"100\"/></attack>"
            + "</motion></level></skill></ms2>");
        var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
        return t.GetSkillData(100).GetLevelData(1).Motions[0].Attacks[0];
    }

    static bool Hits(SkillAttackData a, Vector3 caster, HitCandidate o, List<int> into)
    {
        SkillHit.AreaPose(a, caster, Vector3.Zero, out var pos, out var r);
        var shape = SkillHitShape.Pose(a.Range, 0, pos, r);
        SkillHit.Detect(shape, pos, r, 0, false, false, new[] { o }, () => 0, into);
        return into.Count == 1;
    }

    [Test, GameData]
    public void EveryNodeCollisionRowIsHitWhereItsBoxIsAndTheBodyIsNot()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var a = Area();
        var into = new List<int>();
        var node = new Vector3(5000, 5000, 0);   // the nodes, far from the body
        var problems = new List<string>();
        int npcs = 0, rows = 0, notBox = 0;
        foreach (var row in table.Rows)
        {
            if (row.NodeCollisions.Length == 0) continue;
            npcs++;
            if (row.CollisionShape != "box") notBox++;
            var body = new Vector3(0, -100, 0);
            var parts = row.NodeCollisions.Select(c => SkillHit.NodeBox(c.Volume, c.Offset, node, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ)).ToArray();
            var o = new HitCandidate
            {
                Id = row.Id, Position = body, Kind = HitKind.Npc, Parts = true, PartsPosed = true, PartBoxes = parts,
                Body = SkillHit.NpcBody(row.CollisionWidth, row.CollisionDepth, row.CollisionHeight, body, 0),
            };
            if (Hits(a, Vector3.Zero, o, into)) problems.Add($"{row.Id}: its body box was hit");
            for (int k = 0; k < parts.Length; k++, rows++)
            {
                // the caster just behind the box's centre, facing -y, its area reaching over it
                var c = parts[k].Center;
                if (!Hits(a, new Vector3(c.X, c.Y + 20, c.Z - 10), o, into)) problems.Add($"{row.Id} row {k} ({row.NodeCollisions[k].TargetNode}): its box was not hit");
            }
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {npcs} npcs with node collisions, {rows} rows, {notBox} without a box shape");
        Assert.That(npcs, Is.GreaterThan(0), "the data has npcs with <nodeCollisions>");
        Assert.That(problems, Is.Empty);
        Assert.That(notBox, Is.Zero, "an npc with parts but no body box is pickable by its parts alone (the query has no shape gate)");
    }
}
