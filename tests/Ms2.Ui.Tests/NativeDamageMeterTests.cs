using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The fight meters drawn by the engine: they list what the movies list for the same records, in the same order and with the same
/// texts, a hit makes no garbage, and the mouse finds the movie's buttons and moves the meter as the movie does.
/// </summary>
[DataFixture]
public class NativeDamageMeterTests
{
    const long Self = 2;

    sealed class Rig
    {
        public uint Now = 1000;
        public readonly BattleRecordManager Records;
        public readonly PartyBook Book;
        public readonly UiController C;
        public UiHost H { get; private set; }

        public Rig(string kind, bool native, int members = 4)
        {
            Records = new BattleRecordManager { Tick = () => Now, CharacterIdOf = id => id, NpcClassOf = _ => 6 };
            Book = new PartyBook { BattleRecords = Records };
            if (members > 0) Party(members);
            C = kind switch
            {
                "party" => new PartyDpsController(Book, Records) { SelfCharacterId = () => Self },
                "chaos" => new ChaosDpsController(Book, Records) { SelfCharacterId = () => Self },
                _ => new IndividualDpsController(Records) { SelfCharacterId = () => Self },
            };
            this.kind = kind;
            Show(native);
        }

        readonly string kind;

        /// <summary>A place of an earlier version, which every new opening finds in its file.</summary>
        public string saved;

        /// <summary>Opens the meter in one of its views, or gives the open one the other view.</summary>
        public void Show(bool native)
        {
            H?.Unload();
            if (saved != null) files.Write(C.TypeName + ".xml", $"<{C.TypeName}><transform {saved} /></{C.TypeName}>");
            C.PartHost = null;
            var packs = TestData.Packs(DataSets.Dir());
            var model = new UiModel(GameTables.Shared(packs, "en"));
            if (native)
            {
                var part = NativeDamageMeter.NewHost(C, kind == "own");
                H = new UiHost(part.Player, C, model);
            }
            else
            {
                var (_, p) = TestData.Movies(packs).Open(C.Movie, r => r.Budget = 40_000_000, C.Libraries);
                (p.StageW, p.StageH) = (1920, 1080);
                H = new UiHost(p, C, model);
            }
            (H.Folder, H.ClientStageW, H.ClientStageH) = (files, 1920, 1080);
            H.Load();
            C.LayoutAndClear(1920, 1080);
        }

        readonly Files files = new();
        sealed class Files : ICharacterFolder
        {
            readonly Dictionary<string, string> all = new();
            public string Read(string file) => all.GetValueOrDefault(file);
            public void Write(string file, string text) => all[file] = text;
        }

        public void Party(int members) => Book.Apply(new PartyInfo(false, 7, 1, Enumerable.Range(1, members).Select(i => new PartyInfoMember(false,
            new PartyUser { CharacterId = i, Name = "M" + i, Level = (short)(10 + i), Job = 10 * i })).ToArray(), false, 0), 1, true);

        public NativeDamageMeter Meter => (C as PartyDpsController)?.Native ?? (C as IndividualDpsController)?.Native;
        public void Hit(long by, long damage) => Records.RecordDamage((int)by, 99, new[] { new Hit(0, -damage) });
        public void Rank() { if (C is PartyDpsController p) p.RebuildRanking(); else ((IndividualDpsController)C).Update(Now); }
        public void Frames(int n) { for (int i = 0; i < n; i++) { H.Player.Tick(); Meter?.Step(1000.0 / 60 + 0.001); } }

        string Row(object clip, params string[] fields) => string.Join(" ", fields.Select(f => H.Get(clip, f) is AsTextField { visible: true } t ? t.text : ""));

        /// <summary>The ranking as it reads: the rows, then the player's own.</summary>
        public List<string> Reads()
        {
            var to = new List<string>();
            if (Meter is { } m)
            {
                string Of(NativeDamageMeter.Face f) => $"{f.Rank} {f.Level} {f.Name} {f.Value}";
                for (int i = 0; i < m.Count; i++) to.Add(Of(m.Rows[i].Now));
                to.Add("me " + (m.OwnShown ? Of(m.Own) : "   "));
                to.Add("time " + m.Time);
                return to;
            }
            string[] fields = { "m_rankText", "m_levelText", "m_nameText", "m_dpsText" };
            object Clip(object o, string n) => H.Get(o, n);
            to.Add(Row(Clip(Clip(H.Entity, "m_TopRank"), "m_current"), fields));
            var more = Clip(H.Entity, "m_members");
            for (int i = 0; i < Rt.ToInt32(H.Get(more, "numChildren")); i++) to.Add(Row(Clip(H.Invoke(more, "getChildAt", i), "m_current"), fields));
            to.Add("me " + Row(Clip(H.Entity, "m_MyRank"), fields));
            to.Add("time " + ((AsTextField)Clip(Clip(H.Entity, "m_timer"), "m_timerText")).text);
            return to;
        }
    }

