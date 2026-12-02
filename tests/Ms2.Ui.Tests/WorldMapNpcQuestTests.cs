using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.WorldMap;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The world map's npc quest lines (UIWorldMapDialog FUN_141b58f80, uiworldmapdialog.cpp:1162; IconInfo m_80): every field
/// with npcs shows the quests its npcs can start (kind 6-9, 10 when the level is short) and complete (1-4) or hold in
/// progress (5), through the display filter, the quest rules, the npc quest masks and the field's enter level. Over the
/// real quest, field and npc tables of each data set.
/// </summary>
[NonParallelizable]
[DataFixture]
public class WorldMapNpcQuestTests
{
    const string Kms = "MS2_DATA", Gms2 = "MS2_GMS2_DATA";
    const int FieldId = 2000001;

    static readonly PerDataSet<WorldMapQuestRig> rigs = new();
    static WorldMapQuestRig Rig(string env) => WorldMapQuestRig.For(rigs, env);

    static uint Tile(WorldMapQuestRig r, int npcField) => r.Meta.ParentFields.TryGetValue(npcField, out int p) ? (uint)p : (uint)npcField;

    /// <summary>The line the client writes for a quest of this kind (the block of the kind with the type tag, name and npc suffix).</summary>
    static string Expect(WorldMapQuestRig r, QuestData q, int kind, int npcField)
    {
        int block = kind switch { >= 1 and <= 4 => 0x720, 5 => 0x721, >= 6 and <= 9 => 0x722, _ => 0x723 };
        string state = q.Type switch { 0 => r.Names.Common(0x72a), 1 => r.Names.Common(0x72b), _ => "" };
        string suffix = r.Meta.ParentFields.ContainsKey(npcField) ? " (" + r.Names.MapName(npcField) + ")" : "";
        return r.Names.Common(block).Replace("{0}", state).Replace("{1}", r.Table.QuestName(q.Id)).Replace("{2}", suffix);
    }

    /// <summary>What the world map should list for the quest on the fields of its npc, without the code under test: the
    /// tile of each field the npc stands on that can be entered.</summary>
    static IEnumerable<(uint Tile, int NpcField)> Places(WorldMapQuestRig r, int npc, int continent, bool hideOther)
    {
        if (!r.Meta.NpcFields.TryGetValue(npc, out var fields)) yield break;
        foreach (int f in fields.Distinct())
        {
            uint tile = Tile(r, f);
            if (r.Map.FindField(tile) is not { } t || t.EnterAdminLevel > 0) continue;
            if (hideOther && t.Continent != continent) continue;
            if (!r.Masks.CheckNpc(f, npc, QuestMaskTable.NoQuests)) continue;
            yield return (tile, f);
        }
    }

    static bool Passes(WorldMapQuestRig r, QuestData q, int level, bool proper) =>
        q != null && !r.Table.IsTutorial(q.Chapter) && !q.HasProperty(3) && (ushort)q.Require.Level <= level + 1
        && !(proper && Math.Abs(q.Level - level) > 5);

