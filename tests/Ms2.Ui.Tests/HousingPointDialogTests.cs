using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Maple2.PacketLib.Tools;
using Ms2.Avm2.Flash;
using Ms2.Net;
using Ms2.Net.Wire;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UIUGCHousingPointDialog (uiugchousingpointdialog.cpp, UI 0x4f28): the reward claim (OnRewardItem @0x140faefe0), the
/// leisure button (vfunc_28 @0x140fadfd0), the info, list and place members (RefreshInfo @0x140fae1d0, RefreshList
/// @0x140fae5d0, vfunc_84 @0x140fae9e0), the point sums (FUN_1410d4fa0 / FUN_1410d50c0), the place tests (FUN_1410d27c0),
/// the grade and point tables (masteryinteriortable.cpp) and the movie on the restored data (MS2_DATA) and the GMS2 data
/// (MS2_GMS2_DATA).
/// </summary>
[DataFixture]
public class HousingPointDialogTests
{
    static XDocument X(string s) => XDocument.Parse(s);

    static CubeInteriorTable Interiors() => new(X(
        "<ms2><list categoryIndex='7' housingBonusCount='3' housingBonusPoint='10'/>" +
        "<list categoryIndex='2' housingBonusCount='1' housingBonusPoint='5'/>" +
        "<list categoryIndex='4'/></ms2>"));

    static MasteryInteriorTable Mastery() => new(
        X("<ms2><masteryUGCHousing><v grade='1' value='100'/><v grade='2' value='300'/></masteryUGCHousing></ms2>"),
        X("<ms2><v housingPoint='5' individualDropBoxId='901' icon='a.png' stringKey='s_a'/>" +
          "<v housingPoint='15' individualDropBoxId='902' icon='b.png' stringKey='s_b'/></ms2>"));

