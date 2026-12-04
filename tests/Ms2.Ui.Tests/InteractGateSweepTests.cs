using System.Xml.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole list of interact rows that carry a gate the host answers, on every data set: homePrivilege (CInteractObject::
/// CheckHomePrivilege @0x1413fe040, interactobject.cpp:544), arena canInteractTeamId (CheckArenaTeam @0x1413fe120, :557), mastery
/// (HasRequiredMastery @0x1413fdd80, :495) and conditionAdditionalEffect (HasAnyRequiredItem @0x1413fe220, :575). CInteractObject::
/// vfunc_4 (@0x1413fd740, :391-419) refuses a row until every one of them holds; the home privilege is the own house's UGC group
/// listing the row in privilegeInteract (CHomePrivilege::FUN_14050d890, homeprivilege.cpp:87).
/// </summary>
[DataFixture]
public class InteractGateSweepTests
{
    static FieldEntity Entity(int rowId)
    {
        var raw = new XEntity { Id = "obj", ModelName = "MS2InteractObject", Name = "obj" };
        raw.Props["interactID"] = rowId.ToString();
        raw.Props["Position"] = "0, 0, 0";
        raw.Props["Rotation"] = "0, 0, 0";
        var flat = new FlatModel { Name = "MS2InteractMesh" };
        flat.Mixins.Add("MS2InteractObject");
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    static QuestMaskTable.QuestStatus Standing(int mode) => mode switch
    {
        1 => QuestMaskTable.QuestStatus.Active,
        2 => QuestMaskTable.QuestStatus.Completed,
        _ => QuestMaskTable.QuestStatus.Rewarded,
    };

    /// <summary>A host that satisfies every gate of the row except the four under test, and the object made from it as a state-1 one.</summary>
    internal static LiveInteractObjects Make(InteractObjectRow row, LiveInteractObjectsTests.Host host, out LiveInteractObject o)
    {
        foreach (var m in new[] { row.MaskUse })
            foreach (var rg in m.Ranges) host.Quests[rg.StartQuest] = Standing(rg.StartState);
        if (row.ItemCode != 0) host.Items[row.ItemCode] = Math.Max(row.ItemConsume, 1u);
        var live = new LiveInteractObjects(host, new InteractObjectTable(new Dictionary<int, InteractObjectRow> { [row.Id] = row }));
        live.Attach(new[] { Entity(row.Id) });
        o = live.All.Single();
        live.Apply(new InteractObjectMessage { Mode = InteractObjectMessage.ModeState, Name = o.Name, State = 1, Kind = o.Kind });
        return live;
    }

    /// <summary>A host with every gate of the row open: its house privilege, arena point, mastery grade and required effect.</summary>
    internal static LiveInteractObjectsTests.Host OpenHost(InteractObjectRow row)
    {
        var h = new LiveInteractObjectsTests.Host();
        if (row.HomePrivilegeCheck != 0) h.HomePrivilegeRows.Add(row.Id);
        if (row.CanInteractTeamId != 0) h.OwnPvpPoint = row.CanInteractTeamId;
        if (row.MasteryType != 0 && row.MasteryValue > 0) h.Mastery[row.MasteryType] = row.MasteryValue;
        if (row.ConditionEffects.Length > 0) h.Effects.Add(row.ConditionEffects[^1]);
        return h;
    }

    internal static bool Drivable(InteractObjectRow row) =>
        row.Type != InteractObjectMessage.KindWatchTower && row.Type != InteractObjectMessage.KindGathering
        && (!row.MaskUse.IsSatisfied || row.MaskUse.Enable != 0 && row.MaskUse.Ranges.All(r => r.StartState is >= 1 and <= 3))
        && row.MaskUse.Ranges.Select(r => r.StartQuest).Distinct().Count() == row.MaskUse.Ranges.Count;

    /// <summary>Every row with a gate: refused while the gate fails, used once it holds (the other gates held).</summary>
    [Test]
    [GameData]
    public void EveryGatedInteractRowIsRefusedUntilItsGateHolds()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = InteractObjectTable.Shared(packs);
        int home = 0, arena = 0, mastery = 0, effects = 0, driven = 0, outOfScope = 0;
        var problems = new List<string>();
        foreach (var row in table.Rows.OrderBy(r => r.Id))
        {
            bool hHome = row.HomePrivilegeCheck != 0, hArena = row.CanInteractTeamId != 0, hMastery = row.MasteryType != 0 && row.MasteryValue > 0,
                hEffects = row.ConditionEffects.Length > 0;
            if (hHome) home++;
            if (hArena) arena++;
            if (hMastery) mastery++;
            if (hEffects) effects++;
            if (!(hHome || hArena || hMastery || hEffects)) continue;
            if (!Drivable(row)) { outOfScope++; continue; }
            driven++;

            LiveInteractObjectsTests.Host Open() => OpenHost(row);
            string Name(string what) => $"row {row.Id} {what}";
            var all = Make(row, Open(), out var o);
            if (!all.CanUse(o)) problems.Add(Name("with every gate open: refused"));
            if (hHome)
            {
                var h = Open(); h.HomePrivilegeRows.Clear();
                if (Make(row, h, out var o1).CanUse(o1)) problems.Add(Name("without the house privilege: used"));
            }
            if (hArena)
            {
                var h = Open(); h.OwnPvpPoint = row.CanInteractTeamId + 1;
                if (Make(row, h, out var o1).CanUse(o1)) problems.Add(Name("on another arena point: used"));
            }
            if (hMastery)
            {
                var h = Open(); h.Mastery[row.MasteryType] = row.MasteryValue - 1;
                if (Make(row, h, out var o1).CanUse(o1)) problems.Add(Name("below the mastery grade: used"));
            }
            if (hEffects)
            {
                var h = Open(); h.Effects.Clear();
                if (Make(row, h, out var o1).CanUse(o1)) problems.Add(Name("without the additional effect: used"));
            }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {table.Count} interact rows; homePrivilege {home}, arena team {arena}, mastery {mastery}, " +
            $"required effects {effects}; {driven} driven, {outOfScope} not driven (gathering, watch tower, undrivable quest mask); {problems.Count} differences");
        Assert.That(driven, Is.GreaterThan(0));
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }

    /// <summary>Every UGC map file: the table's privilegeInteract answer equals an independent read of the xml, for every listed row id
    /// and for a row id no group lists; the homePrivilege rows are counted by whether any group lists them.</summary>
    [Test]
    [GameData]
    public void TheUgcGroupsListTheHomePrivilegeInteractRows()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = InteractObjectTable.Shared(packs);
        var ugc = new UgcMapTable(packs);
        var listed = new HashSet<int>();
        int maps = 0, groups = 0, entries = 0, unknownRow = 0, notHomeRow = 0;
        var problems = new List<string>();
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("ugcmap/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(entry), out int mapId)) continue;
            var doc = XDocument.Parse(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", entry)).TrimStart('﻿'));
            if (doc.Root is not { Name.LocalName: "ugcmap" } root) continue;
            maps++;
            foreach (var g in root.Elements("group"))
            {
                groups++;
                int no = int.TryParse((string)g.Attribute("no"), out int n) ? n : 0;
                foreach (var t in ((string)g.Attribute("privilegeInteract") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!int.TryParse(t.Trim(), out int id)) continue;
                    entries++;
                    listed.Add(id);
                    if (!ugc.HasInteractPrivilege(mapId, no, id)) problems.Add($"map {mapId} group {no} lists {id}: the table says no");
                    var row = table.Get(id);
                    if (row == null) unknownRow++;
                    else if (row.HomePrivilegeCheck == 0) notHomeRow++;
                }
                if (ugc.HasInteractPrivilege(mapId, no, -1)) problems.Add($"map {mapId} group {no}: -1 granted");
            }
            if (ugc.HasInteractPrivilege(mapId, int.MinValue, 1)) problems.Add($"map {mapId}: a group no group has granted");
        }
        int homeRows = table.Rows.Count(r => r.HomePrivilegeCheck != 0), homeListed = table.Rows.Count(r => r.HomePrivilegeCheck != 0 && listed.Contains(r.Id));
        TestContext.Progress.WriteLine($"{DataSets.Var}: {maps} ugc maps, {groups} groups, {entries} privilegeInteract entries ({listed.Count} distinct rows; {unknownRow} without an interact row, " +
            $"{notHomeRow} on a row with no homePrivilege check); {homeRows} homePrivilege rows, {homeListed} of them listed by a group; {problems.Count} differences");
        Assert.That(ugc.HasInteractPrivilege(-5, 0, 1), Is.False);
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }
}
