using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window of the sites that open without a question.</summary>
public class WebSitesViewTests
{
    static PhoneKit Kit(double k = 1, double text = 1) =>
        new(new PhoneMetrics(new PhoneScreen(1 << 20, (int)(1440 * k), 96), 1700, text), new PhonePartsTests.Letters());

    static void Tap(SmallWindow v, string name)
    {
        var p = v.Find(name);
        Assert.That(p, Is.Not.Null, name);
        v.Press(p);
        if (v.Stale) v.Lay(Kit());
    }

    static WebSites Sites(int n)
    {
        var s = new WebSites();
        for (int i = 0; i < n; i++) s.Add("home.example:6000", $"site{i}.example:443");
        s.Add("second.example:6000", "site0.example:443");
        return s;
    }

    static WebSitesView Lay(WebSites s, double k = 1, double text = 1) { var v = new WebSitesView(s); v.Lay(Kit(k, text)); return v; }

    [Test]
    public void AChosenSiteIsForgottenForAllServersAndTheOthersStay()
    {
        var s = Sites(3);
        var v = Lay(s);
        Assert.That(v.Parts.Count(p => p.Name.StartsWith("site ")), Is.EqualTo(3), "a site of two servers is one line");
        Assert.That(v.Parts.SelectMany(p => p.Texts).Any(t => t.Text.Contains("6000")), Is.False, "no server's address");
        Tap(v, "remove");
        Assert.That((v.Note, s.Count), Is.EqualTo((WebSitesView.NoChoice, 4)));
        Tap(v, "site 0");
        Tap(v, "remove");
        Assert.That(s.All.Select(e => e.Site), Is.EqualTo(new[] { "site1.example:443", "site2.example:443" }));
    }

    [Test]
    public void ForgetAllAsksFirstAndBackIsANo()
    {
        var s = Sites(12);
        var v = Lay(s);
        Assert.That(v.Pages, Is.EqualTo(3));
        Tap(v, "next");
        Tap(v, "next");
        Assert.That(v.Parts.Count(p => p.Name.StartsWith("site ")), Is.EqualTo(2));
        Tap(v, "all");
        v.Back();
        v.Lay(Kit());
        Assert.That((s.Count, v.Find("yes")), Is.EqualTo((13, (PhonePart)null)));
        Tap(v, "all");
        Tap(v, "yes");
        Assert.That((s.Count, v.Find("empty") != null), Is.EqualTo((0, true)));
    }

    [Test]
    public void TheListStaysInsideTheFrame([Values(0, 1, 5, 12)] int n, [Values(0.25, 0.5, 1)] double k, [Values(1, 1.5)] double text)
    {
        var v = Lay(n == 0 ? new WebSites() : Sites(n), k, text);
        var m = Kit(k, text).M;
        int side = m.S(8) + m.Gap;
        foreach (var p in v.Parts.Where(p => p.Name != "window"))
            Assert.That((p.Box.X >= side, p.Box.Right <= v.Box.W - side, p.Box.Bottom <= v.Box.H - side + 3), Is.EqualTo((true, true, true)), p.Name);
    }
}
