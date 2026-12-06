using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UIMasteryObjectMark (uimasteryobjectmark.cpp: AddNodeMark @0x140e59bb0, OnLoadComplete @0x140e5a210, the per-frame
/// FUN_140e5a600, UpdateRecipeMarkTexts @0x140e5b720, RemoveMark @0x140e5b450) over the real uimasteryobjectmark movie.
/// </summary>
[DataFixture]
public class MasteryObjectMarkTests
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

    /// <summary>A gathering recipe (type 4) the table has.</summary>
    static MasteryRecipeTable.Recipe Recipe()
    {
        var r = Tables().MasteryRecipes.Recipes(4).FirstOrDefault(x => x.RewardMastery > 0) ?? Tables().MasteryRecipes.Recipes(4).FirstOrDefault();
        if (r == null) Assert.Ignore("no gathering recipe");
        return r;
    }

    sealed class Rig
    {
        public readonly MasteryObjectMarkController C = new();
        public readonly Dictionary<string, MasteryObjectMarkController.Node> Live = new();
        public (float X, float Y, float Z) Player = (0, 0, 0);
        public MasteryObjectMarkController.Screen? Screen = new MasteryObjectMarkController.Screen(100, 200, 7);
        public UiHost Host;
        public Runtime RT;

        public Rig(bool load = true)
        {
            C.Table = Tables().MasteryRecipes;
            C.PlayerPosition = () => Player;
            C.FindNode = n => Live.GetValueOrDefault(n);
            C.Project = _ => Screen;
            C.ObjectName = id => "obj" + id;
            if (load) Load();
        }

        public void Load()
        {
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
            RT = rt;
            p.StageW = 1920; p.StageH = 1080;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, new UiModel(Tables()) { HasLocalPlayer = true });
            Assert.That(Host.Load(), Is.True, C.Movie + " load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 5; i++) p.Tick();
        }

        public MasteryObjectMarkController.Node Add(string name, int recipe, float x = 0, float y = 0, float z = 0)
        {
            var n = new MasteryObjectMarkController.Node { Name = name, RowId = 3, RecipeId = recipe, X = x, Y = y, Z = z };
            Live[name] = n;
            C.AddNodeMark(n);
            return n;
        }

        public double Num(object clip, string m) => Rt.ToNumber(Host.Get(clip, m));
        public bool Visible(object clip) => Rt.ToBoolean(Host.Get(clip, "visible"));
    }

    [Test]
    [GameData]
    public void TheMarkIsMadeHiddenAndTheClipFollowsTheNodeWhenItIsNear()
    {
        var recipe = Recipe();
        var r = new Rig();
        r.Add("a", recipe.Id, 50, 0, 0);
        Assert.That(r.C.Created, Is.EqualTo(1));
        var m = r.C.Nodes["a"];
        Assert.That(r.Visible(m.Clip), Is.False, "vfunc_3(0) at the make");
        r.C.Process();
        Assert.That(r.Num(m.Clip, "x"), Is.EqualTo(100).Within(0.01), "setPosition(x + GatheringObjectMarkOffsetX)");
        Assert.That(r.Num(m.Clip, "y"), Is.EqualTo(207).Within(0.01), "setPosition(y + the pitch shift + offset y)");
        Assert.That(m.Shown, Is.EqualTo(1), "within MasteryObjectInteractionDistance of a usable node");
        Assert.That(r.Visible(m.Clip), Is.True);
        Assert.That(m.ObjName, Is.EqualTo("obj3"));
        Assert.That(m.Type, Is.EqualTo("gathering"));
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheNodeMarkOffsetsMoveTheClip()
    {
        var r = new Rig();
        r.C.OffsetX = 5; r.C.OffsetY = -3;
        var m = Mark(r, r.Add("a", Recipe().Id));
        r.C.Process();
        Assert.That(r.Num(m.Clip, "x"), Is.EqualTo(105).Within(0.01));
        Assert.That(r.Num(m.Clip, "y"), Is.EqualTo(204).Within(0.01));
    }

    [Test]
    [GameData]
    public void AnUnchangedScreenPointIsNotSentAgain()
    {
        var r = new Rig();
        var m = Mark(r, r.Add("a", Recipe().Id));
        r.C.Process();
        Assert.That(r.Num(m.Clip, "x"), Is.EqualTo(100).Within(0.01));
        // the clip moved by hand: a frame with the same screen point leaves it where it is (no setPosition)
        r.Host.Set(m.Clip, "x", 1.0);
        r.C.Process();
        Assert.That(r.Num(m.Clip, "x"), Is.EqualTo(1).Within(0.01), "the same point is not sent again");
        r.Screen = new MasteryObjectMarkController.Screen(110, 200, 7);
        r.C.Process();
        Assert.That(r.Num(m.Clip, "x"), Is.EqualTo(110).Within(0.01), "a moved point is sent");
        Assert.That(r.RT.Errors, Is.Empty);
    }

    static MasteryObjectMarkController.Mark Mark(Rig r, MasteryObjectMarkController.Node n) => r.C.Nodes[n.Name];

    [Test]
    [GameData]
    public void ATextShowsTheSuccessChanceAndTheDifferentialOfTheOwnMastery()
    {
        var recipe = Recipe();
        var t = Tables();
        var r = new Rig();
        r.C.Data.Exp[recipe.Type] = recipe.RequireMastery;
        var m = Mark(r, r.Add("a", recipe.Id));
        r.C.Process();
        int limit = t.MasteryRecipes.LimitState(recipe.Id, new Dictionary<int, int>());
        string key = limit switch { 0 => "high", 1 => "normal", 3 => "zero", _ => "low" };
        Assert.That(m.Prop, Is.EqualTo(t.Common("s_mastery_mark_success_prop_" + key) ?? ""));
        int factor = t.MasteryRecipes.Factor(recipe.Id, recipe.RequireMastery);
        Assert.That(m.Status, Is.EqualTo(factor == 0 ? "disable" : t.MasteryRecipes.DifferentialName(recipe.Id, recipe.RequireMastery)));
        Assert.That(m.Enabled, Is.EqualTo(factor != 0 && limit != 3 ? 1 : 0));
    }

    [Test]
    [GameData]
    public void TheTimesGatheredTodayChangeTheSuccessChanceText()
    {
        var recipe = Recipe();
        var t = Tables();
        var gathered = new Dictionary<int, int>();
        var r = new Rig();
        r.C.Gathered = () => gathered;
        var m = Mark(r, r.Add("a", recipe.Id));
        r.C.Process();
        gathered[recipe.Id] = int.MaxValue / 2;
        r.C.Process();
        int limit = t.MasteryRecipes.LimitState(recipe.Id, gathered);
        string key = limit switch { 0 => "high", 1 => "normal", 3 => "zero", _ => "low" };
        Assert.That(m.Prop, Is.EqualTo(t.Common("s_mastery_mark_success_prop_" + key) ?? ""));
    }

    [Test]
    [GameData]
    public void AShortMasteryLocksTheRecipe()
    {
        var recipe = Recipe();
        var t = Tables();
        var r = new Rig();
        r.C.Insufficient = _ => true;
        var m = Mark(r, r.Add("a", recipe.Id));
        r.C.Process();
        Assert.That((m.Type, m.Status, m.Enabled), Is.EqualTo(("lock", "impossible", 0)));
        Assert.That(m.Prop, Is.EqualTo(t.Common("s_mastery_mark_success_prop_lack_mastery") ?? ""));
        Assert.That(m.Shown, Is.EqualTo(1), "near and usable: the tooltip shows");
        Assert.That(r.Visible(m.Clip), Is.True);
    }

    [Test]
    [GameData]
    public void ARecipeTheTableLacksLeavesTheTextsAlone()
    {
        var r = new Rig();
        var m = Mark(r, r.Add("a", -12345));
        r.C.Process();
        Assert.That((m.Type, m.Prop, m.Status, m.Enabled), Is.EqualTo(("", "", "", 0)));
        Assert.That(m.ObjName, Is.EqualTo("obj3"), "the object's name is still set (UpdateNodeMarkTexts)");
    }

    [Test]
    [GameData]
    public void AFarNodeIsNotShownAndOneOutOfViewIsHidden()
    {
        var recipe = Recipe();
        var r = new Rig();
        var n = r.Add("a", recipe.Id, 400, 0, 0);
        var m = Mark(r, n);
        r.C.Process();
        Assert.That((m.Shown, r.Visible(m.Clip)), Is.EqualTo((0, m.Enabled != 0)), "past MasteryObjectInteractionDistance only an enabled mark shows");
        r.Player = (400, 0, 0);
        r.C.Process();
        Assert.That(m.Shown, Is.EqualTo(1));
        r.Screen = null;
        r.C.Process();
        Assert.That(r.Visible(m.Clip), Is.False, "out of the camera");
        r.Screen = new MasteryObjectMarkController.Screen(1, 2, 0);
        n.X = 5000;
        r.C.Process();
        Assert.That(r.Visible(m.Clip), Is.False, "past 1000 away");
    }

    [Test]
    [GameData]
    public void ANodeThatCoolsDownOrIsOnAnotherLevelHasNoTooltip()
    {
        var recipe = Recipe();
        var r = new Rig();
        bool usable = false, same = true;
        r.C.Usable = _ => usable;
        r.C.SameLevel = _ => same;
        var m = Mark(r, r.Add("a", recipe.Id));
        r.C.Process();
        Assert.That(m.Shown, Is.EqualTo(0));
        usable = true;
        r.C.Process();
        Assert.That(m.Shown, Is.EqualTo(1));
        same = false;
        r.C.Process();
        Assert.That(m.Shown, Is.EqualTo(0), "FUN_1408a1360: not on the player's level");
    }

    [Test]
    [GameData]
    public void AnObjectThatLeftTheFieldHasItsMarkRemoved()
    {
        var recipe = Recipe();
        var r = new Rig();
        r.Add("a", recipe.Id);
        r.Add("b", recipe.Id);
        r.C.Process();
        r.Live.Remove("a");
        r.C.Process();
        Assert.That(r.C.Nodes.Keys, Is.EquivalentTo(new[] { "b" }));
        r.C.RemoveMark("b");
        Assert.That(r.C.Nodes, Is.Empty);
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void AMarkAddedBeforeTheMovieLoadedGetsItsClipWhenItLoads()
    {
        var recipe = Recipe();
        var r = new Rig(load: false);
        r.Add("a", recipe.Id);
        r.Add("b", recipe.Id);
        Assert.That(r.C.Created, Is.EqualTo(0));
        Assert.That(r.C.Nodes["a"].Clip, Is.Null);
        r.Live.Remove("b");        // gone before the load: OnLoadComplete only makes the ones still there
        r.Load();
        Assert.That(r.C.Created, Is.EqualTo(1));
        Assert.That(r.C.Nodes["a"].Clip, Is.Not.Null);
        Assert.That(r.Visible(r.C.Nodes["a"].Clip), Is.False);
    }

    [Test]
    public void TheTypeClassesAre4Gathering3Mining5Breeding6Farming()
    {
        Assert.That(new[] { 4, 3, 5, 6, 7 }.Select(MasteryObjectMarkController.TypeClass), Is.EqualTo(new[] { "gathering", "mining", "breeding", "farming", "" }));
    }
}
