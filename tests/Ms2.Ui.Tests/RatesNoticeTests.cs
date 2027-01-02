using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;
using Ms2Godot.Tests;

namespace Ms2.Ui.Tests;

/// <summary>The line of a server's rates that are not 1x (<see cref="RatesNoticeController"/>).</summary>
[DataFixture]
public class RatesNoticeTests
{
    sealed class Rig
    {
        public double Now = 100;
        public int Opened;
        public readonly LiveRates Rates;
        public readonly RatesNoticeController C;
        public readonly UiHost H;

        public Rig()
        {
            Rates = new() { Clock = () => Now };
            C = new() { Rates = Rates, Words = static key => key == LaunchText.RatesUntil ? "Until {0}" : key, Zone = LiveRatesTests.Zone, Open = () => Opened++ };
            H = new UiHost(NativeServerNotice.NewHost(C).Player, C, HudTests.Model());
            H.Player.Clock = () => (long) (Now * 1000);
            Assert.That(H.Load(), Is.True);
        }

        public void Take(RatesMessage message) { Rates.Take(message); C.Tick(); }
        public (string, string) Shows => (C.Native.From, C.Native.Text);

        public void Press(double x, double y)
        {
            H.Player.Tick();
            var at = (AsDisplayObject) H.Entity;
            H.Player.MouseMove(at.x + x, at.y + y);
            H.Player.MouseButton(true);
            H.Player.MouseButton(false);
            C.Tick();
        }

        public void Away() { H.Unload(); C.PartHost?.Release(); }
    }

    static readonly RatesEvent Weekend = new(LiveRatesTests.Double, LiveRatesTests.Noon - 60, LiveRatesTests.Noon + 3600);

    [Test, GameData]
    public void ItStandsWhileTheRatesAreNotOne()
    {
        var r = new Rig();
        r.C.Tick();
        Assert.That(r.Shows.Item2, Is.Empty, "no rates, no line");
        r.Take(LiveRatesTests.State(LiveRatesTests.One));
        Assert.That(r.Shows.Item2, Is.Empty);
        r.Take(LiveRatesTests.State(LiveRatesTests.One, Weekend));
        Assert.That(r.Shows, Is.EqualTo(("Until 13:30", RatesWords.List(LiveRatesTests.Double, static k => k))));
        r.Take(LiveRatesTests.State(LiveRatesTests.Mixed));
        Assert.That(r.Shows, Is.EqualTo((LaunchText.RatesTitle, RatesWords.List(LiveRatesTests.Mixed, static k => k))));
        r.Take(LiveRatesTests.State(LiveRatesTests.One));
        Assert.That(r.Shows.Item2, Is.Empty);
        r.Away();
    }

    [Test, GameData]
    public void APressOpensTheWindowAndTheCrossPutsItAway()
    {
        var r = new Rig();
        r.Take(LiveRatesTests.State(LiveRatesTests.Mixed));
        r.Press(40, 22);
        Assert.That((r.Opened, r.Shows.Item2.Length > 0), Is.EqualTo((1, true)));
        var cross = r.C.Native.LeaveBox;
        r.Press(cross.X + cross.W / 2, cross.Y + cross.H / 2);
        Assert.That((r.Opened, r.Shows.Item2), Is.EqualTo((1, "")));
        r.Away();
    }

    [Test, GameData]
    public void AStandingLineAllocatesNothing()
    {
        var r = new Rig();
        r.Take(LiveRatesTests.State(LiveRatesTests.One, Weekend));
        for (int i = 0; i < 50; i++) r.C.Tick();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) r.C.Tick();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(200 * 16));
        r.Away();
    }
}
