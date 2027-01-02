using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The client's own sign beside the cross of every server window (<see cref="ServerMark"/>): its place, its words, its bubble.</summary>
public partial class ServerWindowTests
{
    const string Never = "Never a password", Means = "This is the sign";

    static Rig Marked(bool phone, string json = Three, bool gated = false, PhoneScreen? screen = null)
    {
        var r = new Rig(phone, json, screen, gated: gated);
        r.Hand.Words[ServerWindowView.FromKey.TrimStart('$')] = "From the server";
        r.Hand.Words[ServerMark.NeverKey.TrimStart('$')] = Never;
        r.Hand.Words[ServerMark.MeansKey.TrimStart('$')] = Means;
        r.View.Server = () => "Our server";
        return r;
    }

    static int Box(PlacedWindow w, ServerSpot spot, out PlaceRect at)
    {
        for (int i = 0; i < w.Places.Count; i++)
            if (w.Places[i].Hit.Part == (int) spot) { var p = w.Places[i]; at = new(p.X, p.Y, p.Width, p.Height); return i; }
        at = default;
        return -1;
    }
    readonly record struct PlaceRect(double X, double Y, double W, double H);

    [Test, GameData]
    public void TheSignStandsBesideTheCross()
    {
        var w = Marked(false).Pc;
        int from = Box(w, ServerSpot.From, out var sign), close = Box(w, ServerSpot.Close, out var cross);
        Assert.That((sign, cross), Is.EqualTo((new PlaceRect(455, 6, 26, 27), new PlaceRect(485, 6, 26, 27))));
        Assert.That(ServerWindow.TitleEnd, Is.EqualTo(447), "the title ends before it");
        Assert.That((from, close), Is.EqualTo((w.Places.Count - 2, w.Places.Count - 1)), "nothing lies over the two");
    }

    [Test, GameData]
    public void OnAPhoneTheSignIsAsLargeAsTheCross([Values(0, 1, 2)] int screen)
    {
        var page = Marked(true, screen: screens[screen]).Hand.Page;
        var (sign, cross) = (page.Bar.Parts.Single(p => p.Name == "from"), page.Bar.Parts.Single(p => p.Name == "close"));
        var m = page.M;
        Assert.That(sign.Box, Is.EqualTo(new PhoneRect(page.Inside.Right - 2 * m.Button - m.Gap, page.TitleBar.Y + m.Gap, m.Button, m.Button)));
        Assert.That((sign.Box.Y, sign.Box.H, sign.Box.Right <= cross.Box.X), Is.EqualTo((cross.Box.Y, cross.Box.H, true)));
        Assert.That(sign.Icons.Last(), Is.EqualTo(new PhoneIcon(PhoneServerWindow.SignPicture, sign.Icons.Last().Box, ServerMark.Color)));
        foreach (var t in page.Bar.Parts.Where(p => p != sign && p != cross).Select(p => p.Box))
            Assert.That(t.X >= sign.Box.Right || t.Right <= sign.Box.X || t.Y >= sign.Box.Bottom || t.Bottom <= sign.Box.Y || t.W > page.Inside.W / 2, Is.True, "nothing else of the bar lies there");
        Assert.That(page.Areas.Where(a => a.Name == "main").SelectMany(a => a.Parts).Select(p => p.Name), Does.Not.Contain("from"), "the line on the page is gone");
    }

    /// <summary>A press on the sign says whose window it is, and the server hears nothing; it is none of the presses a second a player has.</summary>
    [Test, GameData]
    public void APressOnTheSignOnlySays([Values] bool phone)
    {
        var r = Marked(phone, gated: true);
        var tips = new List<string>(); var aligns = new List<int>();
        if (!phone)
        {
            var (player, rest) = (r.Hand.PcHost.Player, r.Hand.PcHost.Player.External);
            player.External = (what, args) => { if (what == "Tooltip" && args[0] is "createTooltip") { var tip = (Ms2.Avm2.AsObject) args[2]; tips.Add(tip.GetDynamic("text") as string); aligns.Add(System.Convert.ToInt32(tip.GetDynamic("tooltipAlign"))); } return rest?.Invoke(what, args); };
        }
        r.Wait(1);
        for (int i = 0; i < 8; i++)
        {
            if (phone) { r.Hand.Tap("from"); Assert.That(r.Hand.Says(), Does.Contain(Never), "the page's own note"); r.Hand.Run(4); Assert.That(r.Hand.Says(), Does.Not.Contain(Never)); }
            else r.Hand.Click(ServerSpot.From);
        }
        // once for the mouse that came over it, and for each press
        if (!phone) Assert.That(tips, Has.Count.EqualTo(9).And.All.Contains("From the server: Our server").And.All.Contains(Never));
        Assert.That(aligns, Has.All.AnyOf(1, 2), "above the sign, or below it at the top of the screen");
        Assert.That(r.Sent, Is.Empty);
        if (!phone) Assert.That(r.Try("l/a", "go"), Is.EqualTo(1), "the eight were none of the five a second");
        Assert.That(r.View.SignWords, Is.EqualTo("From the server: Our server\n" + Never));
        r.View.Server = () => null;
        Assert.That(r.View.SignWords, Is.EqualTo("From the server\n" + Never), "streamer mode");
    }

