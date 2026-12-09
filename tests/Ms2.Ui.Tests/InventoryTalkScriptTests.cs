using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The talk scripts the inventory's talk buttons begin without the npc (FUN_140856820(npc, kind), then BeginTalkWithoutNpc and the
/// window's open-dialog action): onClickItemEnchantTransform (0xa7dabf, EnchantTransformScriptID 10), onClickUnlimitedEnchant
/// (0xa7eb82, 10), onClickItemMerge (0xa7e618, MergeSmithScriptID 10) and onClickItemRemakeOption (MyPC::FUN_141528970: 0xa7dabc,
/// 0x1e). Without the script the client opens nothing, so each must be in the npc script table of both data sets.
/// </summary>
[DataFixture]
public class InventoryTalkScriptTests
{
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryInventoryTalkButtonHasItsScript(string env)
    {
        using var packs = new PackSet(DataSets.DirOf(env));
        var table = new NpcScriptTable(packs, new GameStrings(packs, "en"), e => FeatureElements.IsAvailable(packs, e));
        var missing = new List<string>();
        foreach (var (npc, script) in new[] { (0xa7dabf, 10), (0xa7eb82, 10), (0xa7e618, 10), (0xa7dabc, 0x1e) })
        {
            var s = table.Find(npc)?.ById(script);
            TestContext.Out.WriteLine($"{env}: npc {npc} script {script}: {(s == null ? "none" : s.Contents.Count + " pages")}");
            if (s == null) missing.Add($"{npc}:{script}");
        }
        Assert.That(missing, Is.Empty);
    }
}
