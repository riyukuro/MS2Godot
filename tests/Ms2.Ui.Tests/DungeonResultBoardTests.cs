using Ms2.Avm2;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The dungeon's reward window drawn by the engine: what it shows of a result, what its buttons send and how often, its end, and its
/// places on a PC and on phones.</summary>
[DataFixture]
public class DungeonResultBoardTests
{
    static readonly PhoneScreen[] Phones = { new(3120, 1440, 512), new(2400, 1080, 400), new(1280, 720, 294) };
    static readonly (byte, int)[] none = [];
    static readonly (int, int, int)[] noItems = [];

    static (double Text, double Tap) Least(PhoneScreen screen)
    {
        var m = new PhoneMetrics(screen, (int)DungeonResultLayout.Width);
        return (m.Small * DungeonResultLayout.Height / screen.Height, m.Tap * DungeonResultLayout.Height / screen.Height);
    }

    sealed class Case
    {
        public readonly List<IOutPacket> Sent = new();
        public DungeonRewardDialogController C;
        public DungeonResultHost Host;
        public UiHost Ui;
        public UiModel Model;
        public long Now = 10_000;
        public int Marks, Unloads;
        public DungeonResultBoard Board => Host.Window;
        public DungeonResultView View => Board.View;
        public Type[] Types => Sent.Select(static p => p.GetType()).ToArray();

        /// <summary>A packet's window: the scene makes a controller of its own for each (DungeonRewardWindow).</summary>
        public void New(DungeonRewardPacket packet, Action<DungeonRewardDialogController> setup = null)
        {
            C = new DungeonRewardDialogController { PreloadTables = Model.Tables, NowMs = () => Now, Send = Sent.Add, MarkDungeonClear = () => Marks++ };
            C.Unloaded += () => Unloads++;
            setup?.Invoke(C);
            C.OnPacket(packet);
        }

        public void Draw(PhoneScreen? phone = null, double width = 1920, double height = 1080)
        {
            var (text, tap) = phone is { } s ? Least(s) : (0, 0);
            Host = new(C, text, tap);
            (Host.Player.StageW, Host.Player.StageH) = (width, height);
            Ui = new UiHost(Host.Player, C, Model);
            Assert.That(Ui.Load(), Is.True);
            Run(0.5);
        }

        public void Run(double seconds) { for (double t = 0; t < seconds - 1e-9; t += 0.05) Host.Advance(0.05); }

        public PlaceBox Of(ResultSpot spot, int index = 0)
        {
            var p = Board.PlaceOf(new((int)spot, index));
            Assert.That(p, Is.Not.Null, spot + " " + index);
            return new(p.Value.X, p.Value.Y, p.Value.Width, p.Value.Height);
        }

        public void Press(ResultSpot spot, int times = 1)
        {
            var p = Of(spot);
            double x = p.X + p.Width / 2, y = p.Y + p.Height / 2;
            for (int i = 0; i < times; i++) { Board.MouseMove(x, y); Board.MouseDown(x, y); Board.MouseUp(x, y, false); }
        }

        /// <summary>The bonus comes half a second after the result, the totals a second later.</summary>
        public void Totals()
        {
            Now += DungeonRewardDialogController.BonusDelayMs; C.Tick();
            Now += DungeonRewardDialogController.TotalsDelayMs; C.Tick();
        }
    }

    readonly record struct PlaceBox(double X, double Y, double Width, double Height)
    {
        public double Right => X + Width;
        public double Bottom => Y + Height;
        public bool Over(in PlaceBox o) => X < o.Right - 1e-6 && o.X < Right - 1e-6 && Y < o.Bottom - 1e-6 && o.Y < Bottom - 1e-6;
    }

    static Case Make(DungeonRewardPacket packet, PhoneScreen? phone = null, Action<DungeonRewardDialogController> setup = null)
    {
        var k = new Case { Model = new UiModel(DungeonRewardDialogTests.Tables()) };
        k.Model.Player.Name = "Tester";
        k.Model.Player.SubJob = 100;
        k.New(packet, setup);
        k.Draw(phone);
        return k;
    }

    static DungeonRoomData Room(bool leaves) => DungeonRewardDialogTests.RoomOf(r => r.GroupType > 0 && r.IsLeaveAfterCloseReward == leaves,
        leaves ? "a room that leaves after the reward" : "a room that stays");