    /// <summary>The title bar is what a window is dragged by, the sign in it too; a cross is not.</summary>
    [Test, GameData]
    public void AWindowIsDraggedByItsSignToo()
    {
        var w = Marked(false).Pc;
        int drags = 0, drops = 0;
        w.WindowDrag = () => drags++;
        w.WindowDrop = () => drops++;
        void Pull(ServerSpot spot)
        {
            Box(w, spot, out var b);
            var (x, y) = (b.X + b.W / 2, b.Y + b.H / 2);
            w.MouseDown(x, y);
            w.MouseMove(x + 30, y + 40);
            Assert.That(w.Pressing, Is.True, "the mouse may leave the window while it follows");
            w.MouseUp(x + 30, y + 40, false);
        }
        Pull(ServerSpot.From);
        Assert.That((drags, drops), Is.EqualTo((1, 1)));
        Pull(ServerSpot.Close);
        Assert.That((drags, drops), Is.EqualTo((1, 1)));
    }

    // ---- the bubble

    (Rig, List<string>) Bubbling(bool phone)
    {
        var seen = new List<string>();
        var r = Marked(phone, gated: true);
        // the window was open before the words of this test were there: it opens once more, at a server that is new
        r.View.Bubble.IsNew = () => seen.Count == 0;
        r.View.Bubble.Seen = () => seen.Add("seen");
        r.View.Bubble.Another();
        r.Wait(0.1);
        return (r, seen);
    }

    static bool Bubble(Rig r)
    {
        bool shows = r.View.Bubble.Shows;
        Assert.That(r.View.BubbleText, Is.EqualTo(shows ? Means : ""));
        if (r.Hand.Page is { } page)
        {
            page.Settle();
            var a = page.Areas.Single(x => x.Name == "bubble");
            Assert.That((a.Hidden, a.Airy), Is.EqualTo((!shows, true)));
            if (shows)
            {
                Assert.That(a.Box.X >= page.Inside.X && a.Box.Right <= page.Inside.Right && a.Box.Y < page.TitleBar.Bottom + page.M.Gap, Is.True, "at the sign, on the page");
                Assert.That(page.Areas.ToList().IndexOf(a), Is.GreaterThan(page.Areas.ToList().FindIndex(x => x.Name == "main")), "over what the server wrote");
            }
        }
        return shows;
    }

    [Test, GameData]
    public void TheBubbleComesOnceAndGoesByItself([Values] bool phone)
    {
        var (r, seen) = Bubbling(phone);
        Assert.That((Bubble(r), seen.Count), Is.EqualTo((true, 0)));
        r.Later(ServerMark.BubbleTime - 1);
        Assert.That(Bubble(r), Is.True);
        r.Later(2);
        Assert.That((Bubble(r), seen.Count), Is.EqualTo((false, 1)));
        r.View.Bubble.Another();
        r.Wait(1);
        Assert.That((Bubble(r), seen.Count), Is.EqualTo((false, 1)), "the next window of that server has none");
    }

    /// <summary>A press under the bubble does what it is for, and ends the bubble.</summary>
    [Test, GameData]
    public void ThePressThatEndsTheBubbleCounts([Values] bool phone)
    {
        var (r, seen) = Bubbling(phone);
        r.Later(2);
        r.Wait(1);
        Assert.That((Bubble(r), r.Try("l/a", "go")), Is.EqualTo((true, 1)));
        r.Wait(0.1);
        Assert.That((Bubble(r), seen.Count), Is.EqualTo((false, 1)));
    }

