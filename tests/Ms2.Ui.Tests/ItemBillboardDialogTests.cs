using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The item billboard dialog (uiitembillboarddialog, UIItemBillBoardDialog @0x140c308c0), run by its own ActionScript on the restored data
/// (MS2_DATA) and the GMS2 data (MS2_GMS2_DATA): the install form checks its texts and asks for the confirm box, a yes uses the item with
/// the "title'description'home" argument; the card of the server's mode 6 fills the customer movie; mode 7 gives the result banner; the
/// remove button sends mode 8 only from GM level 50.
/// </summary>
[DataFixture]
public class ItemBillboardDialogTests
{
    static readonly PerDataSet<(PackSet, MovieSource)> dataBySet = new();

    static (PackSet, MovieSource) Data(string set)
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

    sealed class Rig
    {
        public UiHost Host;
        public ItemBillboardDialogController C;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Banners = new(), Notices = new();
        public readonly List<MessageBoxData> Boxes = new();
        public object Child(string n, object parent = null) => Host.Child(n, parent);
        public string Text(object o) => Rt.ToString(Host.Get(o, "text"));
        public void Click(object button) => Host.Invoke(button, "dispatchEvent", Host.RT.Construct(Host.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));
    }

    static Rig Open(string set, Action<ItemBillboardDialogController> prepare, int gm = 0)
    {
        var (packs, src) = Data(set);
        var r = new Rig();
        var model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
        r.C = new ItemBillboardDialogController
        {
            Send = r.Sent.Add,
            Banner = r.Banners.Add,
            Notice = r.Notices.Add,
            ShowBox = r.Boxes.Add,
            GmLevel = () => gm,
            JobName = v => "job" + v,
            LocalTime = t => new DateTime(2023, 11, 15, 12, 30, 0),
            ProfilePath = (id, name) => "profile/" + id,
        };
        prepare(r.C);
        var (rt, p) = src.Open(r.C.Movie, x => x.Budget = 40_000_000);
        p.StageW = 1600; p.StageH = 1200;
        r.Host = new UiHost(p, r.C, model);
        Assert.That(r.Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        return r;
    }

    static BillboardInfo Card(bool home = true) =>
        new(11, 22, "Owner", "Visitor", 3, 10, "Bright title", "A long description", home, 1_700_000_000, 1_700_000_000 + 7200, 4455);

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Card_fills_the_customer_movie(string set)
    {
        var r = Open(set, c => Assert.That(c.OnPacket(new ItemBillboardMessage.Info(Card())), Is.True));
        var customer = r.Child("customerMovie", r.Child("m_content"));
        Assert.That(r.Text(r.Child("m_title", customer)), Is.EqualTo("Bright title"));
        Assert.That(r.Text(r.Child("m_desc", customer)), Is.EqualTo("A long description"));
        Assert.That(r.Text(r.Child("m_name", customer)), Is.EqualTo("Visitor"));
        Assert.That(Rt.ToBoolean(r.Host.Get(r.Child("m_homeButton", customer), "enabled")), Is.True);
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Card_without_home_disables_the_home_button(string set)
    {
        var r = Open(set, c => c.OnPacket(new ItemBillboardMessage.Info(Card(home: false))));
        var customer = r.Child("customerMovie", r.Child("m_content"));
        Assert.That(Rt.ToBoolean(r.Host.Get(r.Child("m_homeButton", customer), "enabled")), Is.False);
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Remove_sends_mode_8_only_from_gm_level_50(string set)
    {
        var low = Open(set, c => c.OnPacket(new ItemBillboardMessage.Info(Card())), gm: 49);
        low.C.SendRemove();
        Assert.That(low.Sent, Is.Empty);
        var high = Open(set, c => c.OnPacket(new ItemBillboardMessage.Info(Card())), gm: 50);
        high.C.SendRemove();
        Assert.That(high.Sent, Is.EqualTo(new IOutPacket[] { ItemBillboardRequest.ForOwner(4455) }));
        var w = new Maple2.PacketLib.Tools.ByteWriter();
        high.Sent[0].Write(w);
        Assert.That(w.ToArray()[0], Is.EqualTo(8));
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Install_form_checks_its_texts_and_a_yes_uses_the_item(string set)
    {
        var r = Open(set, c => Assert.That(c.OpenInstall(777), Is.True));
        Assert.That(r.C.Installing, Is.True);
        Assert.That(r.C.TryInstall("", "text", true), Is.False);
        Assert.That(r.Notices, Has.Count.EqualTo(1));
        Assert.That(r.C.TryInstall(new string('a', 16), "text", true), Is.False, "a title past 15 does nothing");
        Assert.That(r.C.TryInstall("title", new string('b', 101), true), Is.False, "a description past 100 does nothing");
        Assert.That(r.Boxes, Is.Empty);
        Assert.That(r.C.TryInstall("title", "desc", true), Is.True);
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        Assert.That(r.Boxes[0].Callback(1, r.Boxes[0]), Is.True);
        Assert.That(r.Sent, Is.Empty, "no is not a use");
        Assert.That(r.Boxes[0].Callback(0, r.Boxes[0]), Is.True);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        var use = (ItemUseRequest)r.Sent[0];
        Assert.That(use.Uid, Is.EqualTo(777));
        Assert.That(use.Argument.Split('\'').Length, Is.EqualTo(3), "title, description and the home check");
        Assert.That(r.C.Installing, Is.False, "the form closes after the use");
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Install_button_with_empty_title_gives_the_notice_and_a_filled_form_asks(string set)
    {
        var r = Open(set, c => c.OpenInstall(9));
        var form = r.Child("advertiserMovie", r.Child("m_content"));
        r.Click(r.Child("m_installButton", form));
        Assert.That(r.Notices, Has.Count.EqualTo(1), "empty title");
        Assert.That(r.Boxes, Is.Empty);
        r.Host.Set(r.Child("m_titleInput", form), "text", "Hello");
        r.Host.Set(r.Child("m_descInput", form), "text", "World");
        r.Click(r.Child("m_installButton", form));
        Assert.That(r.Boxes, Has.Count.EqualTo(1), "the confirm box");
    }

    [TestCaseSource(nameof(Sets))]
    [GameData]
    public void Install_result_notices_by_mode_7(string set)
    {
        var r = Open(set, c => c.OpenInstall(1));
        foreach (int result in new[] { 0, 2, 3, 1, 9 }) Assert.That(r.C.OnPacket(new ItemBillboardMessage.InstallResult(result)), Is.False);
        Assert.That(r.Banners, Has.Count.EqualTo(5));
        Assert.That(ItemBillboardDialogController.ResultKey(0), Does.EndWith("install_sucess"));
        Assert.That(ItemBillboardDialogController.ResultKey(2), Does.EndWith("max_account"));
        Assert.That(ItemBillboardDialogController.ResultKey(3), Does.EndWith("max_field"));
        Assert.That(ItemBillboardDialogController.ResultKey(1), Does.EndWith("install_fail"));
    }

    [Test]
    public void Opening_the_form_for_the_same_item_again_stays()
    {
        var c = new ItemBillboardDialogController();
        Assert.That(c.OpenInstall(5), Is.True);
        Assert.That(c.OpenInstall(5), Is.True, "before the load the form is only prepared again");
    }
}
