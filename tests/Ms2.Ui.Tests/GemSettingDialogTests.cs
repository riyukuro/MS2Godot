using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;
using Maple2.PacketLib.Tools;

namespace Ms2.Ui.Tests;

/// <summary>The transparency gem setting window (uigemsettingdialog as UIGemSettingDialog, UI 0x4e75): the load sets the boxes
/// from the worn gem or closes without it; OK sends the boxes as BadgeEquip mode 3 and the movie closes the window.</summary>
[DataFixture]
public class GemSettingDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static void Packs()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        src = TestData.Movies(packs);
    }

    static string Hex(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    sealed class Rig
    {
        public GemSettingDialogController C = new();
        public List<IOutPacket> Sent = new();
        public bool[] Gem;
        public UiHost Host;
        public Player Player;

        public Rig(int slot, bool[] gem)
        {
            Packs();
            Gem = gem;
            var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            C.Slot = slot;
            C.TransparencyHidden = () => Gem;
            C.Send = Sent.Add;
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Player = p;
            Host = new UiHost(p, C, model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) Player.Tick();
        }

        /// <summary>The OK button's handler as the movie runs it (onOk, then OnCloseDialog).</summary>
        public void Ok() => Host.Invoke(Host.Entity, "onOk", (object)null);
        public bool Box(string name) => C.GetCheckBoxValue(name);
        public bool Has(string name) => Host.Child(name) != null;
    }

    static readonly bool[] Flags = { true, false, true, false, false, true, false, true, true, true };

    [GameData]
    [Test]
    public void LoadSetsEveryBoxTheMovieHasFromTheGem()
    {
        var r = new Rig(4, Flags);
        Assert.That((r.C.IsClosed, r.Sent.Count), Is.EqualTo((false, 0)));
        var present = GemSettingDialogController.Boxes.Where(r.Has).ToList();
        Assert.That(present, Has.Count.GreaterThanOrEqualTo(9));
        for (int i = 0; i < Flags.Length; i++)
        {
            var box = GemSettingDialogController.Boxes[i];
            Assert.That(r.Box(box), Is.EqualTo(r.Has(box) && Flags[i]), box);
        }
    }

    [GameData]
    [Test]
    public void WithoutTheGemOrASlotTheLoadClosesAndOkSendsNothing()
    {
        var none = new Rig(4, null);
        Assert.That(none.C.IsClosed, Is.True);
        var noSlot = new Rig(-1, Flags);
        Assert.That(noSlot.C.IsClosed, Is.True);
        Assert.That(noSlot.C.OnCallback("onOk", Array.Empty<object>()), Is.True);
        Assert.That(none.Sent.Concat(noSlot.Sent), Is.Empty);
    }

    [GameData]
    [Test]
    public void OkSendsTheBoxesAsTheSettingAndTheMovieClosesTheWindow()
    {
        var r = new Rig(4, Flags);
        var cap = r.Host.Child("m_cp");
        r.Host.Set(cap, "selected", false);                                  // the player turns the cap box off
        r.Ok();
        var expect = Flags.Select((f, i) => i != 0 && f && r.Has(GemSettingDialogController.Boxes[i])).ToArray();
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Hex(new GemSettingRequest(4, expect)) }));
        Assert.That(Hex(r.Sent[0]).Substring(0, 4), Is.EqualTo("0304"));       // mode 3, the gem's slot
        for (int i = 0; i < 30 && !r.C.IsClosed; i++) r.Player.Tick();
        Assert.That(r.C.IsClosed, Is.True);
    }

    [GameData]
    [Test]
    public void OkAfterTheGemCameOffSendsNothing()
    {
        var r = new Rig(4, Flags);
        r.Gem = null;
        r.Ok();
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test]
    public void CancelSendsNothing()
    {
        var r = new Rig(4, Flags);
        r.Host.Invoke(r.Host.Entity, "onCancel", (object)null);
        for (int i = 0; i < 30 && !r.C.IsClosed; i++) r.Player.Tick();
        Assert.That((r.Sent.Count, r.C.IsClosed), Is.EqualTo((0, true)));
    }
}
