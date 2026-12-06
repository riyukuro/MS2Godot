using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;
using Maple2.PacketLib.Tools;

namespace Ms2.Ui.Tests;

/// <summary>The fitting doll window (uifittingdolldialog, vfunc_28 @0x1419339d0, SendFittingDoll @0x141933390, CanWearEquipment
/// @0x141934430, EnableTransformButton @0x141934340, FUN_141934070, OnConfirmTransform @0x141934c10; FUN_14121b840 notices;
/// needs MS2_DATA): the transform callback's results, the confirm box, the button waiting on the player state, the bag members
/// and the close. Texts are not compared.</summary>
[NonParallelizable]
[DataFixture]
public class FittingDollDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables Tables()
    {
        if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
        return new GameTables(packs, "en");
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    sealed class Rig
    {
        public readonly FittingDollDialogController C = new() { DollId = 77 };
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<FittingDollNotice> Notices = new();
        public readonly List<string> Bags = new();
        public readonly List<string> Freed = new();
        public readonly GameTables T = Tables();
        public readonly UiHost Host;
        public Func<string> Errs;
        public int State;
        public (int, bool) Wear = (0, false);

        public Rig(bool player = true)
        {
            var model = new UiModel(T) { HasLocalPlayer = player };
            C.Send = Sent.Add;
            C.ShowBox = Boxes.Add;
            C.ShowNotice = Notices.Add;
            C.HasPlayer = () => player;
            C.OwnsPlot = _ => true;
            C.Doll = id => id == 77 ? new FittingDollView(11000001, false, 1) : null;
            C.CanWear = _ => Wear;
            C.PlayerState = () => State;
            C.CreateBag = (n, id, skin) => Bags.Add($"{n}/{id}/{skin}");
            C.FreeBag = Freed.Add;
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Errs = () => string.Join("; ", rt.Errors);
            Host = new UiHost(p, C, model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }

        public bool ButtonEnabled() => Rt.ToBoolean(Host.Get(Host.Child("m_transform"), "enabled"));
    }

    [GameData]
    [Test]
    public void TheDollCanWearSendsTheTransformAndTheButtonWaits()
    {
        var r = new Rig();
        Assert.That(r.ButtonEnabled(), Is.True);
        Assert.That(r.C.OnCallback("OnTransform", new object[0]), Is.True);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(Bytes(r.Sent[0]), Is.EqualTo(new byte[] { 3, 77, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(r.C.Transforming, Is.True);
        Assert.That(r.ButtonEnabled(), Is.False);
        Assert.That(r.Notices, Is.Empty);
    }

    [GameData]
    [Test]
    public void TheButtonComesBackOnceThePlayerLeftTheTransformState()
    {
        var r = new Rig();
        r.C.OnCallback("OnTransform", new object[0]);
        r.State = FittingDollDialogController.TransformState;
        r.C.Update();
        Assert.That(r.ButtonEnabled(), Is.False, "still transforming");
        r.State = 1;
        r.C.Update();
        Assert.That(r.ButtonEnabled(), Is.True);
        Assert.That(r.C.Transforming, Is.False);
    }

    [GameData]
    [TestCase(2, 0x85c, 0)]
    [TestCase(0xd, 0x86a, 0)]
    [TestCase(0x15, 0x86b, 0)]
    [TestCase(0x30, 0x85e, 0x30)]
    public void ARefusalShowsItsNoticeAndSendsNothing(int result, int id, int param)
    {
        var r = new Rig();
        r.Wear = (result, false);
        Assert.That(r.C.OnCallback("OnTransform", new object[0]), Is.True);
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Boxes, Is.Empty);
        Assert.That(r.Notices, Is.EqualTo(new[] { new FittingDollNotice(id, null, param) }));
        Assert.That(r.ButtonEnabled(), Is.True);
    }

    [Test]
    public void TheKeyNoticesCarryNoStringId()
    {
        Assert.That(FittingDollNotice.For(0x13), Is.EqualTo(new FittingDollNotice(0, "s_item_err_binditem_by_gemstone", 0)));
        Assert.That(FittingDollNotice.For(0x14), Is.EqualTo(new FittingDollNotice(0, "s_fittingdoll_failswap", 0)));
        foreach (var (code, id) in new[] { (0xc, 0x863), (3, 0x85f), (4, 0x860), (1, 0x85d), (5, 0x864), (6, 0x865), (7, 0x866), (8, 0x867), (0x10, 0x868), (0x12, 0x869) })
            Assert.That(FittingDollNotice.For(code).StringId, Is.EqualTo(id), $"code {code}");
    }

    [GameData]
    [Test]
    public void ABoundItemAsksFirstAndOnlyTheYesAnswerSends()
    {
        var r = new Rig();
        r.Wear = (0, true);
        Assert.That(r.C.OnCallback("OnTransform", new object[0]), Is.True);
        Assert.That(r.Sent, Is.Empty, "nothing is sent before the answer");
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        Assert.That(r.Notices, Is.Empty);
        Assert.That(r.ButtonEnabled(), Is.True);
        r.C.OnConfirmTransform(1, r.Boxes[0]);
        Assert.That(r.Sent, Is.Empty);
        r.C.OnConfirmTransform(0, r.Boxes[0]);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(r.C.Transforming, Is.True);
    }

    [GameData]
    [Test]
    public void WithNoPlayerTheCallbackDoesNothing()
    {
        var r = new Rig(player: false);
        Assert.That(r.C.OnCallback("OnTransform", new object[0]), Is.False);
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Bags, Is.Empty);
    }

    [GameData]
    [Test]
    public void TheBagIsCreatedForTheDollAndTheMembersAreSetWithoutErrors()
    {
        // bagID / owner have no getter in the movie, so the values are checked at the bag hook; the write must raise nothing
        var r = new Rig();
        Assert.That(r.Bags, Is.EqualTo(new[] { "FittingDollDialog/77/False" }));
        Assert.That(r.Errs(), Is.Empty);
    }

    [GameData]
    [Test]
    public void AnEquipmentChangeRebuildsTheBagOnce()
    {
        var r = new Rig();
        r.Bags.Clear();
        r.C.OnItemEvent(0x6200046);
        r.C.Update();
        r.C.Update();
        Assert.That(r.Bags, Has.Count.EqualTo(1));
        r.C.OnItemEvent(1);
        r.C.Update();
        Assert.That(r.Bags, Has.Count.EqualTo(1), "another event class changes nothing");
    }

    [GameData]
    [Test]
    public void ClosingClearsTheDollAndFreesTheBag()
    {
        var r = new Rig();
        r.C.Close();
        Assert.That(r.C.DollId, Is.Zero);
        Assert.That(r.Freed, Is.EqualTo(new[] { "FittingDollDialog" }));
    }
}
