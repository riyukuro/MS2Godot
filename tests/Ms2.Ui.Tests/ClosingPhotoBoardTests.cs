using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The dungeon closing photo drawn by the engine: the cards' places, what a press of the add friend button does and the photo's end,
/// on a PC and on phones.</summary>
[DataFixture]
public class ClosingPhotoBoardTests
{
    static readonly PerDataSet<PackSet> packs = new();
    static readonly PhoneScreen[] Phones = { new(3120, 1440, 512), new(2400, 1080, 400), new(1280, 720, 294) };

    static (double Text, double Tap) Least(PhoneScreen screen)
    {
        var m = new PhoneMetrics(screen, (int)ClosingPhotoLayout.Width);
        return (m.Small * ClosingPhotoLayout.Height / screen.Height, m.Tap * ClosingPhotoLayout.Height / screen.Height);
    }

    sealed class Case
    {
        public readonly DungeonClosingPhotoWindow W = new();
        public readonly List<IOutPacket> Sent = new();
        public DungeonClosingPhotoDialogController C;
        public ClosingPhotoHost Host;
        public UiHost Ui;
        public UiModel Model;
        public long Now = 10_000;
        public bool Open;
        public int Rewards, Unloads;
        public ClosingPhotoBoard Board => Host.Window;
        public ClosingPhotoCard[] Cards => Board.View.Cards;

        /// <summary>The photo's window on the stage; again for one that stands already, as after a switch of the option.</summary>
        public void Draw(PhoneScreen? phone = null, double width = 1920, double height = 1080)
        {
            var (text, tap) = phone is { } s ? Least(s) : (0, 0);
            Host = new(C, text, tap);
            (Host.Player.StageW, Host.Player.StageH) = (width, height);
            Ui = new UiHost(Host.Player, C, Model);
            Assert.That(Ui.Load(), Is.True);
            for (int i = 0; i < 10; i++) Host.Advance(0.05);
        }

        /// <summary>A press on the middle of a member's button; the board says itself where it is.</summary>
        public void Ask(int index, int times = 1)
        {
            var p = Board.PlaceOf(new((int)ClosingPhotoSpot.AddFriend, index));
            Assert.That(p, Is.Not.Null, "member " + index + " has the button");
            for (int i = 0; i < times; i++) Press(p.Value.X + p.Value.Width / 2, p.Value.Y + p.Value.Height / 2);
        }

        public void Press(double x, double y) { Board.MouseMove(x, y); Board.MouseDown(x, y); Board.MouseUp(x, y, false); }
    }

    static Case Make(int members, PhoneScreen? phone = null, Action<Case> before = null, int rank = 0)
    {
        var tables = GameTables.Shared(packs.Value ??= TestData.Packs(DataSets.Dir()), "en");
        var k = new Case { Model = new UiModel(tables) };
        k.Model.Player.Name = "Tester";
        var w = k.W;
        w.Tables = tables;
        w.NowMs = () => k.Now;
        w.FieldId = () => 2000001;
        w.LocalCharacterId = () => 1;
        w.FindPlayer = uid => new ClosingActor(uid, "Member" + uid, uid == 1 ? 10 : 100);
        w.Buddies = new BuddyBook { Send = k.Sent.Add };
        w.Open = () => k.Open = true;
        w.IsOpen = () => k.Open;
        w.CloseWindow = () => { k.Open = false; k.C?.Close(); w.AfterClose(); };
        w.CloseWindowAtOnce = () => { k.Open = false; k.C?.CloseAtOnce(); w.AfterClose(); };
        w.OpenReward = () => k.Rewards++;
        w.MassivePanel = static (_, _, _) => false;     // no banner: the photo opens at once
        before?.Invoke(k);
        k.C = new() { Window = w };
        k.C.Unloaded += () => k.Unloads++;
        w.OnClosingPhotoPacket(0, Enumerable.Range(1, members).Select(i => new ClosingPhotoEntry(i, rank, 0, 5)).ToList());
        k.Draw(phone);
        return k;
    }

    [Test]
    [GameData]
    public void EveryMemberHasACardWithItsNameJobRankAndButton()
    {
        var k = Make(4, before: static k => k.W.Buddies.Add(new BuddyInfo { Id = 9, CharacterId = 3, Name = "Member3" }), rank: 2);
        Assert.That(k.Cards.Select(static c => (c.Name, c.Job, c.Rank)), Is.EqualTo(new[] { ("Member1", 10, 2), ("Member2", 100, 2), ("Member3", 100, 2), ("Member4", 100, 2) }));
        Assert.That(k.Cards.Select(static c => c.CanAsk), Is.EqualTo(new[] { false, true, false, true }), "neither this character nor a friend");
        Assert.That(k.Cards.All(static c => c.Avatar && c.Text != ""), Is.True);
    }

