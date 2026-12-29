using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The housing point window as the engine draws it, over the real controller: the day's reward is asked for once, and a larger house
/// is paid once (needs MS2_DATA).</summary>
[DataFixture]
public class HousingPointWindowTests
{
    sealed class Rig
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Mastery = new();
        public readonly List<string> Notices = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly HashSet<MessageBoxData> Open = new();
        public readonly Dictionary<int, int> Counts = new() { [7] = 3, [2] = 1 };
        public bool Taken, Planning, Building = true, Player = true, Shrinks = true;
        public long Now;
        public int Area = 5;
        public readonly HousingPointDialogController C;
        public readonly ProgressHand Hand;
        public HousingPointWindow Pc => (HousingPointWindow)Hand.Pc;

        public Rig(Action<Rig> with = null)
        {
            with?.Invoke(this);
            var table = new HousingExtendTable(XDocument.Parse("<ms2><v area='4' price='10'/><v area='5' price='20'/><v area='6' price='3000'/></ms2>"), XDocument.Parse("<ms2><v height='3' price='10'/><v height='4' price='500'/></ms2>"));
            C = new HousingPointDialogController
            {
                HasPlayer = () => Player, Grade = () => 1, Exp = () => 50, TakenToday = () => Taken, PlotModeOne = () => Planning, InCubeMode = () => Building, OwnsHouse = () => true,
                Mastery = HousingPointDialogTests.Mastery, Interiors = HousingPointDialogTests.Interiors, CategoryCount = cat => Counts.GetValueOrDefault(cat), PlaceCount = mode => (mode, mode * 10),
                CategoryName = cat => "cat" + cat, Common = id => id == 0x6fe ? "grade {0}" : "{0}/{1}", CommonByKey = k => k + " {0} {1}", TextByKey = k => "desc:" + k,
                Send = Sent.Add, MasteryOpen = () => false, OpenMastery = (tab, type) => Mastery.Add($"open {tab} {type}"),
                Table = () => table, Area = () => Area, Height = () => 4, FeatureEnabled = _ => Shrinks, Notice = Notices.Add,
                ShowBox = b => { Boxes.Add(b); Open.Add(b); }, QuestionStands = Open.Contains, Clock = () => Now,
            };
            Hand = new ProgressHand(C, ProgressData.Of.Model(50), false, () => { var h = new HousingPointWindowHost(C); return (h, h.Window); }, null);
        }