    const string PinLike = """{"title":"Pad","parts":[{"part":"number","id":"n","min":0,"max":9999,"value":1},{"part":"buttons","id":"go","buttons":[{"id":"set","text":"Set","ask":"Sure?"}]}]}""";

    static bool Sign(Rig r)
    {
        if (r.Pc is { } w) return Box(w, ServerSpot.From, out _) >= 0;
        r.Hand.Page.Settle();
        return r.Hand.Page.Bar.Parts.Any(p => p.Name == "from");
    }

    /// <summary>The sign means something only while it is on a server's windows and on nothing else: the client's own window has no sign, no
    /// bubble and no line about passwords, and the next window of the server has them all.</summary>
    [Test, GameData]
    public void AWindowOfTheClientsOwnHasNoSign([Values] bool phone)
    {
        var (r, seen) = Bubbling(phone);
        Assert.That((Sign(r), Bubble(r), r.View.SignWords.Contains(Never)), Is.EqualTo((true, true, true)));

        r.State.ShowOwn((System.Text.Json.Nodes.JsonObject) System.Text.Json.Nodes.JsonNode.Parse(PinLike), (_, _, _, _) => { });
        r.Later(0.1);
        r.Wait(0.1);
        Assert.That(r.State.Shown.IsOwn, Is.True);
        Assert.That((Sign(r), Bubble(r), r.View.From, r.View.SignWords, r.View.Warning ?? ""), Is.EqualTo((false, false, "", "", "")));
        Assert.That(seen, Is.Empty, "a bubble that left with its window was not read");
        r.Later(ServerMark.BubbleTime + 1);
        Assert.That((Bubble(r), seen.Count), Is.EqualTo((false, 0)), "nor does it come here");

        r.State.Take(new Ms2.Net.Packets.ServerWindowMessage.Offer(2, System.Text.Encoding.UTF8.GetBytes("""{"entries":[{"id":"board","title":"Event board"}]}""")));
        r.State.Ask("board");
        r.State.Take(new Ms2.Net.Packets.ServerWindowMessage.Open(2, 1, Ms2.Net.Packets.ServerWindowCause.Act, r.Sent.OfType<Ms2.Net.Packets.ServerWindowAsk>().Last().Act, System.Text.Encoding.UTF8.GetBytes(PinLike)));
        r.Later(0.1);
        r.Wait(0.1);
        Assert.That(r.State.Shown.IsOwn, Is.False, r.State.TakeTrouble());
        Assert.That((Sign(r), Bubble(r), r.View.SignWords.Contains(Never), (r.View.Warning ?? "").Length > 0), Is.EqualTo((true, true, true, true)));
    }

    /// <summary>The question of the client's own window does not say that it is the server's.</summary>
    [Test, GameData]
    public void AQuestionOfTheClientsOwnWindowIsNotFromTheServer()
    {
        var r = Marked(false);
        var held = r.State.ShowOwn((System.Text.Json.Nodes.JsonObject) System.Text.Json.Nodes.JsonNode.Parse(PinLike), (_, _, _, _) => { });
        r.Later(0.1);
        r.Press("go", "set");
        Assert.That(held.Question, Is.Not.Null);
        Assert.That(r.C.QuestionText(held.Question), Is.EqualTo("Sure?"));
    }

    /// <summary>A press in the moment the bubble came was not by somebody who read it.</summary>
    [Test]
    public void AnEarlyPressDoesNotCountAsRead()
    {
        int seen = 0;
        var b = new ServerMarkBubble { IsNew = () => seen == 0, Seen = () => seen++ };
        Assert.That((b.Tick(10), b.Shows), Is.EqualTo((true, true)));
        b.Tick(10.5);
        b.Press();
        Assert.That((b.Tick(10.6), b.Shows, seen), Is.EqualTo((true, false, 0)));
        b.Another();
        Assert.That((b.Tick(20), b.Shows), Is.EqualTo((true, true)), "the next window says it again");
        b.Tick(21.5);
        b.Press();
        b.Press();
        Assert.That((seen, b.Tick(21.6), b.Shows), Is.EqualTo((1, true, false)));
        b.Another();
        Assert.That((b.Tick(30), b.Shows, seen), Is.EqualTo((false, false, 1)));
    }
}