    static DungeonRewardPacket Of(bool leaves, bool party = false) =>
        DungeonRewardDialogTests.Result((int)Room(leaves).Id, true, party, 65, 0, none, noItems, none, noItems);

    static DungeonRewardPacket With(int items, int bonusItems = 0, bool party = false)
    {
        int id = DungeonRewardDialogTests.AnItemId();
        return DungeonRewardDialogTests.Result((int)Room(false).Id, true, party, 65, 0, none, Enumerable.Repeat((id, 1, 1), items).ToArray(),
            none, Enumerable.Repeat((id, 1, 1), bonusItems).ToArray());
    }

    // ---- the buttons

    /// <summary>A room that stays: the button ends the window, which is gone when its end has been played; nothing is sent.</summary>
    [Test]
    [GameData]
    public void TheCloseButtonPlaysTheEndAndClosesOnce([Values(1, 3)] int presses)
    {
        var k = Make(Of(leaves: false));
        k.Press(ResultSpot.Close, presses);
        Assert.That((k.View.Closing, k.C.IsClosed, k.Marks), Is.EqualTo((true, false, 0)), "its end plays first");
        k.Run(1);
        Assert.That((k.C.IsClosed, k.Marks, k.Unloads), Is.EqualTo((true, 1, 1)));
        k.Run(1);
        Assert.That((k.Marks, k.Unloads, k.Sent.Count), Is.EqualTo((1, 1, 0)));
    }

    /// <summary>A room that leaves after the reward is asked once; a second press closes the window, so that it does not stand there without an answer.</summary>
    [Test]
    [GameData]
    public void ARoomThatLeavesIsAskedOnceAndTheNextPressCloses()
    {
        var k = Make(Of(leaves: true));
        k.Press(ResultSpot.Close);
        k.Run(1);
        Assert.That(k.Types, Is.EqualTo(new[] { typeof(DungeonRewardCloseRequest) }));
        Assert.That((k.View.Closing, k.C.IsClosed), Is.EqualTo((false, false)), "it waits for the room");
        k.Press(ResultSpot.Close, 3);
        k.Run(1);
        Assert.That((k.C.IsClosed, k.Marks, k.Sent.Count), Is.EqualTo((true, 1, 1)));
    }

    [Test]
    [GameData]
    public void ThePartyIsLeftOnceHoweverOftenTheButtonIsPressed()
    {
        var k = Make(Of(leaves: true, party: true));
        k.Press(ResultSpot.Leave, 3);
        k.Run(1);
        k.Press(ResultSpot.Leave);
        Assert.That(k.Types, Is.EqualTo(new[] { typeof(PartyLeaveRequest), typeof(DungeonRewardCloseRequest) }));
        k.Press(ResultSpot.Close);
        k.Run(1);
        Assert.That((k.C.IsClosed, k.Sent.Count), Is.EqualTo((true, 2)), "still closable");
    }

    [Test]
    [GameData]
    public void NobodyLeavesAPartyWhileTheWindowEndsOrWithoutAParty()
    {
        var k = Make(Of(leaves: false, party: true));
        k.Press(ResultSpot.Close);
        k.Press(ResultSpot.Leave);
        k.Run(1);
        Assert.That((k.C.IsClosed, k.Sent.Count), Is.EqualTo((true, 0)));
        Assert.That(Make(Of(leaves: false)).Board.PlaceOf(new((int)ResultSpot.Leave, 0)), Is.Null);
    }

    /// <summary>A button that does nothing any more is grey: the party's after its press, both while the window ends.</summary>
    [Test]
    [GameData]
    public void AButtonWithoutAnEffectIsGrey()
    {
        var k = Make(Of(leaves: true, party: true));
        (bool Close, bool Leave) Free() => (k.Board.Enabled(new((int)ResultSpot.Close, 0)), k.Board.Enabled(new((int)ResultSpot.Leave, 0)));
        Assert.That(Free(), Is.EqualTo((true, true)));
        k.Press(ResultSpot.Leave);
        Assert.That(Free(), Is.EqualTo((true, false)), "asked");
        k.Press(ResultSpot.Close);
        Assert.That(Free(), Is.EqualTo((false, false)), "its end plays");
        var other = Make(Of(leaves: false, party: true));
        other.Press(ResultSpot.Close);
        Assert.That(other.Board.Enabled(new((int)ResultSpot.Leave, 0)), Is.False, "not asked, but closing");
    }

