using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;
using Maple2.PacketLib.Tools;

namespace Ms2.Ui.Tests;

/// <summary>The beauty list (uibeautylistdialog, vfunc_28 @0x140f00730, SendBeautyMode10 @0x140f00610, IsSalonMap @0x140f006b0;
/// needs MS2_DATA): the three kinds, the goto-map warning from a map that is no salon, the send, and the close. Texts are not compared.</summary>
[NonParallelizable]
[DataFixture]
public class BeautyListDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables Tables()
    {
        if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
        return GameTables.Shared(packs, "en");
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    sealed class Rig
    {
        public readonly BeautyListDialogController C = new();
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly GameTables T = Tables();
        public int Field = 2000062;
        public bool CanMove;

        public Rig(bool player = true)
        {
            var model = new UiModel(T) { HasLocalPlayer = player };
            C.Send = Sent.Add;
            C.ShowBox = Boxes.Add;
            C.HasPlayer = () => player;
            C.FieldId = () => Field;
            C.CanMoveFromHere = () => CanMove;
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            var host = new UiHost(p, C, model);
            Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }
    }

    [GameData]
    [TestCase("onClickHair", 1)]
    [TestCase("onClickColoring", 5)]
    [TestCase("onClickFace", 3)]
    public void AClickOnASalonMapSendsTheKindAtOnce(string callback, int kind)
    {
        var r = new Rig();
        r.Field = r.T.BeautyHairShopGotoFieldId;
        Assert.That(r.Field, Is.Not.Zero, "the constants name the salon maps");
        Assert.That(r.C.OnCallback(callback, new object[0]), Is.True);
        Assert.That(r.Boxes, Is.Empty);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(Bytes(r.Sent[0]), Is.EqualTo(new byte[] { 10, (byte)kind, 0 }));
    }

    [GameData]
    public void EachOfTheThreeGotoFieldsIsASalonMap()
    {
        var t = Tables();
        foreach (int f in new[] { t.BeautyHairShopGotoFieldId, t.BeautyColorShopGotoFieldId, t.BeautyFaceShopGotoFieldId })
            Assert.That(BeautyListDialogController.IsSalonMap(t, f), Is.True);
        Assert.That(BeautyListDialogController.IsSalonMap(t, 1), Is.False);
    }

    [GameData]
    public void AClickFromAnotherMapAsksFirstAndTheAnswerSendsTheKind()
    {
        var r = new Rig();
        Assert.That(r.C.OnCallback("onClickColoring", new object[0]), Is.True);
        Assert.That(r.Sent, Is.Empty, "nothing is sent before the answer");
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        var box = r.Boxes[0];
        Assert.That(box.ArgInt(0, 0), Is.EqualTo(5));
        box.Callback(1, box);
        Assert.That(r.Sent, Is.Empty, "another answer sends nothing");
        box.Callback(0, box);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(Bytes(r.Sent[0]), Is.EqualTo(new byte[] { 10, 5, 0 }));
    }

    [GameData]
    public void WhereTheMapCanBeLeftTheKindIsSentWithoutTheBox()
    {
        var r = new Rig { CanMove = true };
        Assert.That(r.C.OnCallback("onClickFace", new object[0]), Is.True);
        Assert.That(r.Boxes, Is.Empty);
        Assert.That(Bytes(r.Sent.Single()), Is.EqualTo(new byte[] { 10, 3, 0 }));
    }

    [GameData]
    public void WithoutAPlayerNothingHappens()
    {
        var r = new Rig(false) { CanMove = true };
        Assert.That(r.C.OnCallback("onClickHair", new object[0]), Is.False);
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Boxes, Is.Empty);
    }

    [GameData]
    public void AnotherCallbackIsNotAnswered()
    {
        var r = new Rig();
        Assert.That(r.C.OnCallback("onClickSomething", new object[0]), Is.False);
        Assert.That(r.Sent, Is.Empty);
    }

    [Test]
    public void TheMoveRuleFollowsFun1418fe060()
    {
        Assert.That(BeautyListDialogController.CanMove(0, true, true, 0), Is.True, "own house, no channel");
        Assert.That(BeautyListDialogController.CanMove(0, true, false, 0), Is.False, "another's house");
        Assert.That(BeautyListDialogController.CanMove(0, false, true, 0), Is.False);
        Assert.That(BeautyListDialogController.CanMove(3, false, false, 0), Is.True, "a channel, no session state");
        Assert.That(BeautyListDialogController.CanMove(3, false, false, 2), Is.False);
    }
}
