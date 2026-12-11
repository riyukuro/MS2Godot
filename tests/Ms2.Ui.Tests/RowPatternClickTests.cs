using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// One click per click on the row patterns of the most-opened list windows (needs MS2_DATA). Each case builds the movie's own row
/// renderer (the exported row symbol the CLIK list's itemRenderer names) on the stage, walks a 3 px grid over it, and clicks the
/// first point of every distinct mouse target inside the row. The target is the client's walk
/// (DisplayObjContainer::GetTopMostMouseEntity @0x1425fc5f0, sfr_gfx_06d.cpp:362-455): a mouse-disabled hit lets the container
/// try its lower children first (:376-380) and only then take the hit itself (:451-455), a container without mouse children
/// takes the hit (:373-374), and a timeline shape is passed over for a lower interactive sibling (ShapeObject, sfr_as3_18.cpp:3452).
/// The patterns: a shop row's mouse-disabled hover overlay over its goods background and slot; a gacha row's price button; a
/// party search row's two buttons beside mouse-disabled text; a guild member row whose background clip lies under its timeline
/// shape; mail and quest rows with a check box and labels; a skill book slot without mouse children; plain button rows (friends,
/// guild tabs, inventory tabs, achievements). The toggle row with an icon slot is <see cref="RowIconClickTests"/>.
/// </summary>
[DataFixture]
public class RowPatternClickTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    sealed class Window : UiController
    {
        readonly string movie;
        public Window(string movie) { this.movie = movie; }
        public override string Movie => movie;
        protected override string EntityMethod => "";
        public override AsObject FindEntity() => Host.Player.Root;
    }

    static (UiHost H, AsInteractiveObject Row) Row(string movie, string rendererClass)
    {
        if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
        var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
        var c = new Window(movie);
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k.TrimStart('$');
        var h = new UiHost(p, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        var row = rt.Construct(rt.GetClass(rendererClass), Array.Empty<object>()) as AsInteractiveObject;
        Assert.That(row, Is.Not.Null, rendererClass);
        row.x = 200; row.y = 200;
        row.visible = true;
        ((AsContainer)p.Root).addChild(row);
        for (int i = 0; i < 10; i++) p.Tick();
        return (h, row);
    }

    static bool Within(AsDisplayObject o, AsDisplayObject a) { for (; o != null; o = o.Parent) if (o == a) return true; return false; }

    static bool PassesMouseDisabled(AsDisplayObject leaf, AsDisplayObject target)
    {
        for (var o = leaf; o != null && o != target; o = o.Parent) if (o is AsInteractiveObject { mouseEnabled: false }) return true;
        return false;
    }

    [TestCase("uishopdialog", "UIShopDialog_renderer_item_new")]
    [TestCase("uishopdialog", "UIShopDialog_renderer_item_gacha")]
    [TestCase("uishopdialog", "UIShopDialog_renderer_item")]
    [TestCase("uishopdialog", "UIShopDialog_renderer_category_symbol")]
    [TestCase("uishopdialog", "UIShopDialog_equipslot_base")]
    [TestCase("uipartysearchdialog", "UIPartySearchDialog_renderer_memeber_search")]
    [TestCase("uicommunitydialog", "community_renderer_buddy")]
    [TestCase("uicommunitydialog", "community_renderer_player")]
    [TestCase("uiguilddialog", "guild_member_renderer")]
    [TestCase("uiguilddialog", "guild_search_guild_renderer")]
    [TestCase("uiguilddialog", "guild_renderer_tab")]
    [TestCase("uiquestdialog", "qd_renderer_questList")]
    [TestCase("uiquestdialog", "qd_renderer_chapter")]
    [TestCase("uiquestdialog", "qd_renderer_region")]
    [TestCase("uimaillistdialog", "maillist_renderer_mail")]
    [TestCase("uiachievedialog", "achieve_renderer_heroTrophy")]
    [TestCase("uiachievedialog", "achieve_detail_slot")]
    [TestCase("uiskillbooktreedialog", "skillbooktree_dialog_skillslot")]
    [TestCase("uiinventorydialog", "inven_renderer_category")]
    [TestCase("uiselectsuperworldchatdialog", "UISelectSuperWorldChatDialog_ItemRenderer")]
    [GameData]
    public void EveryMouseTargetInARowTakesOneClickThatReachesTheRowOnce(string movie, string renderer)
    {
        var (h, row) = Row(movie, renderer);
        var p = h.Player;
        var b = h.Invoke(row, "getBounds", h.Get(row, "stage"));
        double bx = Rt.ToNumber(h.Get(b, "x")), by = Rt.ToNumber(h.Get(b, "y"));
        double bw = Rt.ToNumber(h.Get(b, "width")), bh = Rt.ToNumber(h.Get(b, "height"));
        Assert.That(bw * bh, Is.GreaterThan(0), "the row draws something");
        var firstAt = new Dictionary<AsInteractiveObject, (double X, double Y)>();
        int points = 0, inRow = 0, passed = 0;
        for (double y = by + 1; y < by + bh; y += 3)
            for (double x = bx + 1; x < bx + bw; x += 3)
            {
                points++;
                var target = p.MouseTarget(x, y);
                if (target == null || !Within(target, row)) continue;
                inRow++;
                if (PassesMouseDisabled(p.TopMost(x, y, true), target)) passed++;
                firstAt.TryAdd(target, (x, y));
            }
        Assert.That(inRow, Is.GreaterThan(0), "the row takes the mouse somewhere");
        var names = new List<string>();
        foreach (var (target, (x, y)) in firstAt)
        {
            var clicks = Clicks(h, row);
            p.MouseMove(x, y);
            p.Click(x, y);
            p.MouseMove(-100, -100);
            Assert.That(clicks, Has.Count.EqualTo(1), $"one click on {Chain(target)} at ({x}, {y})");
            Assert.That(clicks[0], Is.SameAs(target));
            names.Add(target == row ? "row" : target.Class?.Name);
        }
        TestContext.Out.WriteLine($"census {movie} {renderer}: {points} points, {inRow} on the row, {passed} past a mouse-disabled object; targets {string.Join(", ", names)}");
    }

    [Test, GameData]
    public void AGuildMemberRowsBackgroundUnderItsTimelineShapeTakesTheClick()
    {
        // ShapeObject::GetTopMostMouseEntity (sfr_as3_18.cpp:3452): a shape from the movie data answers Continue, so the row's
        // walk keeps going and its background clip below the shape is the target (sfr_gfx_06d.cpp:385-389), not the row
        var (h, row) = Row("uiguilddialog", "guild_member_renderer");
        var p = h.Player;
        var bg = h.Get(row, "m_bg") as AsInteractiveObject;
        Assert.That(bg, Is.Not.Null, "m_bg");
        Assert.That(p.MouseTarget(207, 207), Is.SameAs(bg), Chain(p.MouseTarget(207, 207)));
        var clicks = Clicks(h, row);
        p.MouseMove(207, 207);
        p.Click(207, 207);
        Assert.That(clicks, Is.EqualTo(new object[] { bg }));
    }

    static string Chain(AsDisplayObject o)
    {
        var sb = new System.Text.StringBuilder();
        for (; o != null && o is not AsStage; o = o.Parent)
            sb.Append(o.Class?.Name).Append('[').Append(o.name).Append(o is AsInteractiveObject io ? (io.mouseEnabled ? "" : " -me") : "").Append(o is AsContainer c && !c.mouseChildren ? " -mc" : "").Append(o.visible ? "" : " -vis").Append("] < ");
        return sb.ToString();
    }

    /// <summary>The targets of the distinct click events that reach the row: in its capture phase (a click on a child, seen before
    /// the child's own listeners, which need the row's data this rig does not give) or at the row itself.</summary>
    static List<object> Clicks(UiHost h, AsInteractiveObject row)
    {
        var got = new List<object>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var capture in new[] { true, false })
            h.Invoke(row, "addEventListener", "click", new AsPlainFunction(h.RT, new NativeMethod("probe", (_, a) =>
            {
                var target = h.Get(a[0], "target");
                if ((capture || ReferenceEquals(target, row)) && seen.Add(a[0])) got.Add(target);
                return null;
            })), capture);
        return got;
    }
}
