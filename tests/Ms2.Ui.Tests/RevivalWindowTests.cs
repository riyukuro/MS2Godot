using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The engine's revival dialog and countdown, with a mouse, a pad and on a phone, beside the movies' and over the same controllers.</summary>
[DataFixture]
public class RevivalWindowTests
{
    public enum Form { Movie, Window, Phone }

    const string Free = "Revival:00", Paid = "Revival:0200", WithCoupon = "Revival:0201", Merat = "Revival:0100";

    static readonly PerDataSet<(PackSet Packs, MovieSource Movies, GameTables Tables)> data = new();

    static UiHost HostOf(Player p, UiController c)
    {
        (p.StageW, p.StageH) = (1280, 720);
        var host = new UiHost(p, c, new UiModel(data.Value.Tables));
        Assert.That(host.Load(), Is.True);
        return host;
    }

    static Player MovieOf(UiController c)
    {
        var (_, p) = data.Value.Movies.Open(c.Movie, r => r.Budget = 20_000_000);
        return p;
    }

    [SetUp]
    public void Load()
    {
        if (data.Value.Packs != null) return;
        var packs = TestData.Packs(DataSets.Dir());
        data.Value = (packs, TestData.Movies(packs), GameTables.Shared(packs, "en"));
    }

    sealed class Bench
    {
        public readonly RevivalDialogController C;
        public readonly List<string> Sent = new();
        public readonly List<MessageBoxData> Boxes = new(), Closed = new();
        public readonly UiHost Host;
        public readonly NativeWindowHost Stage;
        public RevivalWindow Pc => ((RevivalWindowHost)Stage).Window;
        public PhoneRevivalWindow Ph => ((PhoneRevivalHost)Stage).Window;
        public uint Now = 60000;
        public long Meso = 1_000_000;
        public int Left;
        double clock = 100;

        public Bench(Form form, bool coupon = true, bool paid = true, bool away = false, PhoneScreen? screen = null, int left = 3)
        {
            Left = left;
            C = new RevivalDialogController { CommonById = id => $"#{id:x} {{0}} {{1}}", CommonByKey = k => k + "|{0}", Now = () => Now };
            var e = C.Env;
            e.HasPlayer = e.IsDead = () => true;
            e.Level = () => 50;
            e.Meso = () => Meso;
            e.FieldId = () => 2000001;
            e.Field = () => new RevivalField(away ? 2000002 : 2000001, 1, false, false);
            e.PaidRevivalWired = () => paid;
            e.MesoRevivalRemaining = () => Left;
            e.HasCoupon = () => coupon;
            e.CanPayMerat = _ => true;
            e.Send = p => Sent.Add($"{p.Op}:{Convert.ToHexString(RevivalDialogTests.Bytes(p))}");
            e.ShowBox = Boxes.Add;
            e.CloseBox = Closed.Add;
            e.Notice = _ => { };
            e.NoticeById = _ => { };
            Player p;
            if (form == Form.Movie) p = MovieOf(C);
            else
            {
                Stage = form == Form.Window ? new RevivalWindowHost(C)
                    : new PhoneRevivalHost(C, new PhoneRevivalWindow(new PhoneKit(new PhoneMetrics(screen ?? PhonePartsTests.Phone, PhoneRevivalWindow.LayoutWidth), new PhonePartsTests.Letters())) { Clock = () => clock });
                p = Stage.Player;
                p.Translate = k => k.TrimStart('$');
            }
            Host = HostOf(p, C);
            Wait();
            if (form == Form.Phone) PlaceCard();
        }

        public void Wait() { for (int i = 0; i < 40; i++) { Host.Player.Tick(); Stage?.Advance(0.05); } }
        public void Later(uint ms) { Now += ms; clock += ms / 1000.0; C.Update(Now); }
        public string[] Take() { var s = Sent.ToArray(); Sent.Clear(); return s; }

        public static (double X, double Y) Middle((double X, double Y, double Width, double Height) b) => (b.X + b.Width / 2, b.Y + b.Height / 2);
        public void Click((double X, double Y, double Width, double Height) box)
        {
            var (x, y) = Middle(box);
            Pc.MouseDown(x, y);
            Pc.MouseUp(x, y, false);
        }