    /// <summary>The movie's places on a PC (FUN_140e10010), its button at its own size and place.</summary>
    [Test]
    [GameData]
    public void ThePcsCardsStandWhereTheMoviesDo([Values(1, 4, 5, 10)] int members)
    {
        var lay = Make(members).Board.Layout;
        for (int i = 0; i < members; i++)
        {
            var (x, y, scale) = DungeonClosingPhotoDialogController.SlotLayout(i + 1, members);
            Assert.That(lay.CardAt(i), Is.EqualTo((960.0 + x, 540.0 + y)));
            Assert.That(lay.Scale * 100, Is.EqualTo(scale).Within(1e-9));
        }
        Assert.That((lay.NameScale, lay.RecordScale, lay.AskScale), Is.EqualTo((1.0, 1.0, 1.0)));
        Assert.That(lay.Ask, Is.EqualTo((129.0, 495.0, 168.0, 54.0)));
        Assert.That(lay.FigureScale, Is.EqualTo(1));
    }

    /// <summary>The photo stands in the middle of every stage, also of one that is lower or narrower than itself.</summary>
    [TestCase(1920, 1080)]
    [TestCase(1837, 1034)]
    [TestCase(3842, 2162)]
    [GameData]
    public void ThePhotoStandsInTheMiddleOfTheStage(int width, int height)
    {
        var k = Make(10);
        k.Ui.Unload();
        k.Draw(width: width, height: height);
        double At(string axis) => Convert.ToDouble(k.Ui.Get(k.Ui.Entity, axis));
        Assert.That((At("x"), At("y")), Is.EqualTo(((width - 1920) / 2.0, (height - 1080) / 2.0)));
    }

    /// <summary>On a phone the button is as large as a finger needs, the letters can be read, and nothing of a card lies over another part.</summary>
    [Test]
    [GameData]
    public void APhonesCardsHaveLargeEnoughButtonsAndLetters([ValueSource(nameof(Phones))] PhoneScreen screen, [Range(1, 10)] int members)
    {
        var k = Make(members, screen);
        var (text, tap) = Least(screen);
        var lay = k.Board.Layout;
        double s = lay.Scale;
        Assert.That(Math.Min(lay.Ask.Width, lay.Ask.Height) * s, Is.GreaterThanOrEqualTo(tap - 0.01));
        Assert.That(lay.RecordScale * ClosingPhotoLayout.RecordSize * s, Is.GreaterThanOrEqualTo(text - 0.01));
        Assert.That(lay.NameScale * ClosingPhotoLayout.NameSize * s, Is.GreaterThanOrEqualTo(text - 0.01));
        Assert.That(lay.Ask.Y + lay.Ask.Height, Is.LessThanOrEqualTo(lay.Record.Y), "the button over the record line");
        Assert.That(lay.Ask.Y, Is.GreaterThan(ClosingPhotoLayout.CardHeight / 2), "the button leaves the face free");
        Assert.That(ClosingPhotoLayout.HeadY + (ClosingPhotoLayout.FeetY - ClosingPhotoLayout.HeadY) * lay.FigureScale, Is.LessThanOrEqualTo(lay.Ask.Y + 0.01), "the button hides no more of the feet than the movie's");
        Assert.That(lay.FigureScale, Is.InRange(0.65, 1));
        Assert.That(lay.Ask.X, Is.GreaterThanOrEqualTo(0));
        Assert.That(lay.Record.Y + lay.Record.Height, Is.LessThanOrEqualTo(ClosingPhotoLayout.CardHeight));
        for (int i = 1; i < members; i++)
        {
            var p = k.Board.PlaceOf(new((int)ClosingPhotoSpot.AddFriend, i)).Value;
            var (x, y) = lay.CardAt(i);
            Assert.That(p.X >= x && p.Y >= y && p.X + p.Width <= x + ClosingPhotoLayout.CardWidth * s && p.Y + p.Height <= y + ClosingPhotoLayout.CardHeight * s, Is.True, "inside its card");
        }
    }

    [Test]
    [GameData]
    public void AStrangerIsAskedOnceHoweverOftenTheButtonIsPressed()
    {
        var k = Make(3);
        k.Ask(1, times: 3);
        Assert.That(k.Sent.OfType<BuddyRequest>().Select(static r => (r.Protocol, r.Name)), Is.EqualTo(new[] { (2, "Member2") }));
        Assert.That(k.Cards.Select(static c => c.Asked), Is.EqualTo(new[] { false, true, false }));
        Assert.That(k.Board.Enabled(new((int)ClosingPhotoSpot.AddFriend, 1)), Is.False);
        k.Ask(2);
        Assert.That(k.Sent, Has.Count.EqualTo(2), "the other member's own button");
        Assert.That(k.Open, Is.True, "a press on a button closes nothing");
    }

    /// <summary>A press beside the buttons does nothing.</summary>
    [Test]
    [GameData]
    public void APressOnACardAsksNobody()
    {
        var k = Make(2);
        var (x, y) = k.Board.Layout.CardAt(1);
        k.Press(x + 200, y + 200);
        Assert.That(k.Sent, Is.Empty);
        Assert.That(k.C.IsClosed, Is.False);
    }

