using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The report dialog's C++ side (UIReportDialog, uireportdialog.cpp): the onReport refusals and confirmation, the send
/// after yes, the block of a reported character, OnCancel. Needs MS2_DATA: the movie loads and gets SetMode.</summary>
[DataFixture]
public class ReportDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    sealed class Rig
    {
        public ReportDialogController C;
        public List<IOutPacket> Sent = new();
        public List<string> Notices = new();
        public List<MessageBoxData> Boxes = new();
        public int Nexts;

        public UiHost Host;
        public Player P;

        public Rig()
        {
            if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
            C = new ReportDialogController { Common = id => "t" + id, Send = Sent.Add, ShowBox = Boxes.Add, NextBox = () => Nexts++ };
            C.SystemNotice += Notices.Add;
            C.SetCharacterTarget(42, "Bad");
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            P = p;
            Host = new UiHost(p, C, new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true });
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }

        /// <summary>The close runs the movie's tween (SetTweenEnabled(1), uireportdialog.cpp:71): tick until it ends.</summary>
        public bool Closed()
        {
            for (int i = 0; i < 300 && !C.IsClosed; i++) P.Tick();
            return C.IsClosed;
        }

        public bool Report(string method, int mode, string text, bool a = true, bool b = false)
            => C.OnCallback("onReport", new object[] { method, mode, text, a, b, false, false, false });
    }

    [Test, GameData]
    public void NoCategoryAndNoTextRefuseWithTheirNotice()
    {
        var r = new Rig();
        r.Report("OnSelectCharacter", 1, "x", a: false);
        r.Report("OnSelectCharacter", 1, "", a: true);
        Assert.That(r.Notices, Is.EqualTo(new[] { "t" + 0x8a5, "t" + 0x8a4 }));
        Assert.That(r.Boxes, Is.Empty);
        Assert.That(r.Sent, Is.Empty);
    }

    [Test, GameData]
    public void ReportAsksFirstAndSendsOnlyAfterYes()
    {
        var r = new Rig();
        Assert.That(r.Report("OnSelectCharacter", 1, "spam", a: true, b: true), Is.True);
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        Assert.That(r.Sent, Is.Empty);
        r.C.OnMessageBox(null, 0, "report");
        Assert.That(r.Nexts, Is.EqualTo(1));
        var p = r.Sent.OfType<ReportRequest>().Single();
        Assert.That((p.Kind, p.Target, p.Text, p.Flags), Is.EqualTo((ReportKind.Character, "Bad", "spam", 3)));
        Assert.That(r.Sent.OfType<BuddyRequest>(), Is.Empty, "report alone does not block");
        Assert.That(r.Closed(), Is.True);
    }

    [Test, GameData]
    public void ReportAndBanBlocksTheCharacterAfterTheSend()
    {
        var r = new Rig();
        r.Report("OnSelectCharacter", 2, "spam");
        r.C.OnMessageBox(null, 0, "reportAndBan");
        Assert.That(r.Sent.First(), Is.InstanceOf<ReportRequest>());
        Assert.That(r.Sent.Skip(1).Single(), Is.EqualTo(BuddyRequest.Block(0, "Bad", "t" + 0x8af)));
    }

    [Test, GameData]
    public void NoLeavesTheDialogOpenAndSendsNothing()
    {
        var r = new Rig();
        r.Report("OnSelectCharacter", 1, "spam");
        r.C.OnMessageBox(null, 1, "report");
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.C.IsClosed, Is.False);
    }

    [Test, GameData]
    public void AnUnknownMethodShowsTheFailureBoxAndStaysOpen()
    {
        var r = new Rig();
        r.Report("OnSelectNothing", 1, "spam");
        r.C.OnMessageBox(null, 0, "report");
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Boxes, Has.Count.EqualTo(2), "the ask and the 0x8ac failure box");
        Assert.That(r.C.IsClosed, Is.False);
    }

    [Test, GameData]
    public void OnCancelCloses()
    {
        var r = new Rig();
        Assert.That(r.C.OnCallback("OnCancel", Array.Empty<object>()), Is.True);
        Assert.That(r.Closed(), Is.True);
    }

    [Test, GameData]
    public void ModeNamesFollowTheTargetKind()
    {
        var c = new ReportDialogController();
        c.SetCharacterTarget(1, "A"); Assert.That(c.Mode, Is.EqualTo("OnSelectCharacter"));
        c.SetPetTarget("A", "Rex"); Assert.That(c.Mode, Is.EqualTo("OnSelectPet"));
    }
}
