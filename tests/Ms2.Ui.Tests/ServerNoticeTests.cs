using System.Text;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The line that stands for a window a server opened by itself (<see cref="NativeServerNotice"/>): a press shows it, the cross puts it away.</summary>
[DataFixture]
public class ServerNoticeTests
{
    sealed class Rig
    {
        public readonly List<IOutPacket> Sent = [];
        public double Now = 100;
        public bool Busy, Ticker;
        public readonly ServerWindowState State;
        public readonly ServerNoticeController C;
        public readonly UiHost H;

        public Rig()
        {
            State = new(Sent.Add, () => "en", () => Now) { Covered = () => Busy, Engaged = () => false };
            ServerWindowFixture.Connect(State);
            C = new() { State = State, Names = new ServerWindowNames(ProgressData.Of.Tables), Above = () => Ticker ? 1 : 0, Words = static key => key == ServerWindowView.FromKey ? "From the server" : key };
            H = new UiHost(NativeServerNotice.NewHost(C).Player, C, HudTests.Model());
            H.Player.Clock = () => Now * 1000;
            Assert.That(H.Load(), Is.True);
            Sent.Clear();
        }

        public void Open(uint window, string json = ServerWindowFixture.Board) { ServerWindowFixture.Open(State, window, json); Frame(); }
        public void Frame() { State.Tick(); C.Tick(); }

        public void Press(double x, double y)
        {
            H.Player.Tick();
            var at = (AsDisplayObject) H.Entity;
            H.Player.MouseMove(at.x + x, at.y + y);
            H.Player.MouseButton(true);
            H.Player.MouseButton(false);
            Frame();
        }

        public void Away() { H.Unload(); C.PartHost?.Release(); }
    }

    [Test, GameData]
    public void APressOnTheLineShowsTheWindow()
    {
        var r = new Rig();
        Assert.That(r.C.Native.Text, Is.Empty);
        r.Open(4);
        Assert.That(r.C.Native.Text, Is.EqualTo("Event board"));
        Assert.That(r.State.Shown, Is.Null, "nothing opens by itself");
        r.Press(40, 22);
        Assert.That((r.State.Shown?.Number, r.State.Notice, r.C.Native.Text), Is.EqualTo(((uint?) 4, (HeldWindow) null, "")));
        Assert.That(r.Sent, Is.Empty, "the window stays open at the server");
        r.Away();
    }

    [Test, GameData]
    public void TheServersNameStandsInTheLine()
    {
        var r = new Rig();
        string name = "Our server";
        r.C.Server = () => name;
        r.Open(4);
        r.C.Again();
        Assert.That((r.C.Native.From, r.C.Spoken(r.State.Notice)), Is.EqualTo(("From the server: Our server", "From the server: Our server. Event board")));
        r.C.Native.Drawn();
        name = "Hidden";
        r.C.Again();
        Assert.That((r.C.Native.From, r.C.Native.Dirty), Is.EqualTo(("From the server: Hidden", true)), "streamer mode went on");
        r.Away();
    }

    /// <summary>The page promises it for each notice: a title like the game's own does not pass for a message of the game.</summary>
    [Test, GameData]
    public void TheClientsOwnWordsStandAboveTheTitleAndAreSaidFirst()
    {
        var r = new Rig();
        r.Open(4, """{"title":"System notice"}""");
        Assert.That((r.C.Native.From, r.C.Native.Text), Is.EqualTo(("From the server", "System notice")));
        Assert.That(r.C.Spoken(r.State.Notice), Is.EqualTo("From the server. System notice"));
        r.Away();
    }

    /// <summary>Streamer mode put on while a notice stands hides the player's name in its title.</summary>
    [Test, GameData]
    public void APlayersNameInTheTitleFollowsStreamerMode()
    {
        var r = new Rig();
        r.Open(4, """{"title":{"player":"Anna"}}""");
        Assert.That(r.C.Native.Text, Is.EqualTo("Anna"));
        ((ServerWindowNames) r.C.Names).ShownName = static _ => "Player 1";
        r.C.Again();
        r.Frame();
        Assert.That(r.C.Native.Text, Is.EqualTo("Player 1"));
        r.Away();
    }

    [Test, GameData]
    public void TheCrossPutsItAwayAndTellsTheServerOnce()
    {
        var r = new Rig();
        r.Open(4);
        var box = r.C.Native.LeaveBox;
        r.Press(box.X + box.W / 2, box.Y + box.H / 2);
        r.Press(box.X + box.W / 2, box.Y + box.H / 2);
        Assert.That((r.State.Shown, r.State.Notice), Is.EqualTo(((HeldWindow) null, (HeldWindow) null)));
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new ServerWindowClosed(4) }));
        r.Away();
    }

    [Test, GameData]
    public void ItHidesWhileTheScreenIsTakenAndTakesNoPress()
    {
        var r = new Rig();
        r.Open(4);
        r.Busy = true;
        r.Frame();
        Assert.That(r.C.Native.Text, Is.Empty);
        r.Press(40, 22);
        Assert.That(r.State.Shown, Is.Null);
        r.Busy = false;
        r.Frame();
        Assert.That(r.C.Native.Text, Is.EqualTo("Event board"), "it waits");
        r.Away();
    }

    [Test, GameData]
    public void ItStandsBelowTheTickersLine()
    {
        var r = new Rig();
        r.Open(4);
        var at = (AsDisplayObject) r.H.Entity;
        double alone = at.y;
        r.Ticker = true;
        r.Frame();
        Assert.That(at.y - alone, Is.EqualTo(ServerNoticeController.Below));
        r.Ticker = false;
        r.Frame();
        Assert.That(at.y, Is.EqualTo(alone));
        r.Away();
    }

    [Test, GameData]
    public void ItFollowsAChangedTitleAndRestsForNothing()
    {
        var r = new Rig();
        r.Open(4);
        ServerWindowFixture.Change(r.State, 4, 2, """{"set":[{"id":"window","title":"Night board"}]}""");
        r.Frame();
        Assert.That(r.C.Native.Text, Is.EqualTo("Night board"));
        r.C.Native.TakeAnew();
        r.Frame();
        Assert.That(r.C.Native.TakeAnew(), Is.False, "nothing is drawn anew at rest");
        Assert.That(Alloc.Least(r.Frame), Is.Zero);
        r.Away();
    }

    /// <summary>A finger's place for the cross never takes more than half of the line.</summary>
    [Test, GameData]
    public void TheCrossLeavesRoomForTheLine([Values(0, 60, 400)] double reach)
    {
        var r = new Rig();
        r.C.Native.Reach = reach;
        Assert.That(r.C.Native.LeaveBox.W, Is.InRange(45, NativeServerNotice.Panel.W / 2));
        Assert.That(r.C.Native.TextRoom, Is.GreaterThan(80));
        r.Away();
    }
}
