using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The UIObject::vfunc_45 text link methods (uiobject.cpp:115-200) in <see cref="UiController.GetUserData"/>: the world
/// map, the quest log, the two dictionaries and the dungeon room window, each through the model's host hook; the pet
/// collection tab stays out (no pet window). The ids are the first argument, a string from the movie's split event text
/// (TooltipManager.showTooltipTextLinkEvent), read the way ASData::FUN_1422b8d30 and ParseUInt read it.
/// </summary>
[DataFixture]
public class TextLinkTests
{
    /// <summary>A controller of a movie with no getUserData of its own (the base UIObject one).</summary>
    sealed class Plain : UiController
    {
        public override string Movie => "shop";
        protected override string EntityMethod => "alignment";
    }

    /// <summary>A host without a movie: GetUserData reads the model's hooks only.</summary>
    static (UiModel, Plain) Rig()
    {
        var model = new UiModel(GameTables.Empty);
        var c = new Plain();
        _ = new UiHost(new Player(new Runtime(), new JsonObject { ["movie"] = "shop" }), c, model);
        return (model, c);
    }

    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static PackSet Packs()
    {
        if (packs == null)
        {
            packs = TestData.Packs(DataSets.Dir());
            tables = GameTables.Shared(packs, "en");
        }
        return packs;
    }

    [Test]
    public void EachBaseLinkMethodCallsItsHookWithTheLinksFirstField()
    {
        var (m, c) = Rig();
        var worlds = new List<int>();
        var quests = new List<int>();
        var dictionary = new List<(int Tab, string Search)>();
        var dungeons = new List<int>();
        m.OpenWorldMapAtField = worlds.Add;
        m.OpenQuestLogAtQuest = quests.Add;
        m.QuestLinkAvailable = _ => true;
        m.OpenDictionaryTabWithSearch = (tab, search) => dictionary.Add((tab, search));
        m.NpcFriendly = _ => 1;
        m.OpenDungeonRoom = dungeons.Add;
        var petGroups = new List<int>();
        m.OpenPetCollectGroup = petGroups.Add;

        Assert.That(c.GetUserData("worldmap", new object[] { "2000001" }), Is.Null);
        Assert.That(c.GetUserData("quest", new object[] { "300" }), Is.Null);
        Assert.That(c.GetUserData("itemdictionary", new object[] { "101" }), Is.Null);
        Assert.That(c.GetUserData("npcdictionary", new object[] { "202" }), Is.Null);
        Assert.That(c.GetUserData("dungeon", new object[] { "110000" }), Is.Null);
        Assert.That(c.GetUserData("petCollectGroup", new object[] { "7" }), Is.Null);

        Assert.That(worlds, Is.EqualTo(new[] { 2000001 }));
        Assert.That(quests, Is.EqualTo(new[] { 300 }));
        Assert.That(dictionary, Is.EqualTo(new[] { (3, ""), (1, "") }), "the item tab 3, the friendly npc tab 1; the empty tables give no names");
        Assert.That(dungeons, Is.EqualTo(new[] { 110000 }));
        Assert.That(petGroups, Is.EqualTo(new[] { 7 }), "the pet window's OpenCollectTab(7) (uiobject.cpp:169-174)");
    }

    /// <summary>
    /// The first field is the id and it is read like ASData::FUN_1422b8d30 (asdata.cpp:291-305: only a string, the head) and
    /// ParseUInt (packetlogger.cpp:150: atoi, which clamps an overflow). Extra fields are left; a number or a missing argument
    /// gives "" and 0.
    /// </summary>
    [Test]
    public void TheFirstFieldIsTheIdAndItIsAtoiOfAString()
    {
        var (m, c) = Rig();
        var worlds = new List<int>();
        m.OpenWorldMapAtField = worlds.Add;
        c.GetUserData("worldmap", new object[] { "  +2000001xyz" });     // atoi: the leading number
        c.GetUserData("worldmap", new object[] { 2000001 });             // a number is not a string
        c.GetUserData("worldmap", Array.Empty<object>());                // no field
        c.GetUserData("worldmap", new object[] { "2000002", "9" });      // the head only
        c.GetUserData("worldmap", new object[] { "99999999999" });       // atoi clamps an overflow to INT_MAX
        c.GetUserData("worldmap", new object[] { "-99999999999" });      // and to INT_MIN
        c.GetUserData("worldmap", new object[] { "\u00a07" });          // isspace in the C locale: no-break space is not one
        c.GetUserData("worldmap", new object[] { "\t\n 8" });            // tab and newline are
        Assert.That(worlds, Is.EqualTo(new[] { 2000001, 0, 0, 2000002, int.MaxValue, int.MinValue, 0, 8 }));
    }