    /// <summary>The window's end begins once, whoever asks for it.</summary>
    [Test]
    [GameData]
    public void TheEndBeginsOnce()
    {
        var k = Make(Of(leaves: false));
        Assert.That((k.View.Close(), k.View.Close()), Is.EqualTo((true, false)));
    }

    /// <summary>In a room that leaves after the reward the button says so.</summary>
    [Test]
    [GameData]
    public void TheButtonOfARoomThatLeavesHasItsOwnWord([Values] bool leaves) =>
        Assert.That(Make(Of(leaves)).View.CloseWord, Is.EqualTo(leaves ? "$s_dungeonReward_leave" : "$s_common_close"));

    /// <summary>A window drawn anew, as after a switch of the option, knows that the room was asked.</summary>
    [Test]
    [GameData]
    public void AWindowDrawnAnewDoesNotAskAgain()
    {
        var k = Make(Of(leaves: true, party: true));
        k.Press(ResultSpot.Leave);
        k.Ui.Unload();
        Assert.That(k.C.IsClosed, Is.False);
        k.Draw(Phones[1]);
        Assert.That(k.View.Asked, Is.True);
        k.Press(ResultSpot.Leave);
        Assert.That(k.Sent, Has.Count.EqualTo(2));
        k.Press(ResultSpot.Close);
        k.Run(1);
        Assert.That((k.C.IsClosed, k.Sent.Count), Is.EqualTo((true, 2)));
    }

    /// <summary>Escape closes the Korean client's window at once and not the global one's.</summary>
    [Test]
    [GameData]
    public void EscapeClosesOnlyTheKoreanWindow([Values] bool global)
    {
        var k = Make(Of(leaves: true), setup: c => c.IsGms2 = global);
        Assert.That(k.C.EscapeKey(), Is.EqualTo(!global));
        Assert.That((k.C.IsClosed, k.Marks, k.Sent.Count), Is.EqualTo((!global, global ? 0 : 1, 0)));
    }

    /// <summary>A second result in the frame the first window goes opens a new window with nothing left of the first.</summary>
    [Test]
    [GameData]
    public void AWindowOpenedInTheFrameTheLastOneClosedStartsAnew()
    {
        var k = Make(Of(leaves: true, party: true));
        k.Press(ResultSpot.Leave);
        k.C.Close();
        k.New(Of(leaves: true));
        k.Draw();
        Assert.That((k.C.IsClosed, k.View.Asked, k.View.CanLeaveParty, k.View.Closing), Is.EqualTo((false, false, false, false)));
        k.Press(ResultSpot.Close);
        Assert.That(k.Types.Last(), Is.EqualTo(typeof(DungeonRewardCloseRequest)));
        Assert.That(k.Sent, Has.Count.EqualTo(3));
    }

    // ---- what it shows

    [Test]
    [GameData]
    public void TheItemsHaveTheirLooksAndTooltips()
    {
        var k = Make(With(3));
        k.Model.HasLocalPlayer = true;
        Assert.That(k.View.Items, Has.Length.EqualTo(3));
        var members = new List<(string Name, object Value)>();
        Assert.That(k.View.Members(k.View.Items[0], members), Is.True);
        Assert.That(members, Is.Not.Empty);
        Assert.That(k.View.TipOf(k.View.Items[0]), Is.Not.Null);
    }

    /// <summary>The bonus and its items come a second and a half after the result, once, with their sparks.</summary>
    [Test]
    [GameData]
    public void TheBonusIsAddedAfterItsTime()
    {
        int id = DungeonRewardDialogTests.AnItemId();
        var keys = BonusKeys();
        var k = Make(DungeonRewardDialogTests.Result((int)Room(false).Id, true, false, 65, 0, keys, [(id, 1, 1)], keys, [(id, 1, 1), (id, 1, 1)]));
        var before = k.View.Texts;
        Assert.That((k.View.Items.Length, k.View.Sparks), Is.EqualTo((1, 0)));
        k.Totals();
        Assert.That((k.View.Items.Length, k.View.Sparks, k.View.MesoSparks, k.View.ExpSparks), Is.EqualTo((3, 1, true, true)));
        Assert.That(k.View.Texts.Meso, Is.Not.EqualTo(before.Meso));
        Assert.That(k.View.Texts.Exp, Is.Not.EqualTo(before.Exp));
        k.Now += 60_000; k.C.Tick();
        Assert.That(k.View.Sparks, Is.EqualTo(1));
    }