        public PhoneRect Room => new(Ph.M.SafeLeft, Ph.M.SafeTop, Ph.M.SafeRight - Ph.M.SafeLeft, Ph.M.SafeBottom - Ph.M.SafeTop);
        public void PlaceCard(int needed = 0, params PhoneRect[] taken) { Ph.Place(Room, taken, needed); Ph.Settle(); }
        public PhonePart Part(string name)
        {
            Ph.Settle();
            return Ph.Card.Find(name);
        }
        public void Tap(string name, double later = 0.05)
        {
            var b = Part(name).Box;
            Ph.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            Ph.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
            clock += later;
            Ph.Settle();
        }
        /// <summary>A press of the first or second way back.</summary>
        public void Press(int button)
        {
            if (Stage is PhoneRevivalHost) Tap(button == 1 ? "free" : "paid"); else Click(Pc.ButtonBox(button));
        }
        public void PressCoupon() { if (Stage is PhoneRevivalHost) Tap("coupon", 0.5); else Click(Pc.CouponBox); }
    }

    static (double X, double Y) At(UiHost h) => h.Entity is AsDisplayObject e ? (e.Matrix.Tx, e.Matrix.Ty) : default;

    /// <summary>Another player revives this one while a question is open: the dialog closes and takes its question with it. The leave
    /// question counts down and would take a living player out of the dungeon.</summary>
    [Test, GameData]
    public void TheDialogTakesItsQuestionWithIt([Values] Form form, [Values("return", "leave", "merat", "too few mesos")] string question)
    {
        var b = new Bench(form, coupon: false, away: question == "return", left: question == "too few mesos" ? 2 : 0) { Meso = 0 };
        if (question == "leave")
        {
            b.C.Env.Room = () => new RevivalRoom(false, false, 3);
            b.C.Env.RoomRevivalsUsed = () => 3;
            b.C.Refresh();
        }
        b.C.OnRevival(question is "return" or "leave" ? 1 : 2);
        Assert.That((b.Boxes.Count, b.Closed.Count), Is.EqualTo((1, 0)));
        b.C.Close();
        Assert.That(b.Closed, Is.EqualTo(b.Boxes));
        Assert.That(b.Sent, Is.Empty);
    }

    [Test, GameData]
    public void ItStandsWhereTheMoviesStands([Values] bool paid)
    {
        Bench movie = new(Form.Movie, paid: paid), own = new(Form.Window, paid: paid);
        var (mx, my) = At(movie.Host);
        var (x, y) = At(own.Host);
        Assert.That((x, y), Is.EqualTo((mx, Math.Max(0, my))).Within(0.51), "the dialog's place, and its top is kept on a low screen");
        foreach (var (name, left, top) in new[] { ("m_bg", RevivalWindow.GroundX, RevivalWindow.GroundX), ("m_tomb", RevivalWindow.TombX, RevivalWindow.TombY) })
        {
            var child = (AsDisplayObject)movie.Host.Child(name);
            Assert.That((left, top), Is.EqualTo((child.Matrix.Tx, child.Matrix.Ty)).Within(0.06), name);
        }
        if (!paid) return;
        var box = (AsDisplayObject)movie.Host.Child("m_coupon");
        Assert.That((own.Pc.CouponBox.X, own.Pc.CouponBox.Y), Is.EqualTo((box.Matrix.Tx, box.Matrix.Ty)).Within(0.06), "the coupon's line");
    }

    [Test, GameData]
    public void EachButtonAsksWhatTheMoviesAsks([Values] bool coupon, [Values(1, 2)] int button)
    {
        Bench movie = new(Form.Movie, coupon), own = new(Form.Window, coupon), phone = new(Form.Phone, coupon);
        var (x, y) = Bench.Middle(own.Pc.ButtonBox(button));
        var at = ((AsDisplayObject)movie.Host.Entity).LocalToGlobal(x, y);
        movie.Host.Player.Click(at.Item1, at.Item2);
        own.Press(button);
        phone.Press(button);
        string[] want = [button == 1 ? Free : coupon ? WithCoupon : Paid];
        Assert.That(movie.Take(), Is.EqualTo(want), string.Join(" ", movie.Host.Calls));
        Assert.That(own.Take(), Is.EqualTo(want));
        Assert.That(phone.Take(), Is.EqualTo(want));
    }

