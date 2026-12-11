using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The rows the hold attack reads (StateHold::FUN_1417cce10 stateholddata.cpp:417-446, StateSkill::FUN_1417f0230
/// stateskill.cpp:2129-2156): feature 174 (HoldAttack), the HoldAttackSkillID constant and its skill's level 1, and the npcs
/// whose body has a Hold_PointNN node (the actors HoldAction holds, the attack's targets); with the glide rows StateGlide reads.
/// </summary>
[DataFixture]
public class HoldAttackDataTests
{
    [Test, GameData]
    public void TheHoldAttackSkillAndItsHoldableNpcs()
    {
        var packs = TestData.Packs(DataSets.Dir());
        bool feature = LobbyFeatures.IsEnabled(packs, "HoldAttack");
        int featureLevel = LobbyFeatures.LevelOf(packs, "HoldAttack");
        var constants = FeatureElements.Constants(packs);
        int skillId = constants.Int("HoldAttackSkillID", SkillCast.HoldAttackSkillDefault);
        var tables = GameTables.Shared(packs, "en");
        var level = tables.Skills.GetSkillData((uint)skillId)?.GetLevelData(1);
        var motions = level == null ? "none" : string.Join(" ", level.Motions.Select(m => m.SequenceName));

        var kfms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in packs.List("Resource/Model/Npc"))
            if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfms[Path.GetFileNameWithoutExtension(e)] = e;
        var marker = Encoding.ASCII.GetBytes("Hold_Point");
        var holdable = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var byFriendly = new SortedDictionary<int, int>();
        var hostile = new List<int>();
        foreach (var row in NpcTable.For(packs).Rows)
        {
            if (row.Kfm == null || !kfms.TryGetValue(row.Kfm, out var kfmEntry)) continue;
            if (!holdable.TryGetValue(kfmEntry, out bool has))
            {
                var kfm = KfmFile.Load(packs.Read("Resource/Model/Npc", kfmEntry));
                string nif = kfmEntry[..kfmEntry.LastIndexOf('/')] + "/" + kfm.Nif.Replace('\\', '/').TrimStart('.', '/').ToLowerInvariant();
                has = packs.Exists("Resource/Model/Npc", nif) && packs.Read("Resource/Model/Npc", nif).AsSpan().IndexOf(marker) >= 0;
                holdable[kfmEntry] = has;
            }
            if (!has) continue;
            byFriendly[row.Friendly] = byFriendly.GetValueOrDefault(row.Friendly) + 1;
            if (row.Friendly == 0) hostile.Add(row.Id);
        }
        var skill = tables.Skills.GetSkillData((uint)skillId);
        TestContext.WriteLine($"{DataSets.Name}: HoldAttackSkillID keyIsDown {skill?.KeyIsDown} immediateActive {skill?.ImmediateActive}");
        var glides = GlideDataTable.Load(packs);
        TestContext.WriteLine($"{DataSets.Name}: feature HoldAttack level {featureLevel} on {feature}; HoldAttackSkillID {skillId} "
            + $"({(constants.String("HoldAttackSkillID") == null ? "default" : "table")}), level 1 {(level == null ? "missing" : "present")}, motions [{motions}]");
        TestContext.WriteLine($"{DataSets.Name}: npc models with Hold_Point nodes {holdable.Count(p => p.Value)} of {holdable.Count}; npcs by friendly "
            + $"{string.Join(", ", byFriendly.Select(p => $"{p.Key}={p.Value}"))}; hostile ids {string.Join(" ", hostile.Take(40))}{(hostile.Count > 40 ? " ..." : "")}");
        TestContext.WriteLine($"{DataSets.Name}: glide rows {glides.Count}; heightLimit > 0 on {glides.Rows.Count(g => g.HeightLimit > 0)} "
            + $"[{string.Join(" ", glides.Rows.Where(g => g.HeightLimit > 0).Select(g => $"{g.Id}:{g.HeightLimit}").Take(20))}]");
        // the glide items (CItemData::GetGlideItemId: type 5, param1 the glide row) over every itemdata file
        var glideItems = new List<(int Item, int Row)>();
        var idAttr = new System.Text.RegularExpressions.Regex("<item id=\"(\\d+)\"");
        for (int file = 0; file < 1000 && glides.Count > 0; file++)
        {
            string entry = $"itemdata/{file:000}.xml";
            if (!packs.Exists("Xml", entry)) continue;
            foreach (System.Text.RegularExpressions.Match m in idAttr.Matches(Encoding.UTF8.GetString(packs.Read("Xml", entry))))
                if (tables.Items.Get(int.Parse(m.Groups[1].Value)) is { GlideItemId: > 0 } gi) glideItems.Add((gi.Id, gi.GlideItemId));
        }
        TestContext.WriteLine($"{DataSets.Name}: glide items {glideItems.Count}; [{string.Join(" ", glideItems.Take(20).Select(g =>
            $"{g.Item}>{g.Row}:{glides.Find(g.Row)?.HeightLimit.ToString() ?? "no row"}"))}]");
        // the skill and its level 1 motion are in both data sets; the KMS table has no constant (the client default), GMS2 has it
        Assert.That(skillId, Is.EqualTo(SkillCast.HoldAttackSkillDefault));
        Assert.That(tables.HoldAttackSkillId, Is.EqualTo(skillId), "GameTables reads Constants HoldAttackSkillID");
        Assert.That(level, Is.Not.Null, "HoldAttackSkillID level 1");
        Assert.That(skill.KeyIsDown, Is.True, "keyIsDown: FUN_1417eed70 lets the chain's record follow its own skill (HoldAttack.KeyPollRuns)");
        Assert.That(level.Motions.Select(m => m.SequenceName), Does.Contain("Thief_Hold_Attack_01_A"));
        Assert.That(feature, Is.True, "feature HoldAttack on (KMS level 39, GMS2 41)");
        Assert.That(holdable.Count(p => p.Value), Is.GreaterThan(0), "npc models with Hold_Point nodes");
    }
}