    static string Where(IEnumerable<string> wrong) => string.Join("\n", wrong.Take(15)) + $"\n({wrong.Count()} wrong)";

    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void EveryQuestAnNpcCanStartIsListedOnItsFieldsTileWithTheKindOfItsLevel(string env)
    {
        var r = Rig(env);
        var wrong = new List<string>();
        int lines = 0, tooHigh = 0, noLine = 0;
        try
        {
            foreach (var (level, proper) in new[] { (1, false), (12, false), (12, true), (30, false), (50, false), (50, true), (99, false) })
            {
                r.Reset(); r.Lv = level;
                var w = r.Quests(); w.DisplayProper = proper;
                w.BuildNpcLines(level);
                int cont = r.Map.FindField(FieldId)?.Continent ?? 0;
                bool hide = r.Map.HideOtherWorldQuest(cont);
                foreach (var q in r.Table.Quests.Where(q => q.StartNpc > 0 && Passes(r, q, level, proper)))
                {
                    if (r.Rules.CanStart(q.Id, q.StartNpc) != true) continue;
                    int kind = (ushort)q.Require.Level > level ? 10 : WorldMapQuests.ByKind(q, 6, 7, 8, 9);
                    foreach (var (tile, nf) in Places(r, q.StartNpc, cont, hide))
                    {
                        var l = w.NpcLines(tile).FirstOrDefault(x => x.QuestId == q.Id);
                        if (l.QuestId != q.Id) { wrong.Add($"L{level} {q.Id} missing on {tile}"); noLine++; continue; }
                        if (l.Kind != kind) wrong.Add($"L{level} {q.Id} kind {l.Kind} want {kind}");
                        else if (l.Level != q.Level) wrong.Add($"L{level} {q.Id} level");
                        else lines++;
                        if (kind == 10) tooHigh++;
                    }
                }
                // every listed line has a quest the sweep above expects: no line for a hidden, tutorial or too-high quest
                foreach (var f in r.Meta.FieldNpcs.Keys.Select(f => Tile(r, f)).Distinct())
                    foreach (var l in w.NpcLines(f))
                    {
                        var q = r.Table.Quest(l.QuestId);
                        if (!Passes(r, q, level, proper)) wrong.Add($"L{level} {l.QuestId} listed on {f} but filtered");
                        if (l.Kind is >= 1 and <= 5) wrong.Add($"L{level} {l.QuestId} kind {l.Kind} with no record");
                        if (r.Map.FindField(f)?.EnterAdminLevel > 0) wrong.Add($"L{level} {l.QuestId} on admin field {f}");
                    }
            }
        }
        finally { r.Reset(); r.Lv = 99; }
        TestContext.WriteLine($"{env}: {lines} start lines, {tooHigh} too high, {noLine} missing");
        Assert.That(lines, Is.GreaterThan(100));
        Assert.That(wrong, Is.Empty, Where(wrong));
    }

    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void AStartedQuestIsListedOnItsCompleteNpcsFieldsInProgressOrCompletable(string env)
    {
        var r = Rig(env);
        var wrong = new List<string>();
        int done = 0, progress = 0;
        try
        {
            r.Reset(); r.Lv = 99;
            var w = r.Quests();
            var shown = r.Table.Quests.Where(q => q.CompleteNpc > 0 && Passes(r, q, 99, false)).ToList();
            foreach (var q in shown) r.Start(q.Id, q.Id % 2 == 0);
            w.BuildNpcLines(99);
            int cont = r.Map.FindField(FieldId)?.Continent ?? 0;
            bool hide = r.Map.HideOtherWorldQuest(cont);
            foreach (var q in shown)
            {
                bool complete = q.Id % 2 == 0;
                int kind = complete ? WorldMapQuests.ByKind(q, 1, 2, 3, 4) : 5;
                foreach (var (tile, nf) in Places(r, q.CompleteNpc, cont, hide))
                {
                    var l = w.NpcLines(tile).FirstOrDefault(x => x.QuestId == q.Id);
                    if (l.QuestId != q.Id) wrong.Add($"{q.Id} missing on {tile}");
                    else if (l.Kind != kind) wrong.Add($"{q.Id} kind {l.Kind} want {kind}");
                    else if (l.Text.Length == 0) wrong.Add($"{q.Id} empty text");
                    else if (complete) done++; else progress++;
                }
            }
            // a rewarded quest and one with no record have no completion line
            var q0 = shown[0];
            r.Reward(q0.Id);
            w.BuildNpcLines(99);
            foreach (var (tile, _) in Places(r, q0.CompleteNpc, cont, hide))
                Assert.That(w.NpcLines(tile).Any(x => x.QuestId == q0.Id && x.Kind <= 5), Is.False, "a rewarded quest");
        }
        finally { r.Reset(); r.Lv = 99; }
        TestContext.WriteLine($"{env}: {done} completable lines, {progress} in progress");
        Assert.That(done, Is.GreaterThan(500));
        Assert.That(progress, Is.GreaterThan(500));
        Assert.That(wrong, Is.Empty, Where(wrong));
    }

    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void TheLineTextIsTheKindsBlockWithTheTypeTagTheNameAndTheIndoorFieldsName(string env)
    {
        var r = Rig(env);
        var w = r.Quests();
        w.BuildNpcLines(99);
        int indoor = 0, outdoor = 0, checkedLines = 0;
        var wrong = new List<string>();
        foreach (uint tile in r.Meta.FieldNpcs.Keys.Select(f => Tile(r, f)).Distinct())
        {
            foreach (var l in w.NpcLines(tile))
            {
                var q = r.Table.Quest(l.QuestId);
                // a quest shows once on a tile: this npc field is the one the line names when its text matches
                bool named = Places(r, l.Kind <= 5 ? q.CompleteNpc : q.StartNpc, 0, false).Any(p => p.Tile == tile && Expect(r, q, l.Kind, p.NpcField) == l.Text);
                if (!named) wrong.Add($"{l.QuestId} on {tile}: '{l.Text}'");
                else { checkedLines++; if (l.Text.Contains(" (")) indoor++; else outdoor++; }
            }
        }
        TestContext.WriteLine($"{env}: {checkedLines} lines, {indoor} with an indoor suffix, {outdoor} without");
        Assert.That(indoor, Is.GreaterThan(2), "quests of npcs inside buildings carry the building's name");
        Assert.That(outdoor, Is.GreaterThan(20));
        Assert.That(wrong, Is.Empty, Where(wrong));
    }

    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void TheMembersOfAnNpcFieldsTileCarryTheLinesInEveryMode(string env)
    {
        var r = Rig(env);
        r.Reset(); r.Lv = 99;
        var w = r.Quests();
        w.BuildNpcLines(99);
        var o = new Dictionary<string, object>();
        uint tile = w.Map.Worlds.Values.SelectMany(t => t).Select(t => t.FieldId).First(f => w.NpcLines(f).Count > 0);
        w.Members(w.NpcLines(tile), o);
        var kinds = ((object[])o["questType"]).Cast<int>().ToArray();
        Assert.That(kinds, Is.Ordered, "sorted by kind");
        Assert.That(((object[])o["quest"]).Length, Is.EqualTo(kinds.Length));
        Assert.That(((object[])o["questLevel"]).Length, Is.EqualTo(kinds.Length));
    }

    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void TheControllersTilesCarryTheNpcQuestLinesAfterTheIconPacketInEveryMode(string env)
    {
        var r = Rig(env);
        r.Reset(); r.Lv = 99;
        var w = r.Quests();
        var (h, c) = WorldMapQuestModeTests.Open(r, w, 0);
        // the dialog asked for the lines itself when the icon packet arrived
        var tiles = r.Map.Worlds.Values.SelectMany(t => t).Where(t => w.NpcLines(t.FieldId).Count > 0).ToList();
        Assert.That(tiles.Count, Is.GreaterThan(10));
        int shown = 0;
        foreach (var tile in tiles)
        {
            if (c.TileObject(tile) is not { } o) continue;
            shown++;
            var quest = ((object[])o["quest"]).Cast<string>().ToArray();
            Assert.That(quest, Is.EqualTo(w.NpcLines(tile.FieldId).Select(l => l.Text)), $"the lines of tile {tile.FieldId}");
            Assert.That(((object[])o["questType"]).Length, Is.EqualTo(quest.Length));
            Assert.That(((object[])o["questLevel"]).Length, Is.EqualTo(quest.Length));
        }
        Assert.That(shown, Is.GreaterThan(5), "tiles with lines that the dialog shows");
        foreach (int mode in new[] { 1, 2, 0 })
        {
            c.OnCallback("OnRadioBtn", new object[] { mode });
            Assert.That(tiles.Any(t => c.TileObject(t) is { } o && ((object[])o["quest"]).Length > 0), Is.True, $"mode {mode} keeps the npc quest lines");
        }
        Assert.That(h.RT.Errors, Is.Empty);
        r.Reset();
    }