    [Test, GameData]
    public void OnePressIsOneRequestAndTheButtonsWait([Values] bool phone, [Values(1, 2)] int button)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window, coupon: false);
        for (int i = 0; i < 3; i++) b.Press(button);
        b.Press(3 - button);
        Assert.That(b.Take(), Has.Length.EqualTo(1));
        Assert.That((b.C.Native as RevivalState)?.Takes(button), Is.False, "it waits");
        b.Later(RevivalDialogController.PaidWaitMs - 1);
        b.Press(2);
        Assert.That(b.Take(), Is.Empty, "the paid one waits longer");
        b.Later(1);
        Assert.That((b.C.Native as RevivalState)?.Takes(button), Is.True, "no answer came");
        b.Later(1000);   // a finger's second tap at one place at once is no press
        b.Press(button);
        Assert.That(b.Take(), Has.Length.EqualTo(1), "it can be asked for again");
    }

    [Test, GameData]
    public void LeavingTheFieldIsAskedForFirst([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window, away: true);
        b.Press(1);
        Assert.That((b.Take().Length, b.Boxes.Count), Is.EqualTo((0, 1)));
    }

    /// <summary>With no meso revival left the merat asks first: only the yes sends, and once.</summary>
    [Test, GameData]
    public void TheMeratAreAskedForFirst([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window, coupon: false, left: 0);
        b.Press(2);
        Assert.That((b.C.PaidMode, b.Take().Length, b.Boxes.Count), Is.EqualTo((1, 0, 1)));
        Assert.That(b.Boxes[0].Extra, Is.EqualTo("revival_merat"));
        b.Boxes[0].InvokeCallback(1, null);
        Assert.That(b.Take(), Is.Empty, "no");
        b.Later(1000);
        b.Press(2);
        Assert.That(b.Boxes, Has.Count.EqualTo(2));
        b.Boxes[1].InvokeCallback(0, null);
        Assert.That(b.Take(), Is.EqualTo(new[] { Merat }));
        b.Press(2);
        b.Press(1);
        Assert.That((b.Take().Length, b.Boxes.Count), Is.EqualTo((0, 2)), "it waits for the answer");
    }

    [Test, GameData]
    public void TheCouponIsSpentOnlyWhileItIsTicked([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window);
        var s = (RevivalState)b.C.Native;
        Assert.That((s.CouponOn, s.CouponEnabled), Is.EqualTo((true, true)));
        b.PressCoupon();
        Assert.That(s.CouponOn, Is.False);
        b.Later(1000);
        Assert.That(s.CouponOn, Is.False, "the controller's next look at the bag keeps the player's choice");
        b.Press(2);
        Assert.That(b.Take(), Is.EqualTo(new[] { Paid }));

        var none = new Bench(phone ? Form.Phone : Form.Window, coupon: false);
        none.PressCoupon();
        Assert.That(((RevivalState)none.C.Native).CouponOn, Is.False, "there is no coupon to spend");
    }

    [Test, GameData]
    public void APressLetGoElsewhereAsksForNothing()
    {
        var b = new Bench(Form.Window);
        var (x, y) = Bench.Middle(b.Pc.ButtonBox(2));
        b.Pc.MouseDown(x, y);
        b.Pc.MouseUp(x, y - RevivalWindow.Pitch, false);
        b.Pc.MouseDown(x, y);
        b.Pc.MouseGone();
        b.Pc.MouseUp(x, y, false);
        Assert.That(b.Take(), Is.Empty);
    }

    /// <summary>What is off or waits takes no press, looks it, and forgets one that began before.</summary>
    [Test, GameData]
    public void AButtonThatWaitsTakesNoPress([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window);
        var s = (RevivalState)b.C.Native;
        var asked = new List<string>();
        s.ReviveAsked = i => asked.Add("way " + i);
        s.CouponAsked = on => asked.Add("coupon " + on);
        var parts = new[] { "free", "paid", "coupon" };
        (double X, double Y) Place(string part)
        {
            if (!phone) return Bench.Middle(part == "coupon" ? b.Pc.CouponBox : b.Pc.ButtonBox(part == "free" ? 1 : 2));
            var box = b.Part(part).Box;
            return (box.X + box.W / 2.0, box.Y + box.H / 2.0);
        }
        void Down((double X, double Y) at) { if (phone) b.Ph.MouseDown(at.X, at.Y); else b.Pc.MouseDown(at.X, at.Y); }
        void Up((double X, double Y) at) { if (phone) b.Ph.MouseUp(at.X, at.Y, false); else b.Pc.MouseUp(at.X, at.Y, false); }
        void Off(bool off) { s.SetWaiting(off, off); s.SetCoupon(s.CouponOn, !off); }
        foreach (var part in parts)
        {
            var at = Place(part);
            Down(at);
            Off(true);
            Up(at);
            b.Later(1000);
            Off(true);
            Down(at);
            if (phone) Assert.That(b.Part(part).Look, Is.EqualTo(PhoneLook.Off), part);
            else Assert.That(b.Pc.Pressed, Is.EqualTo(RevivalSpot.None), part);
            Up(at);
            b.Later(1000);
            Off(false);
            Assert.That(asked, Is.Empty, part);
            Down(at);
            Up(at);
            Assert.That(asked, Has.Count.EqualTo(1), part);
            asked.Clear();
            b.Later(1000);
        }
    }

    [Test, GameData]
    public void TheGroundMovesItAndTheButtonsDoNot()
    {
        var b = new Bench(Form.Window);
        var moves = new List<string>();
        b.Pc.WindowDrag = () => moves.Add("take");
        b.Pc.WindowDrop = () => moves.Add("drop");
        b.Press(1);
        b.PressCoupon();
        Assert.That(moves, Is.Empty);
        b.Pc.MouseDown(40, 40);
        b.Pc.MouseUp(40, 40, false);
        b.Pc.MouseDown(40, 40);
        b.Pc.MouseGone();
        b.Pc.MouseGone();
        Assert.That(moves, Is.EqualTo(new[] { "take", "drop", "take", "drop" }));
    }

    [Test, GameData]
    public void ALongerMessageMakesRoomAndTheButtonsStayOnTheScreen()
    {
        var b = new Bench(Form.Window);
        double whole = b.Pc.WholeHeight, coupon = b.Pc.CouponBox.Y, button = b.Pc.ButtonBox(2).Y;
        b.Pc.TextHeight = _ => 100.2;
        double grown = 101 + RevivalWindow.MessageRim - RevivalWindow.LeastMessage;
        Assert.That((b.Pc.WholeHeight - whole, b.Pc.CouponBox.Y - coupon, b.Pc.ButtonBox(2).Y - button, b.Pc.Height), Is.EqualTo((grown, grown, grown, RevivalWindow.GroundHeight + grown)).Within(0.001));
        b.Pc.TextHeight = _ => 560;
        b.Pc.Place(1280, 720);
        Assert.That(b.Pc.OnStage(200), Is.Zero, "higher than the screen: its top is kept");
        b.Pc.TextHeight = _ => 400;
        Assert.That(b.Pc.OnStage(300) + b.Pc.WholeHeight, Is.EqualTo(720).Within(0.001));
        b.Pc.TextHeight = _ => 100.2;
        b.Host.Set(b.Host.Entity, "y", 720 - b.Pc.WholeHeight);         // the player dragged it to the lower edge
        b.Pc.TextHeight = _ => 200;
        Assert.That(At(b.Host).Y + b.Pc.WholeHeight, Is.EqualTo(720).Within(0.06), "it goes up as it grows");
    }

    [Test, GameData]
    public void OnlyWhatChangedIsDrawnAgain()
    {
        var b = new Bench(Form.Window);
        b.Pc.TakeDirty();
        for (int i = 0; i < 5; i++) b.Later(1000);
        Assert.That(b.Pc.TakeDirty(), Is.EqualTo(RevivalState.Dirty.None), "the controller says the same again");
        b.Left = 2;
        b.Later(1000);
        Assert.That(b.Pc.TakeDirty(), Is.EqualTo(RevivalState.Dirty.Paid));
        b.C.Native.SetCoupon(b.Pc.CouponOn, b.Pc.CouponEnabled);
        Assert.That(b.Pc.TakeDirty(), Is.EqualTo(RevivalState.Dirty.None));
        b.PressCoupon();
        Assert.That(b.Pc.TakeDirty() & (RevivalState.Dirty.Free | RevivalState.Dirty.Message | RevivalState.Dirty.Panel), Is.EqualTo(RevivalState.Dirty.None));
    }

    static PressGestures.Side Side(Bench b)
    {
        double now = 60000;
        var p = b.Host.Player;
        p.Clock = () => now;
        void Wait(int ticks) { for (int i = 0; i < ticks; i++) { now += 1000.0 / 60; p.Tick(); } }
        Wait(60);
        return new(p, (AsDisplayObject)b.Host.Entity, () => Wait(2), b.Host, Wait);
    }

    [Test, GameData]
    public void AFingerFindsInItWhatItFindsInTheMovies([Values] bool paid)
    {
        Bench movie = new(Form.Movie, paid: paid), own = new(Form.Window, paid: paid);
        var places = PressGestures.Places(own.Pc.HitTest, 0, 0, RevivalWindow.Width, own.Pc.WholeHeight)
            .Where(p => p.Hit is RevivalSpot.Free or RevivalSpot.Paid or RevivalSpot.Coupon).Select(p => (p.Hit.ToString(), p.X, p.Y)).ToList();
        FingerLooks.Compare(Side(movie), movie.C.Movie, Side(own), own.Stage, places);
    }

    [Test, GameData]
    public void ThePadAsksBeforeItRevivesAndAsksOnce([Values(1, 2)] int button)
    {
        var b = new Bench(Form.Window, coupon: false);
        var f = PadWalk.On(b.Stage);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That((b.Take().Length, b.Boxes.Count), Is.EqualTo((0, 0)));
        var spot = button == 1 ? RevivalSpot.Free : RevivalSpot.Paid;
        f.StandOn((int)spot, 0);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        PadWalk.Rest(f);
        Assert.That((b.Take().Length, f.Menu.Open, f.Menu.At), Is.EqualTo((0, true, 0)), "a press meant for the fight");
        f.Act(PadAct.Confirm);
        PadWalk.Rest(f);
        Assert.That(b.Take(), Is.Empty, "the question stands on no");
        f.StandOn((int)spot, 0);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        PadWalk.Rest(f);
        f.Move(0, 1);
        f.Act(PadAct.Confirm);
        f.Act(PadAct.Confirm);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        Assert.That(b.Take(), Is.EqualTo(new[] { button == 1 ? Free : Paid }));
    }

    /// <summary>The way to another field has the game's own question: the pad adds no second one.</summary>
    [Test, GameData]
    public void ThePadLeavesTheGamesOwnQuestionAlone()
    {
        var b = new Bench(Form.Window, coupon: false, away: true);
        var f = PadWalk.On(b.Stage);
        f.StandOn((int)RevivalSpot.Free, 0);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        PadWalk.Rest(f);
        Assert.That((b.Take().Length, b.Boxes.Count, f.Menu.Open), Is.EqualTo((0, 1, false)));
        b.Boxes[0].InvokeCallback(0, null);
        Assert.That(b.Take(), Is.EqualTo(new[] { Free }));
    }

    // ---- on a phone

    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 440), new(1280, 720, 267) };

    [Test, GameData]
    public void ThePhonesButtonsAreWideEnoughAndKeepApart([ValueSource(nameof(Screens))] PhoneScreen screen, [Values] bool paid)
    {
        var b = new Bench(Form.Phone, paid: paid, screen: screen);
        var boxes = b.Ph.Card.Parts.Where(p => p.Tap != null).Select(p => p.Box).ToList();
        Assert.That(boxes, Has.Count.EqualTo(paid ? 3 : 1));
        foreach (var box in boxes) Assert.That(b.Ph.Card.Box.Has(box) && b.Room.Has(box), $"{box} in {b.Ph.Card.Box}");
        Assert.That(boxes.Min(x => Math.Min(x.W, x.H)), Is.GreaterThanOrEqualTo(Math.Floor(7 / 25.4 * screen.Dpi)));
        for (int i = 0; i < boxes.Count; i++) for (int j = 0; j < i; j++) Assert.That(boxes[i].Meets(boxes[j]), Is.False);
        foreach (var name in new[] { "free", "paid" })
            if (b.Part(name) is { } part)
                foreach (var i in part.Icons) Assert.That(part.Box.Has(i.Box), $"{name}'s sign");
    }

    [Test, GameData]
    public void ThePhonesCardKeepsBesideWhatStandsThere()
    {
        var b = new Bench(Form.Phone);
        var free = b.Ph.Card.Box;
        Assert.That(free.Empty, Is.False);
        var left = new PhoneRect(b.Room.X, b.Room.Y, b.Room.W / 3, b.Room.H);
        b.PlaceCard(1, left);
        Assert.That((b.Ph.Card.Box.Empty, b.Ph.Card.Box.Meets(left)), Is.EqualTo((false, false)));
        // no room beside both: what may be covered is covered, the first is not
        var rest = new PhoneRect(left.Right, b.Room.Y, b.Room.W - left.W, b.Room.H);
        b.PlaceCard(1, left, rest);
        Assert.That((b.Ph.Card.Box.Empty, b.Ph.Card.Box.Meets(left)), Is.EqualTo((false, false)));
        // no room at all: the ways back are shown all the same
        b.PlaceCard(1, b.Room);
        Assert.That(b.Room.Has(b.Ph.Card.Box) && !b.Ph.Card.Box.Empty);
        Assert.That(b.Part("free").Tap, Is.Not.Null);
    }

    [Test, GameData]
    public void APriceThatChangesUnderTheFingerIsNotPaid()
    {
        var b = new Bench(Form.Phone, coupon: false);
        var box = b.Part("paid").Box;
        var (x, y) = (box.X + box.W / 2.0, box.Y + box.H / 2.0);
        b.Ph.MouseDown(x, y);
        b.C.Native.SetLabel(2, "another price");
        b.Ph.Settle();
        b.Ph.MouseUp(x, y, false);
        Assert.That(b.Take(), Is.Empty);
    }

    [Test, GameData]
    public void APriceStaysBesideItsSign()
    {
        var kit = new PhoneKit(new PhoneMetrics(PhonePartsTests.Phone, PhoneRevivalWindow.LayoutWidth), new PhonePartsTests.Letters());
        // letters of 24: "Revive 60,000 " and no room for the sign
        PhoneRun[] runs = [new("Revive 60,000 ", 1), new(null, 1, "coin"), new(" (3 left)", 1)];
        string[] Lines(bool hold, double width) => kit.Wrap(runs, 40, width, hold).Select(l => string.Concat(l.Select(r => r.Icon != null ? "$" : r.Text)).Trim()).ToArray();
        Assert.That(Lines(false, 345)[0], Is.EqualTo("Revive 60,000"));
        Assert.That(Lines(true, 345), Is.EqualTo(new[] { "Revive", "60,000 $ (3", "left)" }));
        Assert.That(Lines(true, 160)[1], Is.EqualTo("60,000"), "no line holds both");
        Assert.That(Lines(true, 1000), Is.EqualTo(new[] { "Revive 60,000 $ (3 left)" }));
        // a text without spaces: the number goes along, or the letter before the sign
        runs = [new("\u305d\u306e\u5834\u3067\u5fa9\u6d3b20 ", 1), new(null, 1, "coin")];
        Assert.That(Lines(false, 200), Is.EqualTo(new[] { "\u305d\u306e\u5834\u3067\u5fa9\u6d3b20", "$" }));
        Assert.That(Lines(true, 200), Is.EqualTo(new[] { "\u305d\u306e\u5834\u3067\u5fa9\u6d3b", "20 $" }));
        runs = [new("\u305d\u306e\u5834\u3067\u5fa9\u6d3b", 1), new(null, 1, "coin")];
        Assert.That(Lines(true, 160), Is.EqualTo(new[] { "\u305d\u306e\u5834\u3067\u5fa9", "\u6d3b$" }));
    }

    /// <summary>The words of a way back stand in the middle of its button on every screen, one line or two.</summary>
    [Test, GameData]
    public void TheWordsOfAWayBackStandInTheMiddle()
    {
        var off = new List<string>();
        var counts = new HashSet<int>();
        foreach (int dpi in Enumerable.Range(0, 24).Select(i => 240 + 9 * i))
        {
            var b = new Bench(Form.Phone, coupon: false, screen: new PhoneScreen(2560, 1600, dpi));
            foreach (string label in new[] { "Revive", "Revive in a safe place", "Revive in a place that is safe for you" })
            {
                b.C.Native.SetLabel(1, label);
                var part = b.Part("free");
                counts.Add(part.Texts.Count);
                double at = part.Texts.Average(t => t.Y) - part.Box.Y - part.Box.H / 2.0;
                if (Math.Abs(at) > 0.5) off.Add($"{dpi} dpi, {part.Texts.Count} lines: {at:+0.0;-0.0}");
            }
        }
        Assert.That(counts, Is.SupersetOf(new[] { 1, 2 }));
        Assert.That(off, Is.Empty);
    }

    /// <summary>However long the words before it are, a price's sign on a way back never begins a line of its own.</summary>
    [Test, GameData]
    public void TheSignOfAPriceStaysOnItsLine()
    {
        var b = new Bench(Form.Phone, coupon: false);
        for (int n = 1; n < 40; n++)
        {
            b.C.Native.SetLabel(2, new string('w', n) + " 60,000 <img src=\"coin\"> (3)");
            var part = b.Part("paid");
            Assert.That(part.Icons, Has.Count.EqualTo(1), n.ToString());
            var sign = part.Icons[0].Box;
            Assert.That(part.Texts.Any(t => t.Text.TrimEnd().EndsWith("60,000") && t.X < sign.X && Math.Abs(t.Y - (sign.Y + sign.H / 2.0)) < sign.H), $"{n}: {string.Join(" / ", part.Texts.Select(t => $"{t.Text} {t.X},{t.Y}"))}, the sign {sign}");
        }
    }

    // ---- the countdown

    static (AutoReviveCountDownController C, UiHost H) Countdown(bool own)
    {
        var c = new AutoReviveCountDownController();
        c.Arm(1000, 12_000);
        var p = own ? new AutoReviveHost(c).Player : MovieOf(c);
        if (own) p.Translate = k => k.TrimStart('$');
        var h = HostOf(p, c);
        p.Tick();
        return (c, h);
    }

    [Test, GameData]
    public void TheCountdownStandsWhereTheMoviesStandsAndLeavesTheMouseToTheGame()
    {
        var movie = Countdown(false);
        var own = Countdown(true);
        Assert.That(At(own.H), Is.EqualTo(At(movie.H)).Within(0.51));
        var e = (AsMovieClip)own.H.Entity;
        Assert.That((e.mouseEnabled, e.mouseChildren), Is.EqualTo((false, false)));
    }

    [Test, GameData]
    public void TheNumberIsShownForTheLastNineSeconds()
    {
        var (c, _) = Countdown(true);
        var bar = ((AutoReviveHost)c.Native).Bar;
        var shown = new List<int>();
        for (uint now = 1000; now <= 13_000; now += 500)
        {
            c.Update(now);
            if (shown.Count == 0 || shown[^1] != bar.Number) shown.Add(bar.Number);
        }
        Assert.That(shown, Is.EqualTo(new[] { 0, 9, 8, 7, 6, 5, 4, 3, 2, 1 }));
        Assert.That(c.IsClosed, Is.False);
        bar.TakeDirty();
        bar.Show(1);
        c.Update(13_000);
        Assert.That(bar.Dirty, Is.False, "the same second draws nothing");
        c.Update(13_001);
        Assert.That(c.IsClosed);
    }

    /// <summary>Every second has the figure that the movie shows for it.</summary>
    [Test, GameData]
    public void TheFigureIsTheMovies()
    {
        var movie = Countdown(false);
        var own = Countdown(true);
        var bar = ((AutoReviveHost)own.C.Native).Bar;
        var seen = new List<int>();
        for (uint now = 1500; now < 13_000; now += 1000)
        {
            movie.C.Update(now);
            own.C.Update(now);
            movie.H.Player.Tick();
            object times = movie.H.Get(movie.H.Entity, "m_times");
            Assert.That(bar.Number > 0, Is.EqualTo(movie.H.Get(times, "visible")), $"{movie.C.RemainSeconds} seconds");
            if (bar.Number == 0) continue;
            foreach (string clip in new[] { "m_number", "m_numberOutline" })
                Assert.That(AutoReviveBar.FrameOf(bar.Number), Is.EqualTo(Convert.ToInt32(movie.H.Get(movie.H.Get(times, clip), "currentFrame")) - 1), $"{clip}, {movie.C.RemainSeconds} seconds");
            seen.Add(bar.Number);
        }
        Assert.That(seen, Is.EqualTo(new[] { 9, 8, 7, 6, 5, 4, 3, 2, 1 }));
    }

    [Test, GameData]
    public void ADrawingThatTakesTheOthersPlaceShowsTheSecondAtOnce()
    {
        var (c, _) = Countdown(true);
        c.Update(6_500);
        Assert.That(((AutoReviveHost)c.Native).Bar.Number, Is.EqualTo(7));
        c.Native = null;                // the original windows and back, within the same second
        HostOf(MovieOf(c), c);
        c.Update(6_600);
        var bar = new AutoReviveHost(c);
        HostOf(bar.Player, c);
        Assert.That(bar.Bar.Number, Is.EqualTo(7));
    }
}
