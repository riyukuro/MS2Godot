using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The dungeon search dialog's room picker on its movie (needs MS2_DATA): the rooms of each page's group, their colours, the
/// recommend radio against the check boxes, the title, the tooltip and the OK button (uidungeonsearchselectdialog.cpp). No test asserts a
/// language-specific string.</summary>
[DataFixture]
public class DungeonSearchSelectTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void EnsureTables()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        tables ??= new GameTables(packs, "en");
    }

    static (UiHost Host, Player Player) Open(UiController c)
    {
        EnsureTables();
        src ??= TestData.Movies(packs);
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables));
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors) + " missing: " + string.Join("; ", rt.Missing.Keys));
        for (int i = 0; i < 5; i++) p.Tick();
        return (h, p);
    }

    sealed class Env
    {
        public HashSet<uint> Enterable = new();
        public bool Player = true;
        public int AppliedPage = -1;
        public List<uint> Applied;
    }

    static (DungeonSearchSelectController C, UiHost H, Player P) Dialog(Env e, int page, IEnumerable<uint> offered = null, IReadOnlyCollection<uint> picked = null)
    {
        EnsureTables();
        var c = new DungeonSearchSelectController
        {
            RoomTable = () => tables.DungeonRooms,
            CanEnterRoom = id => e.Enterable.Contains(id),
            HasLocalPlayer = () => e.Player,
            ApplyRooms = (n, ids) => { e.AppliedPage = n; e.Applied = ids.ToList(); return true; },
        };
        c.InitSelection(page, offered ?? GroupIds(page), picked);
        var (h, p) = Open(c);
        return (c, h, p);
    }

    static List<uint> GroupIds(int group)
    {
        EnsureTables();
        return tables.DungeonRooms.GetGroupRooms(group).Select(r => r.Id).ToList();
    }

    static object Row(UiHost h, int row) => h.Child("m_listItem" + (row + 1), h.Child("m_customPage"));
    static object Check(UiHost h, int row) => h.Child("m_checkBox", Row(h, row));
    static bool Shown(UiHost h, int row) => Rt.ToBoolean(h.Get(Row(h, row), "visible"));
    static bool Ticked(UiHost h, int row) => Rt.ToBoolean(h.Get(Check(h, row), "selected"));
    static bool RadioOn(UiHost h) => Rt.ToBoolean(h.Get(h.Child("m_radioRecommend"), "selected"));

    static void Click(UiHost h, Player p, object target)
    {
        h.Invoke(target, "dispatchEvent", h.RT.Construct(h.RT.GetClass("flash.events.Event"), new object[] { "buttonClick" }));
        for (int i = 0; i < 3; i++) p.Tick();
    }

    [Test]
    [GameData]
    public void EveryPageListsItsGroupsRoomsInTheTablesOrderAndAllIsSelected()
    {
        Assert.That(GroupIds(1), Is.Not.Empty, "the custom group has rooms");
        foreach (int page in new[] { 1, 2 })
        {
            var ids = GroupIds(page);
            var (c, h, p) = Dialog(new Env(), page);
            Assert.That(c.Page, Is.EqualTo(page));
            Assert.That(c.Rooms.Select(r => r.Id), Is.EqualTo(ids), "GetGroupRooms(" + page + ")");
            Assert.That(c.All, Is.True, "no pick means all");
            Assert.That(c.Selected.OrderBy(x => x), Is.EqualTo(ids.OrderBy(x => x)), "m_selected is every offered room");
            Assert.That(RadioOn(h), Is.True);
            for (int i = 0; i < DungeonSearchSelectController.ItemCount; i++)
            {
                Assert.That(Shown(h, i), Is.EqualTo(i < ids.Count), "page " + page + " row " + i);
                if (i < ids.Count) Assert.That(Ticked(h, i), Is.True, "page " + page + " row " + i);
            }
        }
    }

    [Test]
    [GameData]
    public void ThePageDecidesTheTitle()
    {
        var titles = new List<string>();
        foreach (int page in new[] { 1, 2 })
        {
            var (c, h, p) = Dialog(new Env(), page);
            string title = Rt.ToString(h.Get(h.Child("m_title"), "htmlText"));
            string key = page == 1 ? "s_dungeonSearchSelect_title_normal" : "s_dungeonSearchSelect_title_raid";
            string text = tables.Common(key);
            if (!string.IsNullOrEmpty(text)) Assert.That(title, Does.Contain(text), "page " + page);
            titles.Add(title);
        }
        Assert.That(titles[0], Is.Not.EqualTo(titles[1]), "the two pages have their own title");
    }

    [Test]
    [GameData]
    public void ARowIsWhiteWhereTheRoomCanBeEnteredAndRedWhereItCannot()
    {
        var env = new Env();
        var ids = GroupIds(1);
        Assert.That(ids.Count, Is.GreaterThan(1));
        env.Enterable.Add(ids[0]);
        var (c, h, p) = Dialog(env, 1);
        Assert.That(Rt.ToString(h.Get(Check(h, 0), "label")), Does.Contain("#ffffff"));
        Assert.That(Rt.ToString(h.Get(Check(h, 1), "label")), Does.Contain("#ff0000"));
        Assert.That(Rt.ToBoolean(h.Get(Check(h, 0), "isHtml")), Is.True);
    }

    [Test]
    [GameData]
    public void APickTicksOnlyItsRoomsAndTheRadioIsOff()
    {
        var ids = GroupIds(1);
        Assert.That(ids.Count, Is.GreaterThan(1));
        var (c, h, p) = Dialog(new Env(), 1, picked: new[] { ids[1] });
        Assert.That(c.All, Is.False);
        Assert.That(RadioOn(h), Is.False);
        Assert.That(c.Selected, Is.EqualTo(new[] { ids[1] }), "filling the rows leaves the set as it was");
        Assert.That(Ticked(h, 0), Is.False);
        Assert.That(Ticked(h, 1), Is.True);
    }

    [Test]
    [GameData]
    public void AClickOnARoomLeavesAllAndTheSelectAllRadioTicksEveryRoomAgain()
    {
        var ids = GroupIds(1);
        Assert.That(ids.Count, Is.GreaterThan(1));
        var (c, h, p) = Dialog(new Env(), 1);
        Click(h, p, Check(h, 0));            // a user click: the box flips and raises select, then the click handler runs
        Assert.That(c.All, Is.False, "FUN_140e28a40 clears m_bAll");
        Assert.That(RadioOn(h), Is.False, "and unselects the radio");
        Assert.That(c.Selected.OrderBy(x => x), Is.EqualTo(ids.OrderBy(x => x)), "the click handler does not change the set");
        Assert.That(c.Toggle(1), Is.True);
        Assert.That(c.Selected.Contains(ids[1]), Is.False);
        Click(h, p, h.Child("m_radioRecommend"));
        Assert.That(c.All, Is.True);
        Assert.That(c.Selected.OrderBy(x => x), Is.EqualTo(ids.OrderBy(x => x)), "OnSelectAllClick: m_selected = m_allRooms");
        Assert.That(Ticked(h, 1), Is.True);
    }

    [Test]
    [GameData]
    public void TheRadioClickWhileAllChangesNothing()
    {
        var ids = GroupIds(1);
        var (c, h, p) = Dialog(new Env(), 1, offered: ids.Take(1));
        Assert.That(c.All, Is.True);
        Assert.That(c.Selected, Is.EqualTo(ids.Take(1)), "m_allRooms is what the search dialog offers, not the whole group");
        Click(h, p, h.Child("m_radioRecommend"));
        Assert.That(c.All, Is.True);
        Assert.That(c.Selected, Is.EqualTo(ids.Take(1)));
    }

    [Test]
    [GameData]
    public void OkGivesNoRoomsWhileAllAndTheTickedOnesOtherwiseThenCloses()
    {
        var ids = GroupIds(1);
        Assert.That(ids.Count, Is.GreaterThan(1));
        var env = new Env();
        var (c, h, p) = Dialog(env, 1);
        Click(h, p, h.Child("m_okButton"));
        Assert.That((env.AppliedPage, env.Applied), Is.EqualTo((1, new List<uint>())), "m_bAll: the set is cleared");
        Assert.That(c.Selected, Is.Empty, "the close ran (vfunc_26 clears the dialog)");

        var env2 = new Env();
        var (c2, h2, p2) = Dialog(env2, 1, picked: new[] { ids[1] });
        Click(h2, p2, h2.Child("m_okButton"));
        Assert.That((env2.AppliedPage, env2.Applied), Is.EqualTo((1, new List<uint> { ids[1] })));
        Assert.That(c2.Selected, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheRowTooltipIsTheRoomsListTextAtAlign5AndNoneForAnEmptyRow()
    {
        var ids = GroupIds(1);
        var (c, h, p) = Dialog(new Env(), 1);
        var tip = c.RowTooltip(0);
        Assert.That(tip, Is.Not.Null);
        Assert.That(tip["tooltip"], Is.EqualTo("export_common_tooltip_tooltipText"));
        Assert.That(tip["tooltipAlign"], Is.EqualTo(5));
        Assert.That(tip["onDelay"], Is.EqualTo(300));
        Assert.That(tip["offDelay"], Is.EqualTo(60000));
        Assert.That(tip["text"], Is.EqualTo(DungeonRoomDialogController.RoomListText(tables, c.Rooms[0], true)));
        if (ids.Count < DungeonSearchSelectController.ItemCount)
            Assert.That(c.RowTooltip(DungeonSearchSelectController.ItemCount - 1), Is.Null);
    }

    [Test]
    [GameData]
    public void WithoutALocalPlayerTheRowsStayUnfilled()
    {
        var (c, h, p) = Dialog(new Env { Player = false }, 1);
        Assert.That(c.ItemData(0, 0), Is.False);
    }
}
