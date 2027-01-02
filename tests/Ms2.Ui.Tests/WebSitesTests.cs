using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Bench = PlainBench<WebSitesController, RoomPickWindow, PhoneRoomPickWindow, RoomPickModel>;

/// <summary>The sites that open without a question, in the window of the room picker, on the desktop and on a phone.</summary>
[DataFixture]
public class WebSitesTests
{
    static GameTables Tables => GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");

    /// <summary>So many sites of one server, the first of them for a second server too.</summary>
    static WebSites Sites(int n)
    {
        var s = new WebSites();
        for (int i = 0; i < n; i++) s.Add("home.example:6000", $"site{i}.example:443");
        if (n > 0) s.Add("second.example:6000", "site0.example:443");
        return s;
    }

    static Bench Open(WebSites s, bool phone, double text = 1, PhoneScreen? screen = null) => Of(new WebSitesController(s), phone, text, screen);
    static Bench Of(WebSitesController c, bool phone, double text = 1, PhoneScreen? screen = null) =>
        new(c, new UiModel(Tables), static c => new RoomPickWindowHost(c), static kit => new PhoneRoomPickWindow(kit), phone, text, screen);

    static void Tick(Bench b, int row)
    {
        if (b.Phone != null) { b.Tap("room " + row); return; }
        b.Pc.List.Show(row, (int)RoomPickWindow.RowHeight);
        b.Press(RoomPickWindow.Rows.X + 40, b.Pc.List.YOf(row) + 15);
    }

    static void AskAlways(Bench b) { if (b.Phone != null) b.Tap("recommended"); else b.Press(RoomPickWindow.AllWideBox.X + 300, RoomPickWindow.AllWideBox.Y + 12); }
    static void Ok(Bench b, int times = 1) { if (b.Phone != null) b.Tap("ok", times); else b.Press(RoomPickWindow.OkButton, times); b.Settle(); }
    static void Cancel(Bench b) { if (b.Phone != null) b.Tap("cancel"); else b.Press(RoomPickWindow.CancelButton); b.Settle(); }

    [Test, GameData]
    public void OkTakesTheSitesWithoutATickOffForAllServersAndTheOthersStay([Values] bool phone)
    {
        var s = Sites(3);
        int saves = 0;
        s.Save = _ => saves++;
        var b = Open(s, phone);
        Assert.That(b.Model.Rows.Select(static r => r.Text), Is.EqualTo(new[] { "site0.example", "site1.example", "site2.example" }), "a site of two servers is one line, and no server is named");
        Assert.That(Enumerable.Range(0, 3).All(b.Model.IsTicked), "what opens without a question has its tick");
        Assert.That(b.Model.All, Is.False);
        Tick(b, 0);
        Assert.That((b.Model.IsTicked(0), b.Model.All, s.Count), Is.EqualTo((false, false, 4)), "nothing is taken off before OK");
        Ok(b, 2);
        Assert.That(s.All.Select(static e => e.Site), Is.EqualTo(new[] { "site1.example:443", "site2.example:443" }));
        Assert.That((b.C.IsClosed, saves), Is.EqualTo((true, 2)), "once for each server");
    }

    [Test, GameData]
    public void TheButtonAboveIsNoTickAtAll([Values] bool phone)
    {
        var s = Sites(3);
        var b = Open(s, phone);
        AskAlways(b);
        Assert.That((b.Model.All, Enumerable.Range(0, 3).Any(b.Model.IsTicked)), Is.EqualTo((true, false)));
        Tick(b, 1);
        Assert.That((b.Model.All, b.Model.IsTicked(1)), Is.EqualTo((false, true)));
        Tick(b, 1);
        Assert.That(b.Model.All, Is.True, "the last tick gone is the same");
        Ok(b);
        Assert.That(s.Count, Is.Zero);
    }

    [Test, GameData]
    public void CancelAndEscapeChangeNothing([Values] bool phone)
    {
        foreach (bool escape in new[] { false, true })
        {
            var s = Sites(3);
            var b = Open(s, phone);
            AskAlways(b);
            if (escape) { b.C.EscapeKey(); b.Settle(); } else Cancel(b);
            Assert.That((b.C.IsClosed, s.Count), Is.EqualTo((true, 4)));
        }
    }

