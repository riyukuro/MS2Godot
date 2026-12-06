using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The rankings window 0x4f24 (UIGameRankingDialog, uigamerankingdialog.cpp) on its movie (needs MS2_DATA): the categories of
/// Table/gameRankingCategory.xml with their subs, the list, the tab bar and the rank info line.</summary>
[DataFixture]
public class GameRankingDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void Setup()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        tables ??= new GameTables(packs, "en");
    }

    static (UiHost Host, Runtime Run) Load(UiController c)
    {
        Setup();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return (h, rt);
    }

    static GameRankingDialogController Make(List<string> calls = null)
    {
        Setup();
        return new GameRankingDialogController
        {
            Tables = tables,
            FeatureEnabled = _ => true,
            MemberPopup = (x, y, a, c, n) => calls?.Add($"popup {x} {y} {a} {c} {n}"),
        };
    }

    static int Length(UiHost h, object list) => Rt.ToInt32(h.Get(h.Get(list, "dataProvider"), "length"));

    /// <summary>The movie functions the dialog calls and the children it reads are the movie's own.</summary>
    [Test, GameData]
    public void TheMovieHasTheFunctionsAndChildrenTheDialogUses()
    {
        var c = Make();
        var (h, rt) = Load(c);
        foreach (var n in new[] { "setList", "setButtonPage", "setRankInfo", "showSearchResult" })
            Assert.That(h.Has(h.Entity, n), Is.True, n);
        foreach (var n in new[] { "m_mainCategory", "m_tab", "m_items", "m_searchInput" })
            Assert.That(h.Child(n), Is.Not.Null, n);
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>LoadGameRankingCategory + AddCategory: the table's rows; a category with subs is followed by its subs with the ids id + 10k,
    /// each with the parent's type; every id is unique and every top category has a name.</summary>
    [Test, GameData]
    public void TheCategoriesAreTheTableRowsWithTheirSubs()
    {
        var c = Make();
        var cats = c.Categories;
        Assert.That(cats.Count(x => x.Parent == 0), Is.GreaterThan(3), "the table's categories");
        Assert.That(cats.Select(x => x.Id), Is.Unique);
        Assert.That(cats.Where(x => x.Parent == 0).Select(x => x.Label), Has.None.Empty);
        Assert.That(cats.Any(x => x.Type == 1 && x.Parent == 0), Is.True, "the guild category (no feature, no subs)");
        foreach (var p in cats.Where(x => x.Parent == 0))
        {
            var subs = cats.Where(x => x.Parent == p.Id).ToList();
            for (int i = 0; i < subs.Count; i++)
            {
                Assert.That(subs[i].Id, Is.EqualTo(p.Id + 10 * (i + 1)), $"sub {i} of {p.Id}");
                Assert.That(subs[i].Type, Is.EqualTo(p.Type));
            }
        }
        // the jobs of type 3 (dark stream): 10..80 always, never 0 or 1
        if (cats.FirstOrDefault(x => x.Type == 3 && x.Parent == 0) is { } dark)
            Assert.That(cats.Where(x => x.Parent == dark.Id).Select(x => x.Sub).Take(8), Is.EqualTo(new[] { 10, 20, 30, 40, 50, 60, 70, 80 }));
    }

    /// <summary>OnLoadComplete: the first category is picked (its first sub when it has subs), the list is set and selects it.</summary>
    [Test, GameData]
    public void TheLoadSetsTheListAndSelectsTheFirstCategory()
    {
        var c = Make();
        var (h, _) = Load(c);
        var head = c.Categories[0];
        int expected = c.Categories.Any(x => x.Parent == head.Id) ? head.Id + 10 : head.Id;
        Assert.That(c.CategoryId, Is.EqualTo(expected));
        var list = h.Child("m_mainCategory");
        Assert.That(Rt.ToInt32(h.Get(list, "selectedIndex")), Is.EqualTo(c.Categories.ToList().FindIndex(x => x.Id == expected)));
    }

    /// <summary>Without feature 0x3f the load fills nothing.</summary>
    [Test, GameData]
    public void WithoutTheFeatureTheLoadFillsNothing()
    {
        var c = Make();
        c.FeatureEnabled = id => id != GameRankingDialogController.Feature;
        Load(c);
        Assert.That(c.CategoryId, Is.EqualTo(0));
    }

    /// <summary>SelectCategory before the open (the guild window's ranking button) picks the category the load shows.</summary>
    [Test, GameData]
    public void ACategoryPickedBeforeTheOpenIsKept()
    {
        var c = Make();
        c.SelectCategory(1, 0);
        int guild = c.Categories.First(x => x.Type == 1).Id;
        Assert.That(c.CategoryId, Is.EqualTo(guild));
        Load(c);
        Assert.That(c.CategoryId, Is.EqualTo(guild));
    }

    /// <summary>The dark stream result window's ranking button (OnViewRanking: SelectCategory(3, 0)) lands on a category of type 3.</summary>
    [Test, GameData]
    public void TheDarkStreamRankingButtonPicksACategoryOfType3()
    {
        var c = Make();
        c.SelectCategory(DarkStreamResultDialogController.RankingCategory, 0);
        var dark = c.Categories.FirstOrDefault(x => x.Type == DarkStreamResultDialogController.RankingCategory);
        if (dark == null) Assert.Ignore("this data set has no category of type 3");
        Assert.That(c.CategoryId, Is.EqualTo(dark.Id).Or.EqualTo(dark.Id + 10), "the category, or its first sub (+10)");
    }

    /// <summary>onSelectMainCategory on the guild category fills the tab bar with its one trophy tab; onChangeTab sets the rank info
    /// (type 1, no rank, the description).</summary>
    [Test, GameData]
    public void SelectingTheGuildCategoryFillsItsTabAndRankInfo()
    {
        var c = Make();
        var (h, rt) = Load(c);
        int guild = c.Categories.First(x => x.Type == 1).Id;
        Assert.That(c.OnCallback("onSelectMainCategory", new object[] { guild }), Is.True);
        Assert.That(c.CategoryId, Is.EqualTo(guild));
        Assert.That(c.TabsOf(1).Count, Is.EqualTo(1));
        Assert.That(c.TabsOf(1)[0].Label, Is.EqualTo(tables.Common("s_gameranking_tab_guild_trophy")));
        Assert.That(Length(h, h.Child("m_tab")), Is.EqualTo(1));
        Assert.That(c.OnCallback("onChangeTab", new object[] { 0 }), Is.True);
        var info = c.LastRankInfo;
        Assert.That(info["type"], Is.EqualTo(1));
        Assert.That(info["recommender"], Is.EqualTo(false));
        Assert.That(info["rankText"], Is.EqualTo(tables.Common("s_gameranking_tab_no_rank")));
        Assert.That((string)info["desc"], Is.Not.Empty);
        Assert.That(c.Page, Is.EqualTo(1));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>A boss category's tabs are the three boss tabs; its rank info carries the room's icon.</summary>
    [Test, GameData]
    public void ABossRoomHasTheThreeBossTabsAndItsIcon()
    {
        var c = Make();
        var (h, _) = Load(c);
        var room = c.Categories.FirstOrDefault(x => x.Type is 7 or 8 or 9 or 0xb or 0xc or 0xf or 0x11 && x.Parent != 0);
        if (room == null) Assert.Ignore("no boss ranking room in this data");
        c.OnCallback("onSelectMainCategory", new object[] { room.Id });
        Assert.That(Length(h, h.Child("m_tab")), Is.EqualTo(3));
        c.OnCallback("onChangeTab", new object[] { 1 });
        Assert.That(c.LastRankInfo["iconPath"], Is.EqualTo(room.Image));
        Assert.That(c.LastRankInfo.ContainsKey("rankText"), Is.False, "the hall of fame tab has no own rank key");
    }

    /// <summary>The row callbacks: the member popup and the home visit with the decimal ids; no rows, no tooltip.</summary>
    [Test, GameData]
    public void TheRowCallbacksPassTheIds()
    {
        var calls = new List<string>();
        var c = Make(calls);
        var (h, _) = Load(c);
        (long, long, string) home = default;
        c.HomeVisitRequested += (a, ch, n) => home = (a, ch, n);
        Assert.That(c.OnCallback("onRankingMemberPopupMenu", new object[] { 10.0, 20.0, "123", "18446744073709551615", "n" }), Is.True);
        Assert.That(calls, Is.EqualTo(new[] { "popup 10 20 123 -1 n" }));
        Assert.That(c.OnCallback("onMoveHome", new object[] { "5", "", "r" }), Is.True);
        Assert.That(home, Is.EqualTo((5L, 0L, "r")));
        Assert.That(c.GetTooltip(new object[] { "m_pbname", 0, 0xc }), Is.Null);
    }

    /// <summary>The game menu's season filter (CGameMenuItem::IsVisible, gameeventmanagercli.cpp:357-360): the world champion entry
    /// 52 (filterType season, filterValue WorldChampion in the KMS gameMenu.xml) shows only while CSeasonDataTable::GetCurrent of the
    /// WorldChampion type has a season.</summary>
    [Test, GameData]
    public void TheWorldChampionMenuEntryShowsOnlyDuringASeason()
    {
        Setup();
        GameMenuItem entry = null;
        var menu = GameMenuTable.Load(packs, _ => true);
        foreach (var top in menu.TopItems())
            foreach (var c in top.Children)
                if (c.Id == 52) entry = c;
        if (entry != null) Assert.That((entry.FilterType, entry.FilterValue), Is.EqualTo(("season", "WorldChampion")), "gameMenu.xml child WorldChampion");
        entry ??= new GameMenuItem { Id = 52, FilterType = "season", FilterValue = "WorldChampion" };

        var table = tables.SeasonTable("WorldChampion");
        SeasonDataTable.Season s = null;
        foreach (var x in table.All) if (x.LocalStart != 0 && x.LocalEnd > x.LocalStart) { s = x; break; }
        Assert.That(s, Is.Not.Null, "SeasonData_WorldChampion.xml has a dated season in both data sets");
        const long zone = 0;
        Assert.That(GameMenuController.SeasonFilterPasses(tables, entry, s.Start(zone), zone), Is.True, "in season " + s.Id);
        Assert.That(GameMenuController.SeasonFilterPasses(tables, entry, 1, zone), Is.False, "before every season");
        Assert.That(GameMenuController.SeasonFilterPasses(tables, new GameMenuItem { FilterType = "attendGift" }, s.Start(zone), zone), Is.False);
    }
}