    /// <summary>The meter goes where its movie goes, up to its corner; a smaller stage still shows it, and it is there again on the old one
    /// and after a new start.</summary>
    [Test]
    [GameData]
    public void TheMeterIsDraggedAsTheMovieAndStaysThere([Values("party", "chaos", "own")] string kind)
    {
        string[] Of(bool native)
        {
            var r = new Rig(kind, native, 1);
            r.Frames(20);
            var told = new List<string>();
            string Place() { var e = (AsDisplayObject)r.H.Entity; return $"{e.x:0},{e.y:0}"; }
            foreach (var (x, y) in new[] { (-50.0, 300.0), (30, 300), (1500, 900), (1900, 300), (2500, 300), (600, -90), (600, 20), (600, 1050), (600, 1500), (1500, 700) })
            {
                var e = (AsDisplayObject)r.H.Entity;
                (e.x, e.y) = (500, 400);
                r.Frames(2);
                var p = r.H.Player;
                // the title shows once the mouse is on the rows
                p.MouseMove(560, 470); r.Frames(2);
                p.MouseMove(560, 418); r.Frames(2);
                p.MouseButton(true); r.Frames(2);
                for (int i = 1; i <= 8; i++) { p.MouseMove(560 + (x - 500) * i / 8, 418 + (y - 400) * i / 8); r.Frames(1); }
                p.MouseMove(60 + x, 18 + y + .1); r.Frames(1);
                p.MouseButton(false); r.Frames(3);
                told.Add($"to {x},{y}: {Place()}");
            }
            void Size(double ow, double oh, double w, double h)
            {
                (r.H.Player.StageW, r.H.Player.StageH, r.H.ClientStageW, r.H.ClientStageH) = (w, h, w, h);
                r.C.Resize(ow, oh, w, h);
                r.Frames(3);
            }
            Size(1920, 1080, 1280, 720); told.Add("smaller: " + Place());
            Size(1280, 720, 1920, 1080); told.Add("back: " + Place());
            r.Show(native); r.Frames(3); told.Add("new start: " + Place());
            return told.ToArray();
        }
        string[] movie = Of(false), drawn = Of(true);
        // the movie does not come back from the small stage it had to be moved on
        Assert.That(drawn[^2..], Is.EqualTo(new[] { "back: 1500,700", "new start: 1500,700" }));
        (movie, drawn) = (movie[..^2], drawn[..^2]);
        for (int i = 0; i < movie.Length; i++) TestContext.Out.WriteLine($"METER {kind} {movie[i]} | {drawn[i]}");
        Assert.That(drawn, Is.EqualTo(movie));
    }

    /// <summary>A version that drew the meters without a bar to drag them by wrote only where they stood; with the share of the screen it
    /// is a file of the original's window.</summary>
    [Test]
    [GameData]
    public void TheMeterStandsWhereAnEarlierVersionLeftIt([Values("party", "chaos", "own")] string kind, [Values] bool native)
    {
        var r = new Rig(kind, native, 1);
        string At(string place)
        {
            r.saved = place;
            r.Show(native);
            var e = (AsDisplayObject)r.H.Entity;
            return $"{e.x:0},{e.y:0}";
        }
        Assert.That((At("x=\"700\" y=\"500\""), At("x=\"4\" y=\"400\""), At("x=\"640\" y=\"360\" rateX=\"0.5\" rateY=\"0.5\"")), Is.EqualTo(("700,500", "4,400", "960,540")));
    }