        public void Click(HousingPointSpot spot, int index = 0) => Hand.Click(spot, index);
        public void Say(int button) { var b = Boxes[^1]; Open.Remove(b); b.Callback(button, b); }
        public string Asked() { string all = string.Join(", ", Sent); Sent.Clear(); return all; }
    }

    [GameData]
    [Test]
    public void TheRewardIsAskedForOnce()
    {
        var r = new Rig();
        Assert.That(r.Hand.Lit(HousingPointSpot.Take), Is.True);
        r.Click(HousingPointSpot.Take);
        r.Click(HousingPointSpot.Take);
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new HousingRewardRequest() }), "a double press is one request");
        r.Taken = true;
        r.Hand.Redraws("the answer", r.C.RefreshInfo);
        Assert.That(r.Hand.Lit(HousingPointSpot.Take), Is.False);
        r.Click(HousingPointSpot.Take);
        r.C.OnCallback("onRewardItem", []);
        Assert.That(r.Sent, Has.Count.EqualTo(1), "taken today");
        r.Taken = false;
        r.C.RefreshInfo();
        r.Click(HousingPointSpot.Take);
        Assert.That(r.Sent, Has.Count.EqualTo(2), "the next day");
        r.Click(HousingPointSpot.Take);
        Assert.That(r.Sent, Has.Count.EqualTo(2));
        r.Now += (long)(OnceEach.Waits * 1000) + 1;
        r.Click(HousingPointSpot.Take);
        Assert.That(r.Sent, Has.Count.EqualTo(3), "a request that was never answered does not switch it off for good");
        Assert.That(new Rig(x => x.Planning = true).Hand.Lit(HousingPointSpot.Take), Is.False, "a planned house gives none");
    }

    [GameData]
    [Test]
    public void ALargerHouseIsAskedFirstAndPaidOnce()
    {
        var r = new Rig();
        foreach (var (spot, index, mode) in new[]
        {
            (HousingPointSpot.Larger, 0, HomeResizeRequest.AreaUp), (HousingPointSpot.Smaller, 0, HomeResizeRequest.AreaDown), (HousingPointSpot.Smaller, 1, HomeResizeRequest.HeightDown),
        })
        {
            int boxes = r.Boxes.Count;
            r.Click(spot, index);
            r.Click(spot, index);
            r.Click(HousingPointSpot.Larger);
            Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((boxes + 1, 0)), $"{spot} {index}: one question, and nothing is sent before its answer");
            r.Say(1);
            Assert.That(r.Sent, Is.Empty, "no");
            r.Click(spot, index);
            r.Say(0);
            Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new HomeResizeRequest(mode) }), $"{spot} {index}");
            r.Sent.Clear();
        }
        r.Click(HousingPointSpot.Larger, 1);
        Assert.That((r.Open.Count, r.Notices.Count, r.Sent.Count), Is.EqualTo((0, 1, 0)), "there is no higher house");
        r.Click(HousingPointSpot.Larger);
        r.Open.Clear();     // the map changed: the question went without an answer
        r.Click(HousingPointSpot.Larger);
        Assert.That(r.Open, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void WithoutTheFeatureAHouseDoesNotShrink()
    {
        var r = new Rig(x => x.Shrinks = false);
        Assert.That((r.Hand.Lit(HousingPointSpot.Smaller), r.Hand.Lit(HousingPointSpot.Smaller, 1), r.Hand.Lit(HousingPointSpot.Larger)), Is.EqualTo((false, false, true)));
        r.Click(HousingPointSpot.Smaller);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((0, 0)));
    }

    [GameData]
    [Test]
    public void ItIsAsHighAsItsRowsAndFolds()
    {
        var r = new Rig();
        Assert.That(r.Pc.View.Folded, Is.False, "open while building");
        int rows = r.Pc.View.Rows.Count;
        Assert.That(rows, Is.EqualTo(2), "a kind that gives no points has no row");
        double high = r.Pc.Height;
        Assert.That(high, Is.EqualTo(HousingPointWindow.ListY + rows * HousingPointWindow.RowHigh + HousingPointWindow.SizesUnder + HousingPointWindow.SizesHigh + HousingPointWindow.FoldHigh));
        r.Click(HousingPointSpot.Fold);
        Assert.That((r.C.Folded, r.Pc.Height), Is.EqualTo((true, HousingPointWindow.InfoHigh + HousingPointWindow.FoldHigh)));
        Assert.That(r.Pc.PlaceOf(new((int)HousingPointSpot.Larger)), Is.Null, "nothing hidden can be pressed");
        r.C.InOtherForm(() => r.Hand.Switch(false));
        Assert.That(r.C.Folded, Is.True, "another form keeps it folded");
        r.Click(HousingPointSpot.Fold);
        Assert.That(r.Pc.Height, Is.EqualTo(high));
        r.C.Fold(true);
        Assert.That((r.C.Folded, r.Pc.Height), Is.EqualTo((true, HousingPointWindow.InfoHigh + HousingPointWindow.FoldHigh)), "it gives way to the buttons of a small phone");
        r.C.Fold(false);
        Assert.That(new Rig(x => x.Building = false).C.Folded, Is.True, "folded while nobody builds");
        r.Click(HousingPointSpot.Grade);
        Assert.That(r.Mastery, Is.EqualTo(new[] { "open 2 8" }));
        r.Hand.StaysWhole(0, () => r.Pc.View.Fit, HousingPointSpot.Fold);
    }

    [GameData]
    [Test]
    public void NewPiecesShowAtOnceAndTheSameAgainDrawsNothing()
    {
        var r = new Rig();
        long point = r.Pc.View.Now.Point;
        r.Pc.TakeMarks();
        r.C.OnCubesChanged();
        Assert.That(r.Pc.Dirty, Is.False);
        r.Counts[2] = 0;
        r.Hand.Redraws("a piece is taken away", r.C.OnCubesChanged);
        Assert.That(r.Pc.View.Now.Point, Is.LessThan(point));
        r.Area = 6;
        r.Hand.Redraws("the house grew", r.C.Refresh);
        Assert.That(r.Pc.View.Now.Area, Does.Contain("6"));
        r.Hand.Close();
        Assert.DoesNotThrow(() => { r.C.OnCubesChanged(); r.C.RefreshInfo(); r.C.Refresh(); }, "late news of a closed window");
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test]
    public void AGamepadReachesEveryPart() => new Rig().Hand.PadReachesAll();
}