    /// <summary>Drawn anew (another screen, the option of the original windows) the window goes on where it was: a bonus that was added
    /// stays added and shines no second time, one that waits comes once at its time, and the character keeps its turn and pose.</summary>
    [Test]
    [GameData]
    public void DrawnAnewItKeepsItsBonusAndItsCharacter()
    {
        int id = DungeonRewardDialogTests.AnItemId();
        var keys = BonusKeys();
        var packet = DungeonRewardDialogTests.Result((int)Room(false).Id, true, false, 65, 0, keys, [(id, 1, 1)], keys, [(id, 1, 1), (id, 1, 1)]);
        void Anew(Case k) { k.Ui.Unload(); k.Draw(Phones[1]); }

        var k = Make(packet, setup: static c => c.HasLocalPlayer = static () => true);
        var figure = k.C.Avatar;
        Assert.That(figure, Is.Not.Null);
        k.C.AvatarReady();
        k.Totals();
        var texts = k.View.Texts;
        Anew(k);
        Assert.That((k.View.Items.Length, k.View.Sparks), Is.EqualTo((3, 0)));
        Assert.That(k.View.Texts, Is.EqualTo(texts));
        k.Totals();
        Assert.That((k.View.Items.Length, k.View.Sparks), Is.EqualTo((3, 0)), "no second bonus");
        Assert.That((k.C.Avatar, k.C.AvatarLoaded, k.View.Avatar), Is.EqualTo((figure, true, true)));

        // between the bonus' start and its totals
        k = Make(packet);
        k.Now += DungeonRewardDialogController.BonusDelayMs; k.C.Tick();
        Anew(k);
        Assert.That(k.View.Items, Has.Length.EqualTo(1));
        k.Now += DungeonRewardDialogController.TotalsDelayMs; k.C.Tick();
        Assert.That((k.View.Items.Length, k.View.Sparks), Is.EqualTo((3, 1)));
    }

    /// <summary>One value for every key of a reward that is a meso or an experience.</summary>
    static (byte, int)[] BonusKeys()
    {
        var keys = new List<(byte, int)>();
        for (byte key = 0; key < 32; key++)
        {
            (byte, int)[] one = [(key, 1000)];
            var info = DungeonRewardDialogTests.Mode(2, w => DungeonRewardDialogTests.Info(w, one, noItems)).Main;
            if (info.GetMeso() > 0 || info.GetExp() > 0) keys.Add((key, 1000));
        }
        Assert.That(keys, Is.Not.Empty);
        return keys.ToArray();
    }

    [Test]
    [GameData]
    public void ARankedRunShowsItsMissionsAndGauge()
    {
        var stage = DungeonRewardRankTests.StageWith(5, 7);
        var k = Make(Of(leaves: false), setup: c => c.GetStage = () => stage);
        Assert.That(k.View.Rank, Is.Not.Null);
        Assert.That(k.View.Rank.Total, Is.EqualTo("12/50"));
        Assert.That(k.View.Rank.Missions.Select(static m => m.Score), Is.EqualTo(new[] { "5/30", "7/20" }));
        Assert.That(k.View.Rank.Gauge, Is.EqualTo((int)(DungeonRewardDialogController.GaugeWidth * 12f / 50)));
        Assert.That(k.Board.Layout.AvatarX, Is.EqualTo(DungeonResultLayout.AvatarRanked));
        Assert.That(Make(Of(leaves: false)).View.Rank, Is.Null, "no stage, no rank");
    }