    /// <summary>
    /// Kind 10 (block 0x723, the quest wants more level) is never reached, in the client either: CollectNpcQuests lets a quest
    /// one level above the character through (nRange 1), but vfunc_1 (@0x1416c9e10) asks vfunc_o10_21 and CanAcceptQuest
    /// (@0x140745820), which refuses a level under the required one, so such a quest gets no start line.
    /// </summary>
    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void AQuestAboveTheCharactersLevelHasNoStartLine(string env)
    {
        var r = Rig(env);
        int candidates = 0, above = 0;
        try
        {
            foreach (int level in new[] { 10, 30, 50 })
            {
                r.Reset(); r.Lv = level;
                var w = r.Quests();
                w.BuildNpcLines(level);
                candidates += r.Table.Quests.Count(q => q.StartNpc > 0 && (ushort)q.Require.Level == level + 1);
                above += r.Meta.FieldNpcs.Keys.Select(f => Tile(r, f)).Distinct().Sum(t => w.NpcLines(t)
                    .Count(l => l.Kind == 10 || l.Kind >= 6 && (ushort)r.Table.Quest(l.QuestId).Require.Level > level));
            }
        }
        finally { r.Reset(); r.Lv = 99; }
        Assert.That(candidates, Is.GreaterThan(0), "quests one level above exist");
        Assert.That(above, Is.Zero);
    }

