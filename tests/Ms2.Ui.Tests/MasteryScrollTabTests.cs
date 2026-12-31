using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UIMasteryDialog's main tab 3, the magic scroll recipes (UpdateMagicScrollList @0x140eb3460, UpdateMagicScrollPage @0x140eb4210,
/// CraftMagicScroll @0x140eb5e60, OnMagicScrollCraftConfirm @0x140eb4d40, GetMaxCraftCount kind 1 @0x140eb6d40) over the real
/// uimasterydialog movie and the data set's enchantScrollRecipe.xml.
/// </summary>
[DataFixture]
public class MasteryScrollTabTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        if (packs == null)
        {
            packs = TestData.Packs(DataSets.Dir());
            src = TestData.Movies(packs);
            tables = new GameTables(packs, "en");
        }
        return tables;
    }

    /// <summary>The first recipe the table has, with the filter that lists it (type 1..4, slot, rank 4..6).</summary>
    static (EnchantScrollRecipe Recipe, int Type, int Slot, int Rank) AnyRecipe()
    {
        var t = Tables().EnchantScrolls;
        for (int type = 1; type <= 4; type++)
            for (int rank = 4; rank <= 6; rank++)
                for (int slot = 0; slot <= 10; slot++)
                    if (t.FindRecipes(type, slot, rank).FirstOrDefault(r => r.Slot == slot) is { } r) return (r, type, slot, rank);
        Assert.Ignore("the data set has no scroll recipe");
        return default;
    }

    sealed class Rig
    {
        public readonly MasteryController C;
        public readonly UiModel Model;
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Notices = new();
        public readonly List<int> Sent = new();
        public UiHost Host;
        public Runtime RT;

        public Rig(bool load = true, GameTables t = null)
        {
            t ??= Tables();
            C = new() { Table = t.MasteryRecipes, Data = new MasteryData() };
            Model = new(t) { HasLocalPlayer = true };
            foreach (int f in new[] { 0x5a, 0x7c, 0x7d, 0x7e, 0x7f }) Model.Features.Add(f);
            Model.Player.Mesos = 1_000_000_000;
            C.ShowBox = Boxes.Add;
            C.Notice = Notices.Add;
            C.SendScrollCraft += Sent.Add;
            if (load) Load();
        }

        public void Load()
        {
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
            RT = rt;
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, C.Movie + " load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 5; i++) p.Tick();
        }

        public object Control => Host.Child("m_magicScrollControl");

        public void OpenTab3(int sub)
        {
            Host.Invoke(Host.Child("m_mainTab"), "setSelectedButtonByIndex", 3);
            C.OnCallback("onSelectCategory", new object[] { 3 });
            Host.Set(Host.Child("m_subTab"), "selectedIndex", sub);
        }

        public int ListLength() => Rt.ToInt32(Host.Get(Host.Get(Host.Child("m_objectList"), "dataProvider"), "length"));
    }

    /// <summary>The controls of the mastery window that guides point at (the tab buttons that are not the first, the bar of the masteries
    /// of the tab, the list's scroll bar).</summary>
    static readonly string[] GuideNames = ["m_manufacturing", "m_leisure", "m_subTab", "m_scrollBar"];

    /// <summary>The window drawn by the engine over a controller of the same kind of model as the movie's.</summary>
    static (UiController C, ProgressHand Hand) Drawn(Rig like)
    {
        var c = new MasteryController { Table = Tables().MasteryRecipes, Data = new MasteryData() };
        var hand = new ProgressHand(c, like.Model, false, () => { var h = new MasteryWindowHost(c); return (h, h.Window); }, _ => throw new InvalidOperationException("no phone"));
        return (c, hand);
    }

    [Test, GameData]
    public void AGuideFindsTheMasteryWindowsTabsAndBars([Values(0, 1, 2, 3)] int tab)
    {
        var movie = new Rig();
        var (c, hand) = Drawn(movie);
        movie.C.OnCallback("onSelectCategory", [tab]);
        movie.Host.Player.Tick();
        c.OnCallback("onSelectCategory", [tab]);
        hand.Run(0.2);
        int seen = 0;
        foreach (string name in GuideNames)
        {
            var (a, b) = (GuidePlaces.Of(movie.Host, name), GuidePlaces.Of(c.Host, name));
            Assert.That(b.HasValue, Is.EqualTo(a.HasValue), $"tab {tab} {name}: movie {a}, drawn {b}");
            if (a is not { } want || b is not { } got) continue;
            seen++;
            Assert.That(got.X, Is.EqualTo(want.X).Within(1), $"tab {tab} {name}: movie {want}, drawn {got}");
            Assert.That(got.Y, Is.EqualTo(want.Y).Within(1), $"tab {tab} {name}: movie {want}, drawn {got}");
        }
        Assert.That(seen, Is.GreaterThanOrEqualTo(3), "the movie names the tab buttons, the bar and the scroll bar");
        Assert.That(GuidePlaces.Of(c.Host, "m_noSuchControl"), Is.Null);
    }

    [Test, GameData]
    public void ATypeSlotAndGradeListTheTablesRecipes()
    {
        var (rec, type, slot, rank) = AnyRecipe();
        var r = new Rig();
        r.OpenTab3(type - 1);
        r.Host.Invoke(r.Control, "setSelectedSlotIndex", slot - 1);
        r.Host.Invoke(r.Control, "setSelectedGradeIndex", rank - 4);
        r.C.OnCallback("onChangeFilter", new object[0]);
        var expected = Tables().EnchantScrolls.FindRecipes(type, slot, rank).Count(x => x.Slot == slot);
        Assert.That(expected, Is.GreaterThan(0));
        Assert.That(r.ListLength(), Is.EqualTo(expected), "one row per recipe of the filter");
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void AFilterWithoutRecipesShowsTheMessageAndItsOkRestoresTheFilter()
    {
        var (_, type, slot, rank) = AnyRecipe();
        var r = new Rig();
        r.OpenTab3(type - 1);
        r.Host.Invoke(r.Control, "setSelectedSlotIndex", slot - 1);
        r.Host.Invoke(r.Control, "setSelectedGradeIndex", rank - 4);
        r.C.OnCallback("onChangeFilter", new object[0]);
        r.Boxes.Clear();
        // a slot and grade of this type the table has no recipe for
        int empty = -1, emptyGrade = rank;
        for (int g = 4; g <= 6 && empty < 0; g++)
            for (int sl = 0; sl < 6 && empty < 0 && Tables().EnchantScrolls.HasRecipe(type, g); sl++)
                if (!Tables().EnchantScrolls.FindRecipes(type, sl + 1, g).Any()) { empty = sl; emptyGrade = g; }
        if (empty < 0) Assert.Ignore("every slot and grade has a recipe");
        r.Host.Invoke(r.Control, "setSelectedGradeIndex", emptyGrade - 4);
        r.Host.Invoke(r.Control, "setSelectedSlotIndex", empty);
        r.C.OnCallback("onChangeFilter", new object[0]);
        Assert.That(r.Boxes, Has.Count.EqualTo(1), "the no recipe message");
        Assert.That(r.ListLength(), Is.Zero);
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(Rt.ToInt32(r.Host.Invoke(r.Control, "getSelectedSlotIndex")), Is.EqualTo(slot - 1), "the OK puts the last slot back");
        Assert.That(r.ListLength(), Is.GreaterThan(0));
    }

    [Test, GameData]
    public void TheRecipePageIsSetAndTheCraftBoxOpensWithTheRecipeId()
    {
        var (rec, type, slot, rank) = AnyRecipe();
        var r = new Rig();
        r.OpenTab3(type - 1);
        r.Host.Invoke(r.Control, "setSelectedSlotIndex", slot - 1);
        r.Host.Invoke(r.Control, "setSelectedGradeIndex", rank - 4);
        r.C.OnCallback("onChangeFilter", new object[0]);
        r.C.OnCallback("onSelectList", new object[] { rec.Id });
        r.C.OnCallback("onCraftOk", new object[] { rec.Id });
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        Assert.That(r.Boxes[0].Type, Is.EqualTo(0x23));
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TooFewMesosShowTheNoticeAndNoBox()
    {
        var (rec, _, _, _) = AnyRecipe();
        var r = new Rig(load: false);
        r.Model.Player.Mesos = rec.Meso - 1;
        if (rec.Meso == 0) Assert.Ignore("the recipe costs no mesos");
        new UiHost(new Player(new Runtime(), new System.Text.Json.Nodes.JsonObject
        {
            ["movie"] = "t", ["stage"] = new System.Text.Json.Nodes.JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new System.Text.Json.Nodes.JsonObject(), ["root"] = new System.Text.Json.Nodes.JsonObject(),
        }), r.C, r.Model);
        r.C.CraftMagicScroll(rec.Id);
        Assert.That(r.Boxes, Is.Empty);
        Assert.That(r.Notices, Has.Count.EqualTo(1));
    }

    /// <summary>The count box starts the scroll craft (Type 1, Total, Done 1); each finished cast sends EnchantScroll mode 4's recipe
    /// and queues the next while the total and the ingredients last.</summary>
    [Test, GameData]
    public void TheConfirmStartsAScrollCraftAndEachCastSendsTheRecipe()
    {
        var (rec, type, slot, rank) = AnyRecipe();
        var r = new Rig();
        r.OpenTab3(type - 1);
        r.C.ItemCountRank = (_, _) => 1_000_000;
        r.C.ItemCountByTag = _ => 1_000_000;
        r.C.ItemCount = _ => 1_000_000;
        r.C.CountInput = _ => "2";
        r.C.CraftMagicScroll(rec.Id);
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(r.C.CraftState, Is.EqualTo((1, 2, 1, true)));
        r.C.OnCastingFinished();
        Assert.That(r.Sent, Is.EqualTo(new[] { rec.Id }));
        Assert.That(r.C.CraftState.Done, Is.EqualTo(2));
        r.C.OnCastingFinished();
        Assert.That(r.Sent, Is.EqualTo(new[] { rec.Id, rec.Id }));
        Assert.That(r.C.CraftState.Pending, Is.False, "the total is done");
    }

    [Test, GameData]
    public void TheCraftableCountFollowsTheMesosAndTheIngredients()
    {
        var (rec, _, _, _) = AnyRecipe();
        var r = new Rig(load: false);
        r.C.ItemCountRank = (_, _) => 1_000_000;
        r.C.ItemCountByTag = _ => 1_000_000;
        new UiHost(new Player(new Runtime(), new System.Text.Json.Nodes.JsonObject
        {
            ["movie"] = "t", ["stage"] = new System.Text.Json.Nodes.JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new System.Text.Json.Nodes.JsonObject(), ["root"] = new System.Text.Json.Nodes.JsonObject(),
        }), r.C, r.Model);
        Assert.That(r.C.MaxCraftCount(MasteryController.CraftScroll, 0x7fffffff), Is.Zero, "no recipe");
        int rich = r.C.MaxScrollCraftCount(rec.Id);
        Assert.That(rich, Is.GreaterThan(0));
        Assert.That(rich, Is.LessThanOrEqualTo(1000));
        r.C.ItemCountRank = (_, _) => 0;
        r.C.ItemCountByTag = _ => 0;
        if (rec.Ingredients.Count > 0) Assert.That(r.C.MaxScrollCraftCount(rec.Id), Is.Zero, "no ingredients");
    }

    [Test]
    public void AnItemWithAnIngredientsStringTagIsTheRecipesIngredient()
    {
        // FUN_140eb6660: the page is redone for an item whose string tag an ingredient asks for, or whose id it is
        string tagName = "FreeChannelChatCoupon";
        int tag = ItemTags.ByName(tagName);
        var rec = new EnchantScrollRecipe { Ingredients = new[] { new MasteryRecipeTable.Ingredient(0, 1, tag), new MasteryRecipeTable.Ingredient(500, 1) } };
        var data = new Dictionary<int, ItemData> { [700] = new() { StringTag = tagName }, [800] = new() { StringTag = "" } };
        Func<int, ItemData> item = id => data.GetValueOrDefault(id);
        Assert.That(tag, Is.Not.Zero);
        Assert.That(MasteryController.ScrollUsesItem(rec, 700, item), Is.True, "by the string tag");
        Assert.That(MasteryController.ScrollUsesItem(rec, 500, item), Is.True, "by the id, no item data needed");
        Assert.That(MasteryController.ScrollUsesItem(rec, 800, item), Is.False);
    }

    /// <summary>Tables with one scroll recipe (scroll 900001 of item 20399999, one ingredient by id): neither data set ships
    /// Table/enchantScrollRecipe.xml, so the mode 4 refresh test gives its own.</summary>
    static GameTables OneRecipeTables(out int recipeId, out int ingredientId)
    {
        Tables();
        var t = new GameTables(packs, "en");
        const int scrollItem = 20399999;
        recipeId = 900001;
        ingredientId = 30000001;
        var scrollData = new ItemData { FunctionName = "EnchantScroll" };
        scrollData.FunctionArgs.Add("900001");
        var scrollDoc = System.Xml.Linq.XDocument.Parse(
            "<ms2><scroll id='900001' scrollType='1' minLv='1' maxLv='70' grade='4' slot='1' rank='4'/></ms2>");
        var recipeDoc = System.Xml.Linq.XDocument.Parse(
            $"<ms2><recipe id='900001' recipeType='1' slot='1' rewardScroll='{scrollItem},4,1' requireMeso='100' requireItem1='{ingredientId},1,2'/></ms2>");
        t.enchantScrolls = new EnchantScrollTable(scrollDoc, _ => true, recipeDoc, id => id == scrollItem ? scrollData : t.Items.Get(id));
        Assert.That(t.EnchantScrolls.FindRecipe(recipeId), Is.Not.Null);
        return t;
    }

    [Test]
    [GameData]
    public void Mode4RewardRaisesEventAndRefreshesOnlyOnMagicScrollTab()
    {
        // CSceneStateGame::OnEnchantScroll mode 4 (scenestategame.cpp:8100-8115): the reward items are raised
        var book = new EnchantScrollBook();
        var got = new List<(int ItemId, int Count)>();
        book.Rewarded += w => got.AddRange(w.Items);
        book.Apply(new EnchantScrollMessage.Reward(new[] { (20399999, 2) }));
        Assert.That(got, Is.EqualTo(new[] { (20399999, 2) }));

        var r = new Rig(load: true, t: OneRecipeTables(out int recipeId, out int ingredientId));
        int reads = 0;
        r.C.ItemCount = id => { if (id == ingredientId) reads++; return 0; };
        r.C.ItemCountByTag = _ => 0;
        r.OpenTab3(0);
        r.C.OnCallback("onSelectList", new object[] { recipeId });
        Assert.That(reads, Is.GreaterThan(0), "the selected scroll page counted its ingredient");

        // FUN_140eb4ba0 (uimasterydialog.cpp:1172-1177) on tab 3: UpdateMagicScrollPage of the selected recipe again
        int before = reads;
        r.C.RefreshMagicScrollPage();
        Assert.That(reads, Is.GreaterThan(before), "tab 3 rebuilds the page");
        Assert.That(r.RT.Errors, Is.Empty);

        // on another main tab it returns at once (:1174)
        r.Host.Invoke(r.Host.Child("m_mainTab"), "setSelectedButtonByIndex", 0);
        r.C.OnCallback("onSelectCategory", new object[] { 0 });
        before = reads;
        r.C.RefreshMagicScrollPage();
        Assert.That(reads, Is.EqualTo(before), "another tab does not rebuild the scroll page");
        Assert.That(r.RT.Errors, Is.Empty);
    }
}