    [Test]
    [GameData]
    public void TheRankingIsTheMovies([Values("party", "chaos")] string kind)
    {
        var rigs = new[] { new Rig(kind, false), new Rig(kind, true) };
        void Both(Action<Rig> what) { foreach (var r in rigs) { what(r); r.Rank(); r.Frames(80); } }
        void Same(string when) => Assert.That(rigs[1].Reads(), Is.EqualTo(rigs[0].Reads()), when);
        Same("at the start");
        Both(r => { for (int i = 1; i <= 4; i++) r.Hit(i, 1234 * i); r.Now += 3000; });
        Same("after the first hits");
        Both(r => { r.Hit(1, 9_999_999); r.Now += 61_000; });
        Same("the last is the first now");
        for (int mode = 1; mode < 8; mode++)
        {
            Both(r => r.C.OnCallback("onTextToggle", Array.Empty<object>()));
            Same("mode " + mode % 7);
        }
        Both(r => r.C.OnCallback("onReset", Array.Empty<object>()));
        Same("started again");
    }

    [Test]
    [GameData]
    public void TheOwnMeterReadsAsTheMovie()
    {
        var rigs = new[] { new Rig("own", false, 0), new Rig("own", true, 0) };
        for (int mode = 0; mode < 10; mode++)
        {
            foreach (var r in rigs)
            {
                r.Hit(Self, 4321 * (mode + 1));
                r.Now += 1700;
                r.C.OnCallback("onTextToggle", Array.Empty<object>());
                r.Rank();
                r.Now += 200;
                r.Rank();
            }
            var (movie, ours) = ((IndividualDpsController)rigs[0].C, (IndividualDpsController)rigs[1].C);
            Assert.That((ours.MeterText, ours.TimeText, ours.Title, ours.Mode), Is.EqualTo((movie.MeterText, movie.TimeText, movie.Title, movie.Mode)));
            Assert.That(ours.Native.Title, Is.EqualTo(movie.Title));
        }
    }

    /// <summary>The option "Original windows" changed in the middle of a fight: mode, ranking, tallies and clock go on in the other view.</summary>
    [Test]
    [GameData]
    public void AMeterGoesOnInItsOtherView([Values("party", "chaos")] string kind)
    {
        var r = new Rig(kind, true);
        for (int i = 1; i <= 4; i++) r.Hit(i, 1234 * i);
        r.Now += 3000;
        for (int i = 0; i < 2; i++) r.C.OnCallback("onTextToggle", Array.Empty<object>());
        void Settle() { r.Rank(); r.Frames(80); }
        Settle();
        var before = r.Reads();
        foreach (bool native in new[] { false, true })
        {
            r.Show(native);
            Assert.That(r.Meter != null, Is.EqualTo(native));
            Settle();
            Assert.That(r.Reads(), Is.EqualTo(before), "engine: " + native);
            r.Hit(1, 9_999_999);
            r.Now += 5000;
            Settle();
            Assert.That(r.Reads(), Is.Not.EqualTo(before), "the fight goes on");
            before = r.Reads();
        }
    }

    [Test]
    [GameData]
    public void TheOwnMeterGoesOnInItsOtherView()
    {
        var r = new Rig("own", true, 0);
        var c = (IndividualDpsController)r.C;
        void Tick() { r.Rank(); r.Now += 200; r.Rank(); }      // the meter writes every 100 ms
        r.C.OnCallback("onTextToggle", Array.Empty<object>());
        r.Hit(Self, 4321);
        r.Now += 1700;
        Tick();
        foreach (bool native in new[] { false, true })
        {
            var before = (c.MeterText, c.TimeText, c.Title, c.Mode);
            r.Show(native);
            Assert.That((c.MeterText, c.TimeText, c.Title, c.Mode), Is.EqualTo(before), "engine: " + native);
            r.Hit(Self, 98_765);
            r.Now += 2000;
            Tick();
            Assert.That(c.TimeText, Is.Not.EqualTo(before.TimeText));
        }
    }

    [Test]
    public void AValueReadsTheSameWithoutAString()
    {
        uint now = 1000;
        var records = new BattleRecordManager { Tick = () => now, CharacterIdOf = id => id, NpcClassOf = _ => 6 };
        records.StartGroup(0);
        records.AddRecord(0, Self);
        var to = new char[64];
        foreach (long damage in new long[] { 0, 7, 992, 1, 998_999, 1, 12_345_678, 9_000_000_000 })
        {
            if (damage > 0) records.RecordDamage((int)Self, 99, new[] { new Hit((byte)(damage % 2), -damage), new Hit(2, 0) });
            now += 777;
            for (int mode = -1; mode < 10; mode++)
                Assert.That(new string(to, 0, PartyDpsController.WriteMeterText(to, records, 0, Self, mode)), Is.EqualTo(PartyDpsController.MeterText(records, 0, Self, mode)), $"mode {mode}, {damage}");
        }
        Assert.That(PartyDpsController.WriteMeterText(to, records, 0, 77, 0), Is.Zero, "nobody");
    }