    [Test]
    [GameData]
    public void AMinigamesPagesHaveTheirOwnParts([Values(1, 5)] int stages)
    {
        var k = Make(DungeonRewardDialogTests.Mode(1, w => { w.WriteInt(1); w.WriteInt(stages); DungeonRewardDialogTests.Info(w, none, noItems); }));
        Assert.That(k.View.Page, Is.EqualTo(stages == 1 ? ResultPage.Minigame : ResultPage.Round));
        Assert.That(k.View.Bonus, Is.False);
        Assert.That(k.Board.PlaceOf(new((int)ResultSpot.Mark, 0)), Is.Null);
        if (stages > 1) Assert.That((k.View.Round, k.View.Stages), Is.EqualTo((1, stages)));
    }

    // ---- its places

    [Test]
    [GameData]
    public void ThePcsPartsStandWhereTheMoviesDo()
    {
        var k = Make(With(16, party: true));
        var l = k.Board.Layout;
        Assert.That((l.PerRow, l.Cell, l.StepX, l.StepY), Is.EqualTo((7, 60.0, 68.0, 68.0)));
        Assert.That((k.Of(ResultSpot.Close).X, k.Of(ResultSpot.Close).Y), Is.EqualTo((822.0, 887.0)));
        Assert.That(k.Of(ResultSpot.Leave).X, Is.EqualTo(998.95).Within(1e-6));
        Assert.That((k.Board.Items.Count, k.Board.Items.End), Is.EqualTo((3, 2)), "two of three rows show");
        k.Board.Wheel(l.ListX + 5, l.ListY + 5, -1);
        k.Run(0.5);
        Assert.That(k.Board.PlaceOf(new((int)ResultSpot.Item, 15)), Is.Not.Null, "the last row is reached");
    }

    [TestCase(1920, 1080)]
    [TestCase(1837, 1034)]
    [TestCase(3842, 2162)]
    [GameData]
    public void TheWindowStandsInTheMiddleOfTheStage(int width, int height)
    {
        var k = Make(Of(leaves: false));
        k.Ui.Unload();
        k.Draw(width: width, height: height);
        double At(string axis) => Convert.ToDouble(k.Ui.Get(k.Ui.Entity, axis));
        Assert.That((At("x"), At("y")), Is.EqualTo(((width - 1920) / 2.0, (height - 1080) / 2.0)));
        Assert.That(k.View.Stage, Is.EqualTo(((double)width, (double)height)));
    }

    /// <summary>The movie is centred by a width with hidden parts in it, so a PC's title is a little left of the middle; a phone's is not.</summary>
    [Test]
    [GameData]
    public void APhonesTitleStandsInTheMiddleOfTheScreen([ValueSource(nameof(Phones))] PhoneScreen screen)
    {
        double width = screen.Width * DungeonResultLayout.Height / screen.Height;
        var k = Make(Of(leaves: false));
        k.Ui.Unload();
        k.Draw(screen, width, DungeonResultLayout.Height);
        Assert.That(Convert.ToDouble(k.Ui.Get(k.Ui.Entity, "x")) + DungeonResultLayout.Middle, Is.EqualTo(width / 2).Within(1e-6));
    }

    /// <summary>On a phone every part is as large as a finger needs, lies on the screen and over no other.</summary>
    [Test]
    [GameData]
    public void APhonesPartsAreLargeEnoughAndApart([ValueSource(nameof(Phones))] PhoneScreen screen, [Values] bool party, [Values] bool ranked)
    {
        var stage = ranked ? DungeonRewardRankTests.StageWith(5, 7) : null;
        var k = Make(With(30, party: party), screen, c => c.GetStage = () => stage);
        double tap = Least(screen).Tap;
        var parts = new List<PlaceBox> { k.Of(ResultSpot.Close), k.Of(ResultSpot.Mark) };
        if (party) parts.Add(k.Of(ResultSpot.Leave));
        var last = party ? parts[^1] : parts[0];
        Assert.That((parts[0].X + last.Right) / 2, Is.EqualTo(DungeonResultLayout.Middle).Within(1e-6), "the buttons stand under the title");
        for (int i = 0; i < k.Board.Layout.PerRow * DungeonResultLayout.ShownRows; i++) parts.Add(k.Of(ResultSpot.Item, i));
        foreach (var p in parts)
        {
            Assert.That(Math.Min(p.Width, p.Height), Is.GreaterThanOrEqualTo(tap - 1e-6), p.ToString());
            Assert.That(p.X >= 0 && p.Y >= 0 && p.Right <= DungeonResultLayout.Width && p.Bottom <= DungeonResultLayout.Height, Is.True, "on the screen: " + p);
            foreach (var o in parts)
                Assert.That(o != p && p.Over(o), Is.False, p + " lies over " + o);
        }
        var l = k.Board.Layout;
        var close = k.Of(ResultSpot.Close);
        double above = close.Y + close.Height * DungeonResultLayout.FaceTop - l.LineY, below = l.BandEnd - close.Y - close.Height * DungeonResultLayout.FaceEnd;
        Assert.That(above, Is.EqualTo(below).Within(1e-6).And.GreaterThan(8), "the button stands in the middle of the dark band");
        Assert.That(l.ListY + l.StepY + l.Cell, Is.LessThan(l.LineY - 8), "the last row stands clear of the line");
        Assert.That(l.BandEnd, Is.LessThanOrEqualTo(DungeonResultLayout.Height), "the band ends on the screen");
    }

