using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The line that counts down to an announced restart (<see cref="RestartNoticeController"/>).</summary>
[DataFixture]
public class RestartNoticeTests
{
    const int Minute = 60_000;

    sealed class Rig
    {
        public long Now = 1_000_000;
        public bool Ticker;
        public readonly List<RestartSay> Said = [];
        public readonly RestartCount Count;
        public readonly RestartNoticeController C;
        public readonly UiHost H;

        public Rig()
        {
            Count = new() { Now = () => Now, Chance = () => 0.5, Say = Said.Add };
            C = new() { Count = Count, Words = static key => key == LaunchText.RestartIn ? "In {0}" : key, Above = () => Ticker ? 1 : 0 };
            H = new UiHost(NativeServerNotice.NewHost(C).Player, C, HudTests.Model());
            H.Player.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
        }

        public void Plan(int ms, string reason = "New maps", byte plan = 1) { Count.Take(new RestartPlanned([.. new byte[15], plan], ms, 600, 20, reason)); C.Tick(); }
        public void Later(int ms) { Now += ms; Count.Tick(); C.Tick(); }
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

        public void Away() { H.Unload(); C.PartHost?.Release(); Count.Dispose(); }
    }

    [Test, GameData]
    public void ItCountsDownOverTheReason()
    {
        var r = new Rig();
        Assert.That(r.Shows.Item2, Is.Empty, "no restart, no line");
        r.Plan(10 * Minute);
        Assert.That(r.Shows, Is.EqualTo(("In 10:00", "New maps")));
        r.Later(1500);
        Assert.That(r.Shows, Is.EqualTo(("In 9:59", "New maps")));
        r.Later(10 * Minute);
        Assert.That(r.Shows, Is.EqualTo((LaunchText.RestartNow, "New maps")));
        r.Count.Take(new RestartEnded());
        r.C.Tick();
        Assert.That(r.Shows.Item2, Is.Empty);
        r.Away();
    }

    [Test, GameData]
    public void WithoutAReasonTheTimeStandsAlone()
    {
        var r = new Rig();
        r.Plan(2 * Minute, "");
        Assert.That(r.Shows, Is.EqualTo(("", "In 2:00")));
        r.Away();
    }

    [Test, GameData]
    public void TheCrossFoldsItAwayUntilTheLastMinute()
    {
        var r = new Rig();
        r.Plan(3 * Minute);
        r.C.Native.Left();
        r.C.Tick();
        Assert.That(r.Shows.Item2, Is.Empty);
        r.Later(Minute);
        Assert.That(r.Shows.Item2, Is.Empty);
        r.Later(Minute);
        Assert.That(r.Shows, Is.EqualTo(("In 1:00", "New maps")));
        r.C.Native.Left();
        r.Later(30_000);
        Assert.That(r.Shows.Item2, Is.Empty, "in the last minute the cross puts it away for good");
        r.Away();
    }

    [Test, GameData]
    public void AMovedRestartBringsItBack()
    {
        var r = new Rig();
        r.Plan(5 * Minute);
        r.C.Native.Left();
        r.Plan(5 * Minute);
        Assert.That(r.Shows.Item2, Is.Empty, "the same time again is no news");
        r.Plan(20 * Minute);
        Assert.That(r.Shows, Is.EqualTo(("In 20:00", "New maps")));
        r.Away();
    }

    [Test, GameData]
    public void APressSaysItAgainInTheChat()
    {
        var r = new Rig();
        r.Plan(5 * Minute);
        r.Said.Clear();
        r.Press(40, 22);
        Assert.That(r.Said, Is.EqualTo(new[] { RestartSay.Planned }));
        Assert.That(r.Shows.Item2, Is.EqualTo("New maps"), "and the line stays");
        r.Away();
    }

    [Test, GameData]
    public void ItStandsUnderTheTicker()
    {
        var r = new Rig();
        r.Plan(5 * Minute);
        double y = ((AsDisplayObject) r.H.Entity).y;
        r.Ticker = true;
        r.C.Tick();
        Assert.That(((AsDisplayObject) r.H.Entity).y - y, Is.EqualTo(NoticeLineController.Below).Within(0.01));
        r.Away();
    }

    /// <summary>It is there for minutes: between two seconds it costs nothing.</summary>
    [Test, GameData]
    public void BetweenTwoSecondsItAllocatesNothing()
    {
        var r = new Rig();
        r.Plan(5 * Minute);
        r.C.Tick();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) r.C.Tick();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(200));
        r.Away();
    }
}