    /// <summary>Every rate of up to two hundred hits, also those that stand just between two texts.</summary>
    [Test]
    public void EveryRateReadsTheSameWithoutAString()
    {
        var to = new char[64];
        var other = new List<string>();
        for (int hits = 1; hits <= 200; hits++)
        {
            var records = new BattleRecordManager { Tick = () => 1000, CharacterIdOf = id => id, NpcClassOf = _ => 6 };
            records.StartGroup(0);
            records.AddRecord(0, Self);
            for (int i = 0; i < hits; i++) records.RecordDamage((int)Self, 99, new[] { new Hit(2, 0) });
            for (int i = 1; i <= hits; i++)
            {
                records.RecordDamage((int)Self, 99, new[] { new Hit((byte)(i % 2), -5) });
                for (int mode = 4; mode <= 5; mode++)
                {
                    string ours = new(to, 0, PartyDpsController.WriteMeterText(to, records, 0, Self, mode)), movie = PartyDpsController.MeterText(records, 0, Self, mode);
                    if (ours != movie) other.Add($"{ours} {movie}");
                }
            }
        }
        Assert.That(other, Is.Empty);
    }

    [Test]
    [GameData]
    public void AFightMakesNoGarbage([Values("party", "chaos", "own")] string kind)
    {
        var r = new Rig(kind, true, 10);
        var hits = Enumerable.Range(1, 10).Select(i => new[] { new Hit(0, -100L * i * i) }).ToArray();
        void Fight(int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                int by = i % 10;
                for (int n = 0; n <= i % 7; n++) r.Records.RecordDamage(by + 1, 99, hits[(by * 7 + i / 10) % 10]);
                r.Now += 100;
                if (r.C is PartyDpsController p) p.Update(r.Now); else ((IndividualDpsController)r.C).Update(r.Now);
                r.Meter.Step(100);
            }
        }
        Fight(0, 400);
        Assert.That(Alloc.Least(() => Fight(400, 800)), Is.Zero);
    }

    [Test]
    [GameData]
    public void ABarIsTheShareOfTheLargest()
    {
        var r = new Rig("party", true);
        Assert.That(r.Meter.Rows.Take(4).Select(x => x.Now.Share), Is.All.EqualTo(1.0), "nobody did anything");
        for (int i = 1; i <= 4; i++) r.Hit(i, 100 * i);
        r.Rank();
        r.Frames(80);
        Assert.That(r.Meter.Rows.Take(4).Select(x => x.Now.Share), Is.EqualTo(new[] { 1, .75, .5, .25 }));
        Assert.That(r.Meter.Own.Share, Is.EqualTo(.5));
        // the movie's fill has a hundred steps, of which the last shows no more than the one before
        Assert.That(r.Meter.Rows.Take(4).Select(x => x.Now.Filled / NativeDamageMeter.RowWidth), Is.EqualTo(new[] { 1, 75 / 99d, 50 / 99d, 25 / 99d }).Within(1e-9));
    }

    [Test]
    [GameData]
    public void AnotherMemberSlidesInAndTheRowRests()
    {
        var r = new Rig("party", true);
        for (int i = 1; i <= 4; i++) r.Hit(i, 100 * i);
        r.Rank();
        r.Frames(80);
        r.Hit(1, 1000);
        r.Rank();
        var top = r.Meter.Rows[0];
        Assert.That((top.Slides, top.Now.Id, top.Next.Id), Is.EqualTo((true, 4L, 1L)));
        r.Hit(1, 1000);
        r.Rank();
        Assert.That((top.Slides, top.Next.Value.ToString()), Is.EqualTo((true, "2,100")), "the one who comes keeps counting");
        r.Frames(NativeDamageMeter.SlideFrames);
        Assert.That((top.Slides, top.Now.Id), Is.EqualTo((false, 1L)));
        Assert.That(r.Meter.Moving, "the light runs on");
        r.Frames(NativeDamageMeter.LightEnd);
        Assert.That(r.Meter.Moving, Is.False);
        r.Meter.TakeMarks();
        r.Rank();
        r.Frames(5);
        Assert.That(r.Meter.Marked, Is.EqualTo(NativeDamageMeter.Marks.None), "a meter nothing happens in is not drawn");
    }

    [Test]
    [GameData]
    public void ASlideTakesTheSameTimeAtEveryFrameRate([Values(4, 7, 10, 25)] double ms)
    {
        var r = new Rig("party", true);
        for (int i = 1; i <= 4; i++) r.Hit(i, 100 * i);
        r.Rank();
        r.Frames(80);
        r.Hit(1, 1000);
        r.Rank();
        int from = r.Meter.Rows[0].Frame;
        for (double t = 0; t < 700; t += ms) r.Meter.Step(ms);
        Assert.That(r.Meter.Rows[0].Frame - from, Is.EqualTo(42), "0.7 seconds of 60 frames");
    }

    [Test]
    [GameData]
    public void AThirdMemberInASlideTakesTheSecondsPlace()
    {
        var r = new Rig("party", true);
        for (int i = 1; i <= 4; i++) r.Hit(i, 100 * i);
        r.Rank();
        r.Frames(80);
        r.Hit(1, 1000);
        r.Rank();
        r.Frames(3);
        r.Hit(2, 5000);
        r.Rank();
        var top = r.Meter.Rows[0];
        Assert.That((top.Slides, top.Now.Id, top.Next.Id), Is.EqualTo((true, 1L, 2L)));
        r.Frames(NativeDamageMeter.SlideFrames);
        Assert.That((top.Slides, top.Now.Id, top.Now.Value.ToString()), Is.EqualTo((false, 2L, "5,200")));
    }

    [Test, GameData, NonParallelizable]   // sets UiSound.Requested
    public void AButtonClicksAndTheRestIsSilent([Values("party", "chaos", "own")] string kind)
    {
        var r = new Rig(kind, true);
        var (p, m) = (r.H.Player, r.Meter);
        double x = Rt.ToNumber(r.H.Get(r.H.Entity, "x")), y = Rt.ToNumber(r.H.Get(r.H.Entity, "y"));
        void Move(double tx, double ty) { p.MouseMove(tx, ty); p.Tick(); }
        var got = new List<string>();
        UiSound.Requested = (n, _) => got.Add(n);
        try
        {
            Move(x + 40, y + 65);
            p.MouseButton(true); p.Tick(); p.MouseButton(false); p.Tick();
            Assert.That(got.Count(n => n == UiSound.ButtonClick), Is.Zero);
            var b = m.Buttons.Single(b => b.Is == MeterButton.Mode);
            Move(x + b.X + 8, y + b.Y + 8);
            p.MouseButton(true); p.Tick(); p.MouseButton(false); p.Tick();
            Assert.That(got.Count(n => n == UiSound.ButtonClick), Is.EqualTo(1));
        }
        finally { UiSound.Requested = null; }
    }

    [Test]
    [GameData]
    public void ASmallerPartyHasFewerRows()
    {
        var r = new Rig("party", true, 6);
        Assert.That((r.Meter.Count, r.Meter.Plate.H), Is.EqualTo((6, 200.0)));
        r.Party(3);
        r.Rank();
        Assert.That((r.Meter.Count, r.Meter.Plate.H, r.Meter.Rows[3].Shown), Is.EqualTo((3, 125.0, false)));
    }

    [Test]
    [GameData]
    public void TheMouseOpensTheMeterAndItsButtonsWorkOnce([Values("party", "chaos", "own")] string kind)
    {
        var r = new Rig(kind, true);
        var (p, m) = (r.H.Player, r.Meter);
        double X() => Rt.ToNumber(r.H.Get(r.H.Entity, "x"));
        double Y() => Rt.ToNumber(r.H.Get(r.H.Entity, "y"));
        Assert.That((X(), Y()), Is.EqualTo((4.0, 400.0)));
        void Move(double x, double y) { p.MouseMove(x, y); p.Tick(); }
        void Click(MeterButton what)
        {
            var b = m.Buttons.Single(b => b.Is == what);
            Move(X() + 40, Y() + 65);    // the buttons come with the mouse over the rows
            Move(X() + b.X + 8, Y() + b.Y + 8);
            p.MouseButton(true); p.Tick();
            p.MouseButton(false); p.Tick();
        }
        Move(1000, 1000);
        Assert.That(m.Open, Is.EqualTo(kind == "own"));
        Move(X() + 40, Y() + 65);
        Assert.That(m.Open);
        m.Fold();
        Assert.That(m.Open, "only a phone folds it");
        if (kind != "own") Assert.That(m.Plate.H, Is.EqualTo(268));
        int Mode() => (r.C as PartyDpsController)?.Mode ?? ((IndividualDpsController)r.C).Mode;
        Click(MeterButton.Mode);
        Assert.That(Mode(), Is.EqualTo(1));
        if (r.C is PartyDpsController party)
        {
            var said = new List<string>();
            party.PartyChat = said.Add;
            Click(MeterButton.Notice);
            Assert.That(said, Has.Count.EqualTo(1));
        }
        r.Hit(Self, 500);
        Click(MeterButton.Reset);
        r.Rank();
        Assert.That(m.Own.Value.ToString(), Is.Not.EqualTo("500"));

        // the movie's reach: its corner stays on the screen
        foreach (var (tx, ty, x, y) in new[] { (900.0, 500.0, 840.0, 430.0), (3000, 3000, 1919, 1061), (-900, -900, 0, 0) })
        {
            Move(X() + 60, Y() + 70);
            p.MouseButton(true); Move(tx, ty);
            Assert.That(m.Open, "a held meter stays open where the mouse has left it");
            p.MouseButton(false); p.Tick();
            Assert.That((X(), Y()), Is.EqualTo((x, y)));
        }
        Assert.That(r.C.IsClosed, Is.False);
        Click(MeterButton.Close);
        Assert.That(r.C.IsClosed);
    }

    [Test]
    [GameData]
    public void ATapOpensTheMeterOfAPhone([Values("party", "own")] string kind)
    {
        var r = new Rig(kind, true, 10);
        var (p, m) = (r.H.Player, r.Meter);
        int resized = 0, opened = 0;
        (m.Resized, m.Opened) = (() => resized++, () => opened++);
        m.Touch = true;
        Assert.That((m.Open, m.Listed), Is.EqualTo((false, kind == "own" ? 0 : 3)));
        foreach (var b in m.Buttons)
        {
            var at = m.PlaceOf(b);
            Assert.That(m.At(at.X + 3, at.Y + 3), Is.Not.SameAs(b), "a closed meter has no buttons");
        }
        void Tap(double x, double y)
        {
            p.MouseMove(4 + x, 400 + y); p.Tick();
            p.MouseButton(true); p.Tick();
            p.MouseButton(false); p.Tick();
            p.MouseMove(1500, 1000); p.Tick();
        }
        Tap(40, 65);
        Assert.That((m.Open, opened), Is.EqualTo((true, 1)), "the finger went away and it stays open");
        if (kind != "own")
        {
            m.Fit(m.OpenHigh);
            Assert.That(m.Listed, Is.EqualTo(10));
            m.TakeMarks();
            m.Fit(m.LeastHigh);
            Assert.That(m.TakeMarks(), Is.EqualTo(NativeDamageMeter.Marks.All), "with other rows it is another picture");
            Assert.That((m.Listed, m.Plate.H), Is.EqualTo((3, m.LeastHigh)));
            m.Fit(m.LeastHigh);
            Assert.That(m.TakeMarks(), Is.EqualTo(NativeDamageMeter.Marks.None), "the same room");
            m.Fit(m.OneRowHigh);
            Assert.That((m.Listed, m.Plate.H), Is.EqualTo((1, m.OneRowHigh)));
        }
        foreach (var b in m.Buttons)
        {
            var at = m.PlaceOf(b);
            Assert.That((at.W, at.H), Is.GreaterThanOrEqualTo((58.0, 58.0)));
            Assert.That(at.Y + at.H, Is.LessThan(m.Plate.H));
            Assert.That(m.Buttons.Count(o => m.PlaceOf(o).X < at.X + at.W && m.PlaceOf(o).X + m.PlaceOf(o).W > at.X), Is.EqualTo(1));
        }
        var mode = m.PlaceOf(m.Buttons.Single(b => b.Is == MeterButton.Mode));
        Tap(mode.X + 3, mode.Y + 50);
        Assert.That((r.C as PartyDpsController)?.Mode ?? ((IndividualDpsController)r.C).Mode, Is.EqualTo(1));
        Tap(40, 65);
        Assert.That((m.Open, opened), Is.EqualTo((false, 1)));
        p.MouseMove(44, 465); p.Tick();
        p.MouseButton(true); p.Tick();
        p.MouseMove(700, 600); p.Tick();
        p.MouseButton(false); p.Tick();
        Assert.That((Rt.ToNumber(r.H.Get(r.H.Entity, "x")), Rt.ToNumber(r.H.Get(r.H.Entity, "y"))), Is.EqualTo((4.0, 400.0)), "a finger does not drag it");
        Assert.That(resized, Is.GreaterThanOrEqualTo(3));
        m.Touch = false;
        Assert.That(m.Listed, Is.EqualTo(kind == "own" ? 0 : 10));
    }

    /// <summary>The clock stands in the title of a meter: it goes on while that title shows, also over the folded meter of a phone.</summary>
    [Test]
    [GameData]
    public void TheClockGoesOnWhereverItShows([Values("party", "own")] string kind, [Values] bool touch, [Values] bool open)
    {
        var r = new Rig(kind, true);
        var m = r.Meter;
        m.Touch = touch;
        if (open)
        {
            r.H.Player.MouseMove(44, 465);
            r.H.Player.Tick();
            if (touch) { r.H.Player.MouseButton(true); r.H.Player.Tick(); r.H.Player.MouseButton(false); r.H.Player.Tick(); }
        }
        m.TakeMarks();
        m.SetTime(61_000);
        Assert.That((m.TakeMarks() & NativeDamageMeter.Marks.Time) != 0, Is.EqualTo(m.Titled));
        if (kind == "own" || open) Assert.That(m.Titled);
    }

    /// <summary>A closed meter's dialog is freed, its part is still there for the next one: the touch controls that go, and another meter
    /// that opens, still speak to it. They did so into nothing, and the HUD that left the field stopped half way.</summary>
    [Test]
    [GameData]
    public void AMeterThatIsGoneTakesWhatThePhoneTellsIt([Values("party", "own")] string kind, [Values] bool open)
    {
        var r = new Rig(kind, true);
        var m = r.Meter;
        m.Touch = true;
        if (open) m.Press(new object());
        Assert.That(m.Open, Is.EqualTo(open));
        r.H.Unload();
        r.H.Release();
        Assert.DoesNotThrow(() => { m.Fold(); m.Touch = false; m.Touch = true; });
    }

    /// <summary>The touch controls say so again whenever they arrange the HUD: an open meter stays open.</summary>
    [Test]
    [GameData]
    public void APhoneThatSaysSoTwiceLeavesTheMeterOpen([Values("party", "own")] string kind)
    {
        var m = new Rig(kind, true).Meter;
        m.Touch = true;
        m.Press(new object());
        m.TakeMarks();
        int resized = 0;
        m.Resized = () => resized++;
        m.Touch = true;
        Assert.That((m.Open, resized, m.Marked), Is.EqualTo((true, 0, NativeDamageMeter.Marks.None)));
    }

    /// <summary>The least damage taken is the best: the last of the ranking has the longest bar.</summary>
    [Test]
    [GameData]
    public void TheDamageTakenIsRankedUpwards()
    {
        var r = new Rig("party", true);
        while (((PartyDpsController)r.C).Mode != 6) r.C.OnCallback("onTextToggle", Array.Empty<object>());
        for (int i = 1; i <= 4; i++) r.Records.RecordDamage(99, i, new[] { new Hit(0, -100 * i) });
        r.Rank();
        r.Frames(80);
        Assert.That(r.Meter.Rows.Take(4).Select(x => (x.Now.Id, x.Now.Share)), Is.EqualTo(new[] { (1L, .25), (2L, .5), (3L, .75), (4L, 1.0) }));
    }

    /// <summary>The player's own row shows the player's place, below the last row of the list too.</summary>
    [Test]
    [GameData]
    public void TheOwnRowShowsAPlaceBelowTheList()
    {
        var rigs = new[] { new Rig("party", false, 12), new Rig("party", true, 12) };
        foreach (var r in rigs)
        {
            for (int i = 1; i <= 12; i++) r.Hit(i, i == Self ? 10 : 1000 * i);
            r.Rank();
            r.Frames(80);
        }
        Assert.That(rigs[1].Reads()[^2], Is.EqualTo(rigs[0].Reads()[^2]).And.StartsWith("me 12 "));
    }

    [Test]
    public void ATextLongerThanItsRoomIsCut()
    {
        var text = new LiveText(4);
        Assert.That((text.Set("12345"), text.ToString(), text.Set("12349")), Is.EqualTo((true, "1234", false)));
    }
}