    /// <summary>FUN_141b58f80 (:1167): when the dialog's field is not in the field table (CFieldDataCli::Find fails) nothing is listed.</summary>
    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void NoNpcLinesWhenTheDialogsFieldIsNotInTheFieldTable(string env)
    {
        var r = Rig(env);
        r.Reset(); r.Lv = 99;
        var tiles = r.Meta.FieldNpcs.Keys.Select(f => Tile(r, f)).Distinct().ToList();
        var known = r.Quests();
        known.BuildNpcLines(99);
        Assert.That(tiles.Sum(t => known.NpcLines(t).Count), Is.GreaterThan(0));
        const int nowhere = 999_999_999;
        Assert.That(r.Map.FindField(nowhere), Is.Null);
        var lost = r.Quests(nowhere);
        lost.BuildNpcLines(99);
        Assert.That(tiles.Sum(t => lost.NpcLines(t).Count), Is.Zero);
    }

    /// <summary>
    /// Without the quest rules (a state that is not the live quest manager) vfunc_1 cannot be asked, so no start line is added;
    /// the completion lines (FUN_140746ba0 / FUN_140746850) read only the records and stay.
    /// </summary>
    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void WithoutTheQuestRulesTheCompletionLinesStayAndNoStartLineIsAdded(string env)
    {
        var r = Rig(env);
        try
        {
            r.Reset(); r.Lv = 99;
            var q = r.Table.Quests.First(q => q.CompleteNpc > 0 && Passes(r, q, 99, false) && Places(r, q.CompleteNpc, 0, false).Any());
            r.Start(q.Id, complete: true);
            var w = r.Quests();
            w.Rules = null;
            w.BuildNpcLines(99);
            var lines = r.Meta.FieldNpcs.Keys.Select(f => Tile(r, f)).Distinct().SelectMany(t => w.NpcLines(t)).ToList();
            Assert.That(lines.Where(l => l.Kind >= 6), Is.Empty, "no start line");
            var (tile, _) = Places(r, q.CompleteNpc, 0, false).First();
            Assert.That(w.NpcLines(tile).Any(l => l.QuestId == q.Id && l.Kind == WorldMapQuests.ByKind(q, 1, 2, 3, 4)), Is.True, "the completion line");
        }
        finally { r.Reset(); }
    }

    /// <summary>
    /// The npc lines take the dialog's field m_nField (FUN_141b69690 returns this+0x17c, set from GetFieldToShow at the load),
    /// not the world's field: an indoor field without a tile shows its outdoor field.
    /// </summary>
    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void TheNpcLinesReadTheFieldTheDialogShows(string env)
    {
        var r = Rig(env);
        r.Reset(); r.Lv = 99;
        var (indoor, outdoor) = r.Meta.ParentFields.OrderBy(kv => kv.Key)
            .Select(kv => (kv.Key, kv.Value)).First(p => r.Map.FindTile((uint)p.Key) == null && r.Map.FindTile((uint)p.Value) != null);
        var w = r.Quests();
        var (h, c) = WorldMapQuestModeTests.Open(r, w, 0, fieldId: indoor);
        Assert.That(w.FieldId, Is.EqualTo(outdoor), $"indoor {indoor}");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    /// <summary>
    /// The data-only part of the npc lines (the fields, their tiles and the npcs' quests) is read once: a second build for
    /// the same character allocates a small part of what the first one did and gives the same lines.
    /// </summary>
    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void ARepeatBuildReadsTheTablesOnce(string env)
    {
        var r = Rig(env);
        r.Reset(); r.Lv = 60;
        var w = r.Quests();
        var tiles = r.Meta.FieldNpcs.Keys.Select(f => Tile(r, f)).Distinct().ToList();
        w.BuildNpcLines(60);
        var first = tiles.SelectMany(t => w.NpcLines(t).Select(l => (t, l))).ToList();
        long before = GC.GetAllocatedBytesForCurrentThread();
        w.BuildNpcLines(60);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        var second = tiles.SelectMany(t => w.NpcLines(t).Select(l => (t, l))).ToList();
        r.Reset(); r.Lv = 99;
        TestContext.WriteLine($"{env}: {first.Count} lines, repeat build {bytes / 1024} KB");
        Assert.That(second, Is.EqualTo(first));
        // a build that reads the tables again allocates 1.7 MB (GMS2) to 4.6 MB (KMS); the character's checks (vfunc_1 once a quest) ~0.4 MB
        Assert.That(bytes, Is.LessThan(1024 * 1024));
    }
}