    [Test]
    public void AQuestLinkWithoutItsLogDoesNothingAndOneWithoutAnAvailableQuestShowsTheNotice()
    {
        var (m, c) = Rig();
        var notices = new List<string>();
        m.ShowCommonNotice = notices.Add;
        c.GetUserData("quest", new object[] { "5" });                    // no OpenQuestLogAtQuest: GetDialog null, nothing
        Assert.That(notices, Is.Empty);

        var opened = new List<int>();
        m.OpenQuestLogAtQuest = opened.Add;
        m.QuestLinkAvailable = id => id == 5;
        c.GetUserData("quest", new object[] { "5" });
        c.GetUserData("quest", new object[] { "6" });
        c.GetUserData("quest", new object[] { "not a number" });         // 0
        Assert.That(opened, Is.EqualTo(new[] { 5 }));
        Assert.That(notices, Is.EqualTo(new[]
        {
            "s_quest_dialog_unknown_quest", "s_quest_dialog_unknown_quest",
        }));
    }

    [Test]
    public void TheNpcDictionaryTabFollowsFindNpcDatasFriendlyFlag()
    {
        var (m, c) = Rig();
        var calls = new List<(int Tab, string Search)>();
        m.OpenDictionaryTabWithSearch = (tab, search) => calls.Add((tab, search));
        m.NpcFriendly = id => id switch { 1 => 2, 2 => 0, _ => null };
        c.GetUserData("npcdictionary", new object[] { "1" });
        c.GetUserData("npcdictionary", new object[] { "2" });
        c.GetUserData("npcdictionary", new object[] { "3" });            // FindNpcData null: nothing
        Assert.That(calls, Is.EqualTo(new[] { (1, ""), (2, "") }));
    }

    [Test]
    public void EveryLinkMethodDoesNothingWithoutItsDialog()
    {
        var (_, c) = Rig();                                            // no hook of the model is set
        foreach (var name in new[] { "worldmap", "quest", "itemdictionary", "npcdictionary", "petCollectGroup", "dungeon" })
            Assert.That(c.GetUserData(name, new object[] { "1" }), Is.Null, name);
    }

    /// <summary>The dictionary searches by the client's names: the item's string table 1 name and the npc's title and name
    /// (FUN_1401aa6a0), the same texts UIGameDictionaryDialog's entries carry.</summary>
    [Test]
    [GameData]
    public void TheDictionarySearchesByTheClientsNames()
    {
        var p = Packs();
        var m = new UiModel(tables);
        var c = new Plain();
        _ = new UiHost(new Player(new Runtime(), new JsonObject { ["movie"] = "shop" }), c, m);
        var calls = new List<(int Tab, string Search)>();
        m.OpenDictionaryTabWithSearch = (tab, search) => calls.Add((tab, search));
        var npcs = NpcTable.For(p, "en");
        m.NpcFriendly = id => npcs.Find(id)?.Friendly;

        int itemId = new GameStrings(p, "en").Table("itemname", "name").Keys.Select(int.Parse)
            .FirstOrDefault(id => m.Tables.ItemName(id).Length != 0);
        Assert.That(itemId, Is.Not.Zero, "an item with a name");
        c.GetUserData("itemdictionary", new object[] { itemId.ToString() });
        Assert.That(calls.Single(), Is.EqualTo((3, m.Tables.ItemName(itemId))));

        var npc = npcs.Rows.FirstOrDefault(r => r.Friendly > 0) ?? npcs.Rows.FirstOrDefault();
        Assert.That(npc, Is.Not.Null, "an npc row");
        calls.Clear();
        c.GetUserData("npcdictionary", new object[] { npc.Id.ToString() });
        Assert.That(calls.Single().Tab, Is.EqualTo(npc.Friendly > 0 ? 1 : 2));
        Assert.That(calls.Single().Search, Is.EqualTo(m.Tables.NpcNameWithTitle(npc.Id)));
    }

    // ---- a click on a $map$ link in the quest log's story (the real movie) --------------------------------------------