    /// <summary>A raid's six objectives fit a phone with three of them in two lines, and stand above the line under the columns; few keep the
    /// movie's rows, and too many are refused, so that they are made smaller.</summary>
    [Test]
    public void APhonesLongObjectivesTakeMoreLines([ValueSource(nameof(Phones))] PhoneScreen screen, [Values] bool party)
    {
        var (text, tap) = Least(screen);
        var l = new DungeonResultLayout(true, party, text, tap);
        double line = text * 1.3, first = DungeonResultLayout.Top + DungeonRewardDialogController.LabelTop;
        Assert.That(l.ObjectiveGap(2 * line, 2, line), Is.EqualTo(Math.Max(DungeonResultLayout.ObjectiveLeastGap, DungeonRewardDialogController.LabelStep - line)).Within(1e-6));
        double? raid = l.ObjectiveGap(9 * line, 6, line);
        Assert.That(raid, Is.GreaterThanOrEqualTo(DungeonResultLayout.ObjectiveLeastGap));
        Assert.That(first + 9 * line + 6 * raid.Value, Is.LessThan(l.LineY - 8), "above the line under the columns");
        Assert.That(l.ObjectiveGap(20 * line, 8, line), Is.Null);
    }

    /// <summary>At a large UI scale the buttons and the columns still lie on the screen; the usual sizes stay the client's.</summary>
    [Test]
    [GameData]
    public void AllOfItLiesOnAPcsScreen([Values(100, 120, 150, 200)] int percent, [Values(1280, 1920, 3840)] int width)
    {
        int height = width * 9 / 16;
        var k = Make(With(3, party: true));
        float asked = GameOption.Interface.ScaledViewportFactor(width, height, 1f, percent), its = 1 / asked, scale = k.C.StageScale(width, height, its);
        if (percent == 100) Assert.That(scale, Is.EqualTo(its), "the client's own size");
        foreach (var l in new[] { k.Board.Layout, new DungeonResultLayout(true, true) })
        {
            double X(double x) => width / 2.0 + (x - DungeonResultLayout.Width / 2) * scale;
            Assert.That(height / 2.0 + (l.Close.Y + l.Close.Height - DungeonResultLayout.Height / 2) * scale, Is.LessThanOrEqualTo(height), "the buttons");
            Assert.That(X(l.AvatarX), Is.GreaterThanOrEqualTo(0), "the character");
            Assert.That(X(Math.Max(l.Leave.X + l.Leave.Width, DungeonResultLayout.RankEnd)), Is.LessThanOrEqualTo(width), "the objectives");
        }
    }

    /// <summary>A window at rest changes nothing and takes no memory.</summary>
    [Test]
    [GameData]
    public void AStandingWindowChangesNothing()
    {
        var k = Make(With(3));
        k.Totals();
        k.Run(3);
        int changes = 0;
        k.View.Changed += () => changes++;
        for (int i = 0; i < 100; i++) { k.Host.Advance(0.016); k.C.Tick(); }
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 1000; i++) { k.Host.Advance(0.016); k.C.Tick(); } }), Is.Zero);
        Assert.That(changes, Is.Zero);
    }
}