    /// <summary>The option "Original windows" and a phone's turned screen draw the open photo anew: who was asked stays asked.</summary>
    [Test]
    [GameData]
    public void AMemberAskedStaysAskedWhenThePhotoIsDrawnAnew()
    {
        var k = Make(3);
        k.Ask(1);
        k.Ui.Unload();
        Assert.That(k.C.IsClosed, Is.False);
        k.Draw(Phones[1]);
        Assert.That(k.Cards.Select(static c => c.Asked), Is.EqualTo(new[] { false, true, false }));
        k.Ask(1);
        Assert.That(k.Sent, Has.Count.EqualTo(1));
    }

    /// <summary>Neither this character nor a friend has a button, so no press and no pad finds one there.</summary>
    [Test]
    [GameData]
    public void OnlyWhoCanBeAskedHasAButton()
    {
        var k = Make(4, before: static k => k.W.Buddies.Add(new BuddyInfo { Id = 9, CharacterId = 3, Name = "Member3" }));
        Assert.That(Enumerable.Range(0, 4).Select(i => k.Board.PlaceOf(new((int)ClosingPhotoSpot.AddFriend, i)) != null), Is.EqualTo(new[] { false, true, false, true }));
    }

    /// <summary>Switched to the original windows, the movie's button of a member asked already is grey too.</summary>
    [Test]
    [GameData]
    public void AMemberAskedStaysAskedInTheMovie()
    {
        var k = Make(3);
        k.Ask(1);
        k.Ui.Unload();
        k.Host.Release();
        var (rt, p) = TestData.Movies(packs.Value).Open(k.C.Movie, static r => r.Budget = 20_000_000, k.C.Libraries);
        (p.StageW, p.StageH) = (1920, 1080);
        var movie = new UiHost(p, k.C, k.Model);
        Assert.That(movie.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        bool Free(int slot) => Avm2.Rt.ToBoolean(movie.Get(movie.Child("m_addFriend", movie.Child("m_characterInfo", movie.Child("m_char" + slot))), "enabled"));
        Assert.That((Free(2), Free(3)), Is.EqualTo((false, true)));
    }

    /// <summary>Its time, Escape and a phone's Back each end the photo once, at once, and the rewards follow once.</summary>
    [Test]
    [GameData]
    public void TheTimeAndEscapeEndThePhotoOnce([Values] bool escape)
    {
        var k = Make(5);
        if (escape)
        {
            Assert.That(k.C.EscapeKey(), Is.True);
            k.C.EscapeKey();
        }
        else
        {
            k.Now += 8000; k.W.Tick();
            Assert.That(k.Open, Is.True, "eight seconds from five members");
            k.Now += 1; k.W.Tick();
        }
        Assert.That(k.C.IsClosed, Is.True, "no closing motion");
        k.Now += 60_000; k.W.Tick();
        Assert.That((k.Unloads, k.Rewards), Is.EqualTo((1, 1)));
    }

    /// <summary>At a large UI scale every card and its button still lie on the screen; the usual sizes stay the client's.</summary>
    [Test]
    [GameData]
    public void EveryCardLiesOnAPcsScreen([Values(1, 4, 5, 10)] int members, [Values(100, 120, 150, 200)] int percent, [Values(1280, 1920, 3840)] int width)
    {
        int height = width * 9 / 16;
        var k = Make(members);
        float asked = GameOption.Interface.ScaledViewportFactor(width, height, 1f, percent), its = 1 / asked, scale = k.C.StageScale(width, height, its);
        Assert.That(scale, Is.LessThanOrEqualTo(its));
        if (percent == 100) Assert.That(scale, Is.EqualTo(its).Within(1).Percent, "the client's own size");
        var l = k.Board.Layout;
        for (int i = 0; i < members; i++)
        {
            var (x, y) = l.CardAt(i);
            double left = width / 2.0 + (x - ClosingPhotoLayout.Width / 2) * scale, top = height / 2.0 + (y - ClosingPhotoLayout.Height / 2) * scale;
            Assert.That(left, Is.GreaterThanOrEqualTo(-0.01), "card " + i);
            Assert.That(top, Is.GreaterThanOrEqualTo(-0.01), "card " + i);
            Assert.That(left + ClosingPhotoLayout.CardWidth * l.Scale * scale, Is.LessThanOrEqualTo(width + 0.01), "card " + i);
            Assert.That(top + ClosingPhotoLayout.CardHeight * l.Scale * scale, Is.LessThanOrEqualTo(height + 0.01), "card " + i);
        }
    }

    /// <summary>At rest the photo asks for no drawing.</summary>
    [Test]
    [GameData]
    public void AStandingPhotoChangesNothing()
    {
        var k = Make(10);
        k.Board.TakeMarks();
        for (int i = 0; i < 20; i++) k.Host.Advance(0.05);
        Assert.That(k.Board.TakeMarks(), Is.EqualTo(PlacedMarks.None));
        Assert.That(k.Board.Counting, Is.False);
    }
}