    static AsTextField Story(AsDisplayObject o)
    {
        if (o is AsTextField t && t.InstanceName == "story" && t.Parent?.InstanceName == "m_container") return t;
        if (o is AsContainer c) foreach (var k in c.Children) if (Story(k) is { } r) return r;
        return null;
    }

    /// <summary>
    /// A field id and the world map link its $map$ bold word makes (reservedwordtable.cpp:1022-1037), from the first field
    /// of the world map table that has search info and a name.
    /// </summary>
    static (int Field, string Html) MapLink(QuestTable quests, PackSet p)
    {
        var meta = FieldMeta.Load(p);
        var map = Ms2.Ui.WorldMap.WorldMapTable.Load(p, tables.MapName, id => meta.ParentFields.TryGetValue(id, out int parent) ? parent : null);
        foreach (int id in map.Fields.Keys)
        {
            string html = quests.Words.GetWorldMapLink(id, "#5c2b00");
            if (html.Contains("event:worldmap,", StringComparison.Ordinal) && tables.MapName(id) is { Length: > 0 }) return (id, html);
        }
        Assert.Ignore("the data has no field with world map search info");
        return default;
    }

    /// <summary>
    /// A left click on the world map link the client builds for a $map$ word in the quest log's story text asks
    /// getUserData "worldmap" with the field (TooltipManager.showTooltipTextLinkEvent), which opens the world map on it
    /// (UIObject::vfunc_45, uiobject.cpp:131-137); a click beside it opens nothing.
    /// </summary>
    [Test]
    [GameData]
    public void AClickOnAMapLinkInAQuestStoryOpensTheWorldMapOnThatField()
    {
        var p = Packs();
        var strings = new GameStrings(p, "en");
        var quests = QuestTable.Load(p, strings.Languages, LobbyFeatures.LocaleOf(p), _ => true);
        var (field, link) = MapLink(quests, p);
        var opened = new List<int>();
        var model = new UiModel(tables) { OpenWorldMapAtField = opened.Add };
        var c = new QuestDialogController();
        var (rt, player) = TestData.Movies(p).Open(c.Movie, r => r.Budget = 20_000_000);
        player.StageW = 1920; player.StageH = 1080;
        var h = new UiHost(player, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) player.Tick();

        string story = "Before " + link + " after";
        h.Invoke(h.Child("m_questInfo"), "setData", h.Obj(("id", 1u), ("title", "A quest"), ("level", ""), ("date", ""),
            ("story", story), ("disableGiveup", 1), ("main", true)));
        for (int i = 0; i < 3; i++) player.Tick();
        var tf = Story(h.Player.Root);
        Assert.That(tf, Is.Not.Null, "the story field");
        Assert.That(tf.Text, Does.Contain("Before"), "the story's text is drawn");

        int at = tf.Text.IndexOf("Before", StringComparison.Ordinal);
        var before = tf.getCharBoundaries(at);
        Assert.That(before, Is.Not.Null);
        (double X, double Y)? hit = null;
        for (int i = 0; i < tf.Text.Length && hit == null; i++)
        {
            var b = tf.getCharBoundaries(i);
            if (b == null) continue;
            double cx = b.x + b.width / 2, cy = b.y + b.height / 2;
            if (tf.EventLinkAt(cx, cy) is { } text && text.StartsWith("worldmap,", StringComparison.Ordinal)) hit = (cx, cy);
        }
        Assert.That(hit, Is.Not.Null, "the story holds the world map link");
        var (gx, gy) = tf.LocalToGlobal(hit.Value.X, hit.Value.Y);
        h.Player.Click(gx, gy);
        for (int i = 0; i < 3; i++) player.Tick();
        Assert.That(opened, Is.EqualTo(new[] { field }), "the link's field is what the world map opens on");

        // a click beside the link opens nothing more
        var (bx, by) = tf.LocalToGlobal(before.x + before.width / 2, before.y + before.height / 2);
        h.Player.Click(bx, by);
        for (int i = 0; i < 3; i++) player.Tick();
        Assert.That(opened, Has.Count.EqualTo(1));
        Assert.That(rt.Errors, Is.Empty);
    }

    static IEnumerable<int> QuestIds(QuestTable t)
    {
        foreach (int chapter in t.ChapterIds)
            foreach (uint id in t.QuestIdsByChapter(chapter)) yield return (int)id;
    }