    [Test, GameData]
    public void ASiteAddedWhileTheListIsOpenStays([Values] bool phone)
    {
        var s = Sites(2);
        var b = Open(s, phone);
        AskAlways(b);
        s.Add("home.example:6000", "later.example:443");
        Ok(b);
        Assert.That(s.All.Single().Site, Is.EqualTo("later.example:443"));
    }

    [Test, GameData]
    public void WithoutASiteTheButtonAboveIsChosen([Values] bool phone)
    {
        var b = Open(new WebSites(), phone);
        Assert.That((b.Model.Rows.Count, b.Model.All), Is.EqualTo((0, true)));
        AskAlways(b);
        Ok(b);
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void ALongSiteKeepsItsEndAndItsTooltipSaysAllOfIt()
    {
        string name = new string('w', 60) + "." + new string('w', 60) + ".example";
        var s = new WebSites();
        s.Add("home.example:6000", name + ":443");
        s.Add("home.example:6000", "short.example:8443");
        var rows = Open(s, false).Model.Rows;
        Assert.That((WebQuestionBox.Wide(rows[0].Text) <= WebSitesController.LineLetters, rows[0].Text.Length > 30, rows[0].Text[..3], rows[0].Tip), Is.EqualTo((true, true, "...", name)));
        Assert.That(name, Does.EndWith(rows[0].Text[3..]));
        Assert.That((rows[1].Text, rows[1].Tip), Is.EqualTo(("short.example:8443", (string)null)), "only the usual port is left out");
    }

    /// <summary>On a phone there is no tooltip: the whole name stands under the one that lost its front, in a card high enough for it.</summary>
    [Test, GameData]
    public void OnAPhoneALongSiteIsWrittenOutUnderItsEnd([Values(1, 1.5, 2)] double text, [Values(44, 250)] int letters)
    {
        string name = string.Concat(Enumerable.Repeat("wide-name.", 30))[..(letters - 13)] + "owner.example";
        var s = new WebSites();
        s.Add("home.example:6000", "a.example:443");
        s.Add("home.example:6000", name + ":443");
        s.Add("home.example:6000", "z.example:443");
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
        {
            var b = Open(s, true, text, screen);
            b.FitsFingers();
            var l = b.Phone.Areas.Single(static a => a.Name == "rooms").List;
            Assert.That(l.Parts, Has.Count.EqualTo(3));
            for (int i = 0; i < 3; i++)
            {
                var p = l.Parts[i];
                if (i > 0) Assert.That(p.Box.Y, Is.GreaterThan(l.Parts[i - 1].Box.Bottom));
                foreach (var t in p.Texts)
                {
                    Assert.That(t.X + b.Phone.Kit.Width(t.Text, t.Size), Is.LessThanOrEqualTo(p.Box.Right), t.Text);
                    Assert.That((t.Y - t.Size / 2 >= p.Box.Y, t.Y + t.Size / 2 <= p.Box.Bottom), Is.EqualTo((true, true)), t.Text);
                }
            }
            Assert.That(l.Content, Is.EqualTo(l.Parts[2].Box.Bottom));
            var said = l.Parts[1].Texts;
            if (said.Count == 1) { Assert.That(said[0].Text, Is.EqualTo(name)); continue; }
            Assert.That((said[0].Text[0], name.EndsWith(said[0].Text[1..])), Is.EqualTo(('\u2026', true)), said[0].Text);
            Assert.That(string.Concat(said.Skip(1).Select(static t => t.Text)), Is.EqualTo(name));
            b.Tap("room 1");
            Assert.That(b.Model.IsTicked(1), Is.False);
        }
    }

    [Test, GameData]
    public void TheWindowMadeAnewForAnotherScreenKeepsTheTicks()
    {
        var b = Open(Sites(3), false);
        Tick(b, 1);
        b = Of(b.C, phone: true);
        Assert.That((b.Model.Rows.Count, b.Model.IsTicked(0), b.Model.IsTicked(1)), Is.EqualTo((3, true, false)));
    }

    [Test, GameData]
    public void ThePadBeginsAtTheSites()
    {
        var b = Open(Sites(12), false);
        b.Pad();
        Assert.That((RoomPickPart)PadWalk.On(b.Host).At.Kind, Is.EqualTo(RoomPickPart.Row));
    }

    [Test, GameData]
    public void EverythingFits([Values(0, 1, 12)] int n)
    {
        Open(Sites(n), false).StaysWhole();
        foreach (double text in new[] { 1, 1.5, 2 })
            foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
                Open(Sites(n), true, text, screen).FitsFingers();
    }
}