    sealed class Rig
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<(int, int)> Triggers = new();
        public readonly List<string> Mastery = new();
        public bool Taken, ModeOne, MasteryOpen;
        public readonly Dictionary<int, int> Counts = new();
        public readonly HousingPointDialogController C;
        public Rig()
        {
            C = new HousingPointDialogController
            {
                Grade = () => 1,
                Exp = () => 50,
                TakenToday = () => Taken,
                PlotModeOne = () => ModeOne,
                Mastery = HousingPointDialogTests.Mastery,
                Interiors = HousingPointDialogTests.Interiors,
                CategoryCount = cat => Counts.TryGetValue(cat, out int n) ? n : 0,
                PlaceCount = mode => (mode, mode * 10),
                CategoryName = cat => "cat" + cat,
                Common = id => id switch { 0x6fe => "grade {0}", 0x701 => "npc {0}/{1}", 0x702 => "portal {0}/{1}", _ => "c" + id.ToString("x") },
                CommonByKey = k => k == "s_mainplayinfo_installnpc_count" ? "install {0}/{1}" : k,
                TextByKey = k => "desc:" + k,
                Send = Sent.Add,
                GuideTrigger = (t, a) => Triggers.Add((t, a)),
                MasteryOpen = () => MasteryOpen,
                OpenMastery = (tab, type) => Mastery.Add($"open {tab} {type}"),
                CloseMastery = () => Mastery.Add("close"),
            };
        }
    }

    [Test]
    public void TheRewardIsClaimedWithRequestCube28OnlyWhileNotTakenToday()
    {
        var r = new Rig { Taken = true };
        Assert.That(r.C.OnCallback("OnRewardItem", []), Is.True, "answered when taken too");
        Assert.That((r.Sent.Count, r.Triggers.Count), Is.EqualTo((0, 0)));
        r.Taken = false;
        Assert.That(r.C.OnCallback("onrewarditem", []), Is.True);
        Assert.That(r.Sent.Single(), Is.EqualTo(new HousingRewardRequest()));
        Assert.That(r.Triggers.Single(), Is.EqualTo((0x1b, 2)));
        var w = new ByteWriter();
        r.Sent[0].Write(w);
        Assert.That((r.Sent[0].Op, w.Buffer.AsSpan(0, w.Length).ToArray()), Is.EqualTo((Outbound.RequestCube, new byte[] { 0x28 })));
    }

    [Test]
    public void TheLeisureButtonTogglesTheMasteryHousingTab()
    {
        var r = new Rig();
        Assert.That(r.C.OnCallback("OnOpenLeisureGroup", []), Is.True);
        r.MasteryOpen = true;
        Assert.That(r.C.OnCallback("onOpenLeisureGroup", []), Is.True);
        Assert.That(r.Mastery, Is.EqualTo(new[] { "open 2 8", "close" }));
        Assert.That(r.C.OnCallback("OnOther", []), Is.False);
    }

    [Test]
    public void TheResizeButtonsOfTheBaseAreStillAnswered()
    {
        var r = new Rig();
        foreach (string cb in new[] { "OnShrinkArea", "OnShrinkHeight", "OnExtensionArea", "OnExtensionHeight" })
            Assert.That(r.C.OnCallback(cb, []), Is.True, cb);
    }

    [Test]
    public void ThePointSumsTheReachedBonusCategoriesAndTheMaxSumsEvery()
    {
        var r = new Rig();
        Assert.That((r.C.Point(), r.C.MaxPoint()), Is.EqualTo((0L, 15L)), "the plain row is no bonus");
        r.Counts[2] = 1;
        Assert.That(r.C.Point(), Is.EqualTo(5L));
        r.Counts[7] = 2;
        Assert.That(r.C.Point(), Is.EqualTo(5L), "2 of 3: not reached");
        r.Counts[7] = 4;
        Assert.That(r.C.Point(), Is.EqualTo(15L));
    }

    [Test]
    public void TheRewardNeedsADropBoxNotTakenAndNotPlotModeOne()
    {
        var r = new Rig();
        Assert.That(r.C.CanReceiveReward(), Is.False, "0 points: no drop box");
        r.Counts[2] = 1;
        Assert.That(r.C.CanReceiveReward(), Is.True);
        r.ModeOne = true;
        Assert.That(r.C.CanReceiveReward(), Is.False, "plot mode 1");
        r.ModeOne = false; r.Taken = true;
        Assert.That(r.C.CanReceiveReward(), Is.False, "taken today");
    }

    [Test]
    public void TheInfoMembersCarryTheGradeTheNextExpAndThePointReward()
    {
        var r = new Rig();
        r.Counts[2] = 1;
        var m = r.C.InfoMembers().ToDictionary(x => x.Key, x => x.Value);
        Assert.That(m["interiorLevel"], Is.EqualTo(1));
        Assert.That(m["interiorTitle"], Is.EqualTo("grade 1"));
        Assert.That(m["interiorExp"], Is.EqualTo(50.0));
        Assert.That((m["interiorPoint"], m["interiorMaxPoint"]), Is.EqualTo((5.0, 15.0)));
        Assert.That((m["interiorMaster"], m["receiveItem"]), Is.EqualTo((false, true)));
        Assert.That(m["interiorMaxExp"], Is.EqualTo(300u), "grade 2's value");
        Assert.That((m["iconPath"], m["itemDesc"]), Is.EqualTo(("a.png", "desc:s_a")));

        var top = new Rig();
        top.C.Grade = () => 2;
        var t = top.C.InfoMembers().ToDictionary(x => x.Key, x => x.Value);
        Assert.That(t["interiorMaster"], Is.EqualTo(true), "MaxGrade 2 < 3");
        Assert.That(t.ContainsKey("interiorMaxExp") || t.ContainsKey("iconPath"), Is.False, "no grade 3 row, 0 points");
    }

    [Test]
    public void TheListRowsFollowTheAtlMapOrder()
    {
        var r = new Rig();
        r.Counts[7] = 3;
        var rows = r.C.ListRows();
        var order = Ms2.Quest.FieldMeta.AtlMapOrder(new[] { 7, 2 });
        Assert.That(rows.Select(x => x.Name), Is.EqualTo(order.Select(c => "cat" + c)));
        Assert.That(rows.Single(x => x.Name == "cat7"), Is.EqualTo(("cat7", "3/3", "+10", true)));
        Assert.That(rows.Single(x => x.Name == "cat2"), Is.EqualTo(("cat2", "0/1", "+5", false)));
    }

    [Test]
    public void ThePlaceTextHasTheNpcPortalAndInstallLines()
    {
        var r = new Rig();
        Assert.That(r.C.PlaceText(), Is.EqualTo("npc 1/10\nportal 2/20\ninstall 4/40\n"));
    }

    [Test]
    public void ThePlaceKindAndLimitFollowTheMode()
    {
        var maid = new ItemData { Type = 6, Subtype = 7, Param2 = 11000001 };
        var plain = new ItemData();
        ObjectData.FunctionCube Fc(int control, int ui = 0, bool on = true) => new() { Enabled = on, ControlType = control, UiFunction = ui };
        Assert.That(HousingPointDialogController.PlaceKind(1, maid, Fc(4)), Is.True);
        Assert.That(HousingPointDialogController.PlaceKind(1, maid, Fc(0xb)), Is.True);
        Assert.That(HousingPointDialogController.PlaceKind(1, plain, Fc(4)), Is.False, "no maid id");
        Assert.That(HousingPointDialogController.PlaceKind(1, maid, Fc(4, on: false)), Is.False, "no function cube");
        Assert.That(HousingPointDialogController.PlaceKind(2, plain, Fc(3, 1)), Is.True);
        Assert.That(HousingPointDialogController.PlaceKind(2, plain, Fc(3, 2)), Is.False);
        Assert.That(HousingPointDialogController.PlaceKind(4, plain, Fc(0xb)), Is.True);
        Assert.That(HousingPointDialogController.PlaceKind(4, plain, Fc(4)), Is.False);
        Assert.That(HousingPointDialogController.PlaceKind(4, plain, null), Is.False);

        var t = new UgcMapTable(new Dictionary<int, XDocument>
        {
            [5] = X("<ugcmap><group no='1' installableBuildingCount='9' maidCount='2' triggerCount='3' installNpcCount='4'/></ugcmap>"),
        });
        var g = t.GroupOf(5, 1);
        Assert.That(new[] { 0, 1, 2, 4, 3 }.Select(m => HousingPointDialogController.PlaceLimit(m, g)), Is.EqualTo(new[] { 9, 2, 3, 4, 0 }));
        Assert.That(HousingPointDialogController.PlaceLimit(1, null), Is.EqualTo(0));
    }

    [Test]
    public void TheTablesKeyTheGradeAndTheLargestPointNotAbove()
    {
        var t = Mastery();
        Assert.That((t.MaxGrade, t.GradeCount, t.RewardCount), Is.EqualTo((2, 2, 2)));
        Assert.That((t.Value(1), t.Value(3)), Is.EqualTo(((uint?)100, (uint?)null)));
        Assert.That(new long[] { 0, 4, 5, 14, 15, 99 }.Select(t.DropBox), Is.EqualTo(new uint[] { 0, 0, 901, 901, 902, 902 }));
        var bad = new MasteryInteriorTable(
            X("<ms2><masteryUGCHousing><v grade='1' value='1'/><v grade='2' value='2' rewardJobItemID='1,2' rewardJobItemRank='1'/>" +
              "<v grade='3' value='3'/></masteryUGCHousing></ms2>"), null);
        Assert.That((bad.GradeCount, bad.MaxGrade), Is.EqualTo((1, 1)), "a list length mismatch ends the load");
        var c = Interiors();
        Assert.That(c.BonusCategories, Is.EqualTo(new[] { 7, 2 }));
        Assert.That((c.Bonus(7), c.Bonus(4)), Is.EqualTo((((uint, uint)?)(3u, 10u), ((uint, uint)?)null)));
    }

    // ---- the data and the movie -------------------------------------------------------------------------------------------------

    static readonly PerDataSet<(PackSet, MovieSource)> dataBySet = new();

    static (PackSet, MovieSource) Data()
    {
        if (dataBySet.Value.Item1 == null)
        {
            var p = TestData.Packs(DataSets.Dir());
            dataBySet.Value = (p, TestData.Movies(p));
        }
        return dataBySet.Value;
    }

    static IEnumerable<TestCaseData> Sets()
    {
        yield return DataSets.Name == "kms" ? new TestCaseData("restore").SetName("Restore") : new TestCaseData("gms2").SetName("Gms2");
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void TheRealTablesOpenAndTheMovieTakesEveryBuildCall(string set)
    {
        var (packs, src) = Data();
        var tables = new GameTables(packs, "en");
        var mastery = new MasteryInteriorTable(packs);
        Assert.That((mastery.MaxGrade, mastery.RewardCount), Is.Not.EqualTo((0, 0)), "masteryugchousing / ugchousingpointreward");
        Assert.That(mastery.Value(1), Is.Not.Null, "grade 1");
        var interiors = tables.CubeInteriors;
        Assert.That(interiors?.BonusCategories, Is.Not.Empty, "bonus categories");
        int top = interiors.BonusCategories[0];
        var sent = new List<IOutPacket>();
        var c = new HousingPointDialogController
        {
            Grade = () => 1, Exp = () => 10, TakenToday = () => false, Mastery = () => mastery, Interiors = () => interiors,
            CategoryCount = cat => cat == top ? 999 : 0, PlaceCount = m => (m, 10), OwnsHouse = () => true,
            CategoryName = tables.UgcCubeCategoryName, Send = sent.Add, Area = () => 1, Height = () => 1,
        };
        var model = new UiModel(tables) { HasLocalPlayer = true };
        var (rt, p) = src.Open(c.Movie, x => x.Budget = 40_000_000);
        p.StageW = 1280; p.StageH = 720;
        var host = new UiHost(p, c, model);
        Assert.That(host.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        foreach (string f in new[] { "buildInteriorInfo", "buildInteriorList", "buildInteriorExtension" })
            Assert.That(host.Has(host.Entity, f), Is.True, f);
        Assert.That(c.Point(), Is.GreaterThan(0));
        c.OnCubesChanged();
        for (int i = 0; i < 10; i++) p.Tick();
        Assert.That(rt.Errors, Is.Empty, "the three builds run without an error");
        Assert.That(c.OnCallback("OnRewardItem", []), Is.True);
        Assert.That(sent.Single(), Is.EqualTo(new HousingRewardRequest()));
        Assert.That(c.OnCallback("OnOpenLeisureGroup", []), Is.True);
    }
}