    /// <summary>
    /// A click on the quest link a $quest$ word in the story makes (reservedwordtable.cpp:1049-1058) asks getUserData
    /// "quest" with the quest; the handler focuses the log once HasAvailable says the quest is there (uiobject.cpp:138-148).
    /// </summary>
    [Test]
    [GameData]
    public void AClickOnAQuestLinkInAQuestStoryAsksTheQuestLog()
    {
        var p = Packs();
        var strings = new GameStrings(p, "en");
        var quests = QuestTable.Load(p, strings.Languages, LobbyFeatures.LocaleOf(p), _ => true);
        int quest = QuestIds(quests).FirstOrDefault(id => quests.QuestName(id).Length != 0);
        if (quest == 0) Assert.Ignore("the data has no named quest");
        var opened = new List<int>();
        var model = new UiModel(tables) { QuestLinkAvailable = _ => true, OpenQuestLogAtQuest = opened.Add };
        var c = new QuestDialogController();
        var (rt, player) = TestData.Movies(p).Open(c.Movie, r => r.Budget = 20_000_000);
        player.StageW = 1920; player.StageH = 1080;
        var h = new UiHost(player, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) player.Tick();

        string link = quests.Words.ReplaceBoldWords($"$quest:{quest}$");
        Assert.That(link, Does.Contain($"event:quest,{quest}"));
        h.Invoke(h.Child("m_questInfo"), "setData", h.Obj(("id", 1u), ("title", "A quest"), ("level", ""), ("date", ""),
            ("story", link), ("disableGiveup", 1), ("main", true)));
        for (int i = 0; i < 3; i++) player.Tick();
        var tf = Story(h.Player.Root);
        Assert.That(tf, Is.Not.Null, "the story field");
        (double X, double Y)? hit = null;
        for (int i = 0; i < tf.Text.Length && hit == null; i++)
        {
            var b = tf.getCharBoundaries(i);
            if (b == null) continue;
            double cx = b.x + b.width / 2, cy = b.y + b.height / 2;
            if (tf.EventLinkAt(cx, cy) is { } text && text.StartsWith("quest,", StringComparison.Ordinal)) hit = (cx, cy);
        }
        Assert.That(hit, Is.Not.Null, "the story holds the quest link");
        var (gx, gy) = tf.LocalToGlobal(hit.Value.X, hit.Value.Y);
        h.Player.Click(gx, gy);
        for (int i = 0; i < 3; i++) player.Tick();
        Assert.That(opened, Is.EqualTo(new[] { quest }));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>
    /// The quest log focuses the quest it opens on (m_188, OnLoadInit, uiquestdialog.cpp:316-331): its tab, its sub-tab and
    /// the row selection, the same calls the "quest" link makes on a log that is already open (FocusQuest, :814-830).
    /// </summary>
    [Test]
    [GameData]
    public void TheQuestLogOpensOnTheFocusedQuest()
    {
        var p = Packs();
        var strings = new GameStrings(p, "en");
        var quests = QuestTable.Load(p, strings.Languages, LobbyFeatures.LocaleOf(p), _ => true);
        // a quest on another tab than the epic one, which the log opens on
        int quest = QuestIds(quests).FirstOrDefault(id => quests.Quest(id)?.Type == 9);
        if (quest == 0) quest = QuestIds(quests).FirstOrDefault(id => quests.Quest(id)?.Type is 1 or 2 or 6 or 8);
        if (quest == 0) Assert.Ignore("the data has no quest on another tab");
        var log = new QuestLog(quests, new NoQuestState(1)) { Focus = quest };
        var c = new QuestDialogController { Log = log };
        var (rt, player) = TestData.Movies(p).Open(c.Movie, r => r.Budget = 20_000_000);
        player.StageW = 1920; player.StageH = 1080;
        var h = new UiHost(player, c, new UiModel(tables));
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) player.Tick();
        int tab = log.TabOfQuest(quest);
        Assert.That(c.GetTab(), Is.EqualTo(tab), "the quest's tab");
        Assert.That(c.GetSubTab(), Is.EqualTo(0), "a quest that is neither active nor rewarded: the startable sub-tab");
        Assert.That(log.Focus, Is.Zero, "the focus is read once");
        Assert.That(rt.Errors, Is.Empty);
    }
}
