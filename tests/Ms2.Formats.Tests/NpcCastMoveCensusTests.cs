using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc skills whose motions move, by the motion controller StateSkill::vfunc_4 picks (m_eMoveType: 0 linear, 1 arc,
/// 2 blink, 3 move input). The skill record's +0x74 (the SkillUse / SkillSync speed) is read by the linear controller as
/// its rate (FUN_141759b60, skillrecord.cpp:275-293) and by the arc controller as its end distance
/// (CArcMotionController::vfunc_2, motioncontroller.cpp:227-228). An npc runs the same StateSkill (CNpc registers 0x10,
/// unit_14108e1e0_npcactorandvibrate.cpp:483), but FUN_1417edc20 (stateskill.cpp:2844-2876) hands the controller's step to
/// the owner's vfunc_68, and CNpc::vfunc_68 (@0x141092d20, unit_14108e1e0_npcactorandvibrate.cpp:1050-1053) returns at once:
/// an npc's cast never moves it by these motions, its position comes from the server's npc control. This census is the list
/// that rule covers; every move type is one the controller switch knows.
/// </summary>
[DataFixture]
public class NpcCastMoveCensusTests
{
    [Test, GameData]
    public void NpcSkillMotionsWithAMoveByController()
    {
        using var packs = new PackSet(DataSets.Dir());
        var npcs = new NpcTable(packs);
        var skills = SkillTable.For(packs);
        var seen = new HashSet<(int, int)>();
        var moving = new HashSet<(int, int)>();
        var npcsMoving = new HashSet<int>();
        var kinds = new int[4];
        int pairs = 0, motions = 0, linearNoDistance = 0, arcNoDistance = 0;
        var bad = new List<string>();
        var longest = new List<(float dist, int skill, int level, int npc)>();
        foreach (var row in npcs.Rows)
            for (int i = 0; i < row.SkillIds.Length; i++)
            {
                int id = row.SkillIds[i], level = row.SkillLevel(i);
                if (moving.Contains((id, level))) npcsMoving.Add(row.Id);
                if (!seen.Add((id, level))) continue;
                pairs++;
                for (int m = 0, n = skills.MotionCount(id, level); m < n; m++)
                {
                    if (skills.Motion(id, level, m) is not { } mo) continue;
                    motions++;
                    bool distance = mo.KeyMove != 0f || mo.MoveDistance != 0f;
                    if (mo.MoveType is < 0 or > 3) { bad.Add($"skill {id} level {level} motion {m}: movetype {mo.MoveType}"); continue; }
                    if (!distance)
                    {
                        // a linear or arc motion with no distance still reads +0x74 when the record carries one
                        if (mo.MoveType == 0) linearNoDistance++;
                        else if (mo.MoveType == 1) arcNoDistance++;
                        continue;
                    }
                    kinds[mo.MoveType]++;
                    if (moving.Add((id, level))) npcsMoving.Add(row.Id);
                    if (mo.MoveType == 0) longest.Add((MathF.Max(mo.KeyMove, mo.MoveDistance), id, level, row.Id));
                }
            }
        var top = longest.OrderByDescending(l => l.dist).DistinctBy(l => l.skill).Take(5).Select(l => $"{l.skill}/{l.level} npc {l.npc} {l.dist:0}");
        TestContext.Out.WriteLine($"npc cast moves ({DataSets.Name}): {pairs} npc (skill, level) pairs, {motions} motions; "
            + $"{moving.Count} pairs on {npcsMoving.Count} npcs have a motion with keyMove or movedistance: linear {kinds[0]}, "
            + $"arc {kinds[1]}, blink {kinds[2]}, move input {kinds[3]}; read +0x74 (linear + arc) {kinds[0] + kinds[1]}; "
            + $"without a distance: linear {linearNoDistance}, arc {arcNoDistance}; bad {bad.Count}; longest linear: {string.Join(", ", top)}");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(kinds[0] + kinds[1], Is.GreaterThan(0), "npc skills with a linear or arc move");
    }
}
