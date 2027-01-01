using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Tests;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The reward toasts drawn by the engine beside the movie's: the same rewards at the same frames show the same toasts at the same
/// frame of their timelines, tell the client the same, and drop, end and open the same (<see cref="NativeRewardNotify"/>).
/// </summary>
[DataFixture]
public class NativeRewardNotifyTests
{
    sealed class Rig
    {
        public readonly RewardNotifyController C;
        public UiHost H;
        public double Now = 100_000;
        public bool Reduced;
        public readonly List<string> Told = [];
        bool native;

        public Rig(bool native, bool original = true)
        {
            this.native = native;
            C = new RewardNotifyController
            {
                SubSceneId = () => 0, OriginalToasts = original, TickMs = () => (uint)Now, NowMs = () => (long)Now, Sound = Told.Add, ReduceMotion = () => Reduced,
            };
            C.OpenDialog += id => Told.Add("open " + id.ToString("x"));
            Load();
        }

        void Load()
        {
            if (native) H = new UiHost(NativeRewardNotify.NewHost(C).Player, C, HudTests.Model());
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                p.StageW = 1920; p.StageH = 1080;
                H = new UiHost(p, C, HudTests.Model());
            }
            H.Player.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
        }

        /// <summary>What the option does while toasts show and wait.</summary>
        public void Switch()
        {
            native = !native;
            C.KeepRewards();
            H.Unload();
            C.PartHost?.Release();
            Load();
        }

        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            C.Update();
            if (C.Native is { } n) n.Turn(); else H.Player.Tick();
        }

        public void Run(int frames) { for (; frames > 0; frames--) Frame(); }

        public string Shown()
        {
            if (C.Native is { } n) return n.Shown is { } t ? $"{t.Type}@{t.Frame}" : "";
            return H.Get(H.Entity, "m_notify") is AsMovieClip clip ? $"{Rt.ToString(H.Invoke(clip, "getType"))}@{clip.Frame}" : "";
        }

        public string Title()
        {
            if (C.Native is { } n) return n.Shown?.Text ?? "";
            return H.Get(H.Get(H.Get(H.Entity, "m_notify"), "title"), "textField") is AsTextField f ? f.Text.TrimEnd('\r', '\n') : "";
        }

        public void Click()
        {
            if (C.Native is { } n) { n.Press(n.At(NativeRewardNotify.Button.X + 20, NativeRewardNotify.Button.Y + 15)); return; }
            var button = (AsDisplayObject)H.Get(H.Get(H.Entity, "m_notify"), "m_levelUp");
            var (x, y) = button.LocalToGlobal(20, 15);
            H.Player.Click(x, y);
        }
    }

    static Action<Rig> Item(int id, int grade = 2) => r => r.C.ShowItem(id, grade, 0xffffff, "B", "x.png", false);
    static Action<Rig> Do(params Action<Rig>[] all) => r => { foreach (var one in all) one(r); };
    static Action<Rig> Fish(uint size = 3, int medal = 1) => r => r.C.ShowFishingSuccess(1, "Carp", "x.png", size, 1, medal);
    static Action<Rig> Raw(params (string, object)[] fields) => r => r.C.AppendReward(r.H.Obj(fields));
    static readonly Action<Rig> Up = r => r.C.ShowSkillLevelUp(), Miss = r => r.C.ShowFishingFail(1, "Carp", "x.png", 3, 1),
        BookOpen = r => r.C.NotifySkillBookDialog(true), BookShut = r => r.C.NotifySkillBookDialog(false), Done = r => r.C.RewardComplete(),
        Click = r => r.Click(), Box = r => r.C.ShowBoxOpen("Cu", "x.png"), Exp = r => r.C.ShowExp(5, 0), Stamp = r => r.C.ShowStamp("a", 0, ""),
        Learn = r => r.C.ShowLearnSkill("a", false, ""), Trophy = r => r.C.ShowAchieve("T", "x.png", 9),
        Message = Raw(("type", "skill_msg"), ("msg", "m"), ("skillType", 0), ("skillIconPath", "x.png"));

    static readonly (string Name, (int At, Action<Rig> Do)[] Steps)[] Cases =
    [
        ("three", [(0, Do(Item(1), Item(2), Item(3)))]),
        ("the same again", [(0, Item(1)), (30, Item(1))]),
        ("the same as it leaves", [(0, Item(1)), (110, Item(1))]),
        ("the same waits", [(0, Do(Item(1), Item(2), Item(2), Item(3)))]),
        ("another grade", [(0, Do(Item(1), Item(1, 4)))]),
        ("another type of the same key", [(0, Do(Item(1), Fish()))]),
        ("no key", [(0, Do(Exp, Exp))]),
        ("key 0", [(0, Do(Item(0), Item(0)))]),
        ("the same fish", [(0, Do(Fish(), Fish(9, 2)))]),
        ("the same miss", [(0, Do(Miss, Miss))]),
        ("the first again", [(0, Do(Item(1), Item(2), Item(1)))]),
        ("two levels", [(0, Do(Up, Up))]),
        ("level, item, level", [(0, Do(Up, Item(1), Up))]),
        ("item during a level", [(0, Up), (30, Item(1))]),
        ("item, level, item", [(0, Do(Item(1), Up, Item(2)))]),
        ("book open", [(0, Do(BookOpen, Up, Item(1)))]),
        ("book opens", [(0, Do(Up, Item(1))), (30, BookOpen)]),
        ("book opens, nothing waits", [(0, Up), (30, BookOpen)]),
        ("book opens, a level waits", [(0, Do(Item(1), Up, Item(2))), (30, BookOpen)]),
        ("book opens and shuts, a level waits", [(0, Do(Item(1), Up, Item(2))), (30, BookOpen), (40, BookShut)]),
        ("book opens, a level comes, book shuts", [(0, Item(1)), (30, Do(BookOpen, Up, Item(2))), (40, BookShut)]),
        ("book open at the last one's turn", [(0, Do(Item(1), Up)), (30, BookOpen), (400, Do(BookShut, Item(2)))]),
        ("book shut again", [(0, Do(BookOpen, BookShut, Up))]),
        ("pressed", [(0, Do(Up, Item(1))), (30, Click)]),
        ("pressed at once", [(0, Do(Up, Item(1))), (15, Click)]),
        ("pressed, nothing waits", [(0, Up), (300, Click)]),
        ("ended", [(0, Do(Item(1), Item(2), Item(3))), (30, Done), (31, Done)]),
        ("ended without a toast", [(5, Done), (6, Item(1))]),
        ("a box ended", [(0, Do(Box, Item(1))), (10, Done)]),
        ("two boxes", [(0, Do(Box, Box, Item(1)))]),
        ("a level ended", [(0, Do(Up, Item(1))), (10, Done)]),
        ("message", [(0, Do(Message, Item(1))), (300, Done)]),
        ("two messages", [(0, Do(Message, Message)), (300, Done), (500, Done)]),
        ("stamps", [(0, Do(Stamp, Stamp))]),
        ("skills", [(0, Do(Learn, Learn))]),
        ("trophies", [(0, Do(Trophy, Trophy))]),
        ("merat", [(0, Do(r => r.C.ShowMeratNotice(5), r => r.C.ShowMeratRedNotice(6)))]),
        ("no such type", [(0, Do(Raw(("msg", "m")), Raw(("type", "nosuch"), ("msg", "m")), Item(1)))]),
        ("a coupon by itself", [(0, Raw(("type", "cashCoupon"), ("icon", "x.png"), ("msg", "m")))]),
    ];

    static (List<string> Frames, List<string> Told) Play((int At, Action<Rig> Do)[] steps, bool native, bool original, bool reduced)
    {
        var rig = new Rig(native, original) { Reduced = reduced };
        var frames = new List<string>();
        for (int f = 0; f < 1000; f++)
        {
            foreach (var (at, run) in steps) if (at == f) run(rig);
            frames.Add(rig.Shown());
            rig.Frame();
        }
        return (frames, rig.Told);
    }

    static void SameAsTheMovie(bool original, bool reduced = false)
    {
        Assert.Multiple(() =>
        {
            foreach (var (name, steps) in Cases)
            {
                var (movie, told) = Play(steps, false, original, reduced);
                var (ours, oursTold) = Play(steps, true, original, reduced);
                Assert.That(movie, Has.Some.Not.Empty, name);
                int off = Enumerable.Range(0, movie.Count).FirstOrDefault(i => movie[i] != ours[i], -1);
                Assert.That(off, Is.EqualTo(-1), () => $"{name}: frame {off}: the movie {movie[off]}, ours {ours[off]}");
                Assert.That(oursTold, Is.EqualTo(told), name);
            }
        });
    }

    [Test, GameData] public void TheClientsToastsComeAndGoAsTheMovies() => SameAsTheMovie(original: true);
    [Test, GameData] public void QuickToastsComeAndGoAsTheMovies() => SameAsTheMovie(original: false);
    [Test, GameData] public void ToastsWithoutMotionStartWhereTheMoviesDo() => SameAsTheMovie(original: true, reduced: true);

    [Test, GameData]
    public void TheButtonIsWhereTheMoviesStands()
    {
        var rig = new Rig(native: false);
        Up(rig);
        rig.Run(30);
        var clip = (AsDisplayObject)rig.H.Get(rig.H.Entity, "m_notify");
        var button = (AsDisplayObject)rig.H.Get(clip, "m_levelUp");
        var (x, y) = rig.H.Entity is AsDisplayObject e ? e.GlobalToLocal(button.LocalToGlobal(0, 0).X, button.LocalToGlobal(0, 0).Y) : default;
        var b = NativeRewardNotify.Button;
        Assert.That((x, y, button.width, button.height), Is.EqualTo((b.X, b.Y, b.W, b.H)));
    }

    [Test, GameData]
    public void ARepeatCountsOnTheToastThatShows()
    {
        foreach (bool native in new[] { false, true })
        {
            var rig = new Rig(native, original: false);
            Item(1)(rig);
            rig.Run(20);
            Item(1)(rig);
            Assert.That(rig.Title(), Does.Contain("B x2"), $"native {native}");
            Assert.That(rig.C.Pending, Is.Zero);
        }
    }

    [Test, GameData]
    public void TheToastGoesOnWhereItWasInTheOtherForm([Values] bool native, [Values] bool original)
    {
        var rig = new Rig(native, original);
        Do(Trophy, Item(1), Item(2), Exp)(rig);
        rig.Run(40);
        Assert.That(rig.Shown(), Is.EqualTo("achieve@40"));
        rig.Switch();
        Assert.That(rig.Shown(), Is.EqualTo("achieve@40"));
        var seen = new List<string>();
        for (int f = 0; f < 600; f++)
        {
            string type = rig.Shown().Split('@')[0];
            if (type.Length > 0 && (seen.Count == 0 || seen[^1] != type + rig.Title())) seen.Add(type + rig.Title());
            if (f == 20) rig.Switch();
            rig.Frame();
        }
        Assert.That(seen.Select(s => s[..3]), Is.EqualTo(new[] { "ach", "ico", "exp" }).Or.EqualTo(new[] { "ach", "ico", "ico", "exp" }));
        Assert.That(rig.Told, Is.EqualTo(new[] { "system_Trophy_Hero" }), "its sound plays once");
        Assert.That(rig.C.Pending, Is.Zero);
    }

    /// <summary>What the toasts' own queue has dropped does not come back with the other form.</summary>
    [Test, GameData]
    public void ADroppedToastStaysAwayInTheOtherForm([Values] bool native)
    {
        List<string> Rest(Rig rig)
        {
            var seen = new List<string>();
            for (int f = 0; f < 1000; f++)
            {
                string now = rig.Shown().Split('@')[0] + " " + rig.Title();
                if (now.Length > 1 && (seen.Count == 0 || seen[^1] != now)) seen.Add(now);
                rig.Frame();
            }
            return seen;
        }
        Action<Rig> named(int id, string name) => r => r.C.ShowItem(id, 2, 0xffffff, name, "x.png", false);

        var same = new Rig(native);
        Do(named(1, "A"), named(1, "A"), named(2, "B"), named(2, "B"), Exp)(same);
        for (int i = 0; i < 400 && !same.Title().Contains('B'); i++) same.Frame();
        same.Switch();
        var left = Rest(same);
        Assert.That(left, Has.Count.EqualTo(2), string.Join("; ", left));
        Assert.That(left[0], Does.StartWith("icon").And.Contains("B"));
        Assert.That(left[1], Does.StartWith("exp"));

        // passed over with the skill book open: the level that waited is news no more
        var book = new Rig(native);
        Do(Trophy, Up)(book);
        book.Run(5);
        BookOpen(book);
        for (int i = 0; i < 400 && book.Shown().Length > 0; i++) book.Frame();
        BookShut(book);
        book.Switch();
        Assert.That(Rest(book), Is.Empty);

        var waits = new Rig(native);
        Do(Trophy, Up, Item(1))(waits);
        waits.Run(5);
        BookOpen(waits);
        waits.Switch();
        Assert.That(Rest(waits).Select(s => s.Split(' ')[0]), Is.EqualTo(new[] { "achieve", "icon" }));
    }

    [Test, GameData]
    public void AMessageAndACouponGoOnInTheOtherForm([Values] bool native)
    {
        var rig = new Rig(native);
        Message(rig);
        rig.Run(200);
        rig.Switch();
        rig.Run(300);
        Assert.That(rig.Shown(), Is.EqualTo("skill_msg@98"));
        Done(rig);
        Assert.That(rig.Shown(), Is.Empty);
        Box(rig);
        rig.Run(70);
        string was = rig.Shown();
        rig.Switch();
        Assert.That(was, Does.StartWith("cashCoupon@"));
        Assert.That(rig.Shown(), Is.EqualTo(was));
    }

    [Test, GameData]
    public void NothingIsDoneAtRest()
    {
        var rig = new Rig(native: true);
        var n = rig.C.Native;
        int marks = 0;
        n.Changed = () => marks++;
        Message(rig);
        rig.Run(200);
        n.Drawn();
        marks = 0;
        rig.Run(100);
        Assert.That(marks, Is.Zero, "a message that stands");
        Done(rig);
        n.Drawn();
        marks = 0;
        Assert.That(n.Root.visible, Is.False);
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) { rig.Now += 16; rig.C.Update(); n.Step(); } }), Is.Zero);
        Assert.That(marks, Is.Zero);
    }

    /// <summary>The button takes the mouse while a level toast shows, and lets it through before and after.</summary>
    [Test, GameData]
    public void TheButtonIsUnderTheMouseOnlyWhileItShows()
    {
        var rig = new Rig(native: true);
        var n = rig.C.Native;
        int pressed = 0;
        n.Pressed += () => pressed++;
        void ClickAt(double y)
        {
            var at = (AsDisplayObject)rig.H.Entity;
            var p = rig.H.Player;
            p.Tick();
            p.MouseMove(at.x + NativeRewardNotify.Button.X + 20, at.y + y);
            p.MouseButton(true);
            p.MouseButton(false);
        }
        double middle = NativeRewardNotify.Button.Y + 15, above = NativeRewardNotify.Button.Y - 10;
        ClickAt(middle);
        Assert.That(pressed, Is.Zero, "nothing shows");
        Item(20300327)(rig);
        rig.Run(30);
        ClickAt(middle);
        Assert.That(pressed, Is.Zero, "a toast without the button");
        Done(rig);
        rig.Run(400);
        Up(rig);
        rig.Run(30);
        Assert.That(n.HasButton, Is.True);
        ClickAt(above);
        Assert.That(pressed, Is.Zero, "above it");
        n.Reach = 65;
        ClickAt(above);
        Assert.That(pressed, Is.EqualTo(1), "a finger's reach, given while it shows");
        rig.Run(400);
        Assert.That(n.HasButton, Is.False);
        ClickAt(middle);
        Assert.That(pressed, Is.EqualTo(1), "the toast is gone");
    }

    /// <summary>The press opens the skill book, which ends the toast itself: the next one waiting is not passed over.</summary>
    [Test, GameData]
    public void ThePressEndsOneToastAlsoWhenTheBookOpensAtOnce()
    {
        var rig = new Rig(native: true);
        var n = rig.C.Native;
        n.Pressed += () => n.SkillBook(true);
        Up(rig);
        Item(20300327)(rig);
        rig.Run(30);
        Assert.That(n.HasButton, Is.True);
        rig.Click();
        Assert.That(n.Shown, Is.Not.Null, "the item's toast is the next one");
        Assert.That(n.HasButton, Is.False);
    }

    [Test, GameData]
    public void LeavingTheButtonLetsGoOfIt()
    {
        var rig = new Rig(native: true);
        var n = rig.C.Native;
        Up(rig);
        rig.Run(30);
        var p = rig.H.Player;
        var at = (AsDisplayObject)rig.H.Entity;
        void Move(double y) => p.MouseMove(at.x + NativeRewardNotify.Button.X + 20, at.y + y);
        p.Tick();
        Move(NativeRewardNotify.Button.Y + 15);
        n.Drawn();
        Move(NativeRewardNotify.Button.Y + 17);
        Assert.That((n.Hovered, n.Held, n.Dirty), Is.EqualTo((true, false, false)), "nothing new within it");
        p.MouseButton(true);
        Assert.That(n.Held, Is.True);
        Move(-300);
        Assert.That((n.Hovered, n.Held), Is.EqualTo((false, false)));
        p.MouseButton(false);
    }

    /// <summary>A toast after a long pause begins at its beginning.</summary>
    [Test, GameData]
    public void NothingOfAPauseIsCaughtUp()
    {
        var rig = new Rig(native: true);
        var n = rig.C.Native;
        n.Step();
        for (int i = 0; i < 50; i++) { rig.Now += 100; n.Step(); }
        Item(20300327)(rig);
        rig.C.Update();
        int first = n.Shown.Frame;
        rig.Now += 17;
        n.Step();
        Assert.That(n.Shown.Frame - first, Is.EqualTo(1));
    }

    /// <summary>While its pictures are read nothing of a toast is seen, so none of its frames goes by; nor do they run after it then.</summary>
    [Test, GameData]
    public void AToastWaitsForItsPictures()
    {
        var rig = new Rig(native: true);
        var n = rig.C.Native;
        n.Step();
        Item(20300327)(rig);
        rig.C.Update();
        int first = n.Shown.Frame;
        ((NativeHudPart)n).PicturesComing = true;
        for (int i = 0; i < 30; i++) { rig.Now += 17; n.Step(); }
        Assert.That(n.Shown.Frame, Is.EqualTo(first));
        ((NativeHudPart)n).PicturesComing = false;
        rig.Now += 17;
        n.Step();
        Assert.That(n.Shown.Frame - first, Is.EqualTo(1));
    }

    [Test, GameData]
    public void TheSameTitleAgainIsNotDrawnAgain()
    {
        var rig = new Rig(native: true);
        var n = rig.C.Native;
        Message(rig);
        rig.Run(200);
        n.Drawn();
        n.Say(n.Shown.Text);
        Assert.That(n.Dirty, Is.False);
        n.Say("another");
        Assert.That(n.Dirty, Is.True);
    }
}
