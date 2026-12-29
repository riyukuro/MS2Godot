using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The friends window beside its movie, both over the same players: what explains itself under the mouse, and how the parts look.</summary>
[DataFixture]
public partial class CommunityWindowMovieTests
{
    /// <summary>One of the two windows.</summary>
    sealed class Friends
    {
        public CommunityController C;
        public Player P;
        public UiHost H;
        public CommunityWindowHost Native;
        public readonly List<string> Sent = [];
        public AsDisplayObject Entity => (AsDisplayObject)H.Entity;

        public static Friends Open(bool native, int tab)
        {
            var packs = TestData.Packs(DataSets.Dir());
            bool homes = LobbyFeatures.LocaleOf(packs) != "NA";
            var strings = Ms2.Formats.World.GameStrings.FlashTable(packs, "en", LobbyFeatures.LocaleOf(packs));
            var book = new BuddyBook { Common = id => $"#{id:x}" };
            for (int kind = 1; kind <= 3; kind++)
                for (int i = 0; i < 8; i++)
                    book.Add(new BuddyInfo
                    {
                        Id = kind * 100 + 100 + i + 1, CharacterId = kind * 1000 + i + 1, AccountId = kind * 1000 + i + 1, Name = "Player" + kind + i, Level = 10 + i, JobCode = 10,
                        Received = kind == 2, Blocked = kind == 3, Waiting = kind == 1 && i == 1, Online = kind == 1 && i != 3, Message = kind == 2 ? "Hi" : "",
                        Memo = kind == 3 && i != 1 ? "Bad words" : "", HomeMapId = i % 2 == 0 ? 62000000 : 0, HomePlot = 12, HomeName = "The house", Trophy = (i * 100, i * 20, i * 3),
                    });
            var f = new Friends();
            f.C = new CommunityController(book)
            {
                Common = id => $"#{id:x}", ShowBox = _ => { }, JobName = _ => "Knight", MapName = _ => "Tria", SelfCharacterId = () => 1, IsPartyMember = id => id is 7001 or 1003,
                NearbyPlayers = () => Enumerable.Range(0, 8).Select(i => new NearbyPlayer(i == 3 ? 1001 : 7000 + i, "Nearby" + i, "", 50 + i, 10, i % 2 == 0 ? "The house" : "", "", (i * 50, i * 7, i))),
                Send = p => f.Sent.Add(p.ToString()),
            };
            if (native) { f.Native = new CommunityWindowHost(f.C, homes); f.P = f.Native.Player; }
            else (_, f.P) = TestData.Movies(packs).Open(f.C.Movie, r => r.Budget = 200_000_000);
            (f.P.StageW, f.P.StageH) = (1920, 1080);
            f.P.Translate = k => strings.TryGetValue(k, out var v) ? v : k;
            f.H = new UiHost(f.P, f.C, new UiModel(GameTables.Shared(packs, "en"))) { ClientStageW = 1920, ClientStageH = 1080 };
            f.C.SetTab(tab);
            Assert.That(f.H.Load(), Is.True);
            f.Pass(60);
            if (native) for (int i = 0; i < CommunityWindow.ShownRows; i++) f.Native.Window.PlaceMarks(i, 80, 100);
            return f;
        }

        public void Pass(int ticks) { for (int i = 0; i < ticks; i++) { P.Tick(); Native?.Advance(1.0 / 60); } }
        public void Move(double x, double y) { for (int i = 1; i >= 0; i--) { P.MouseMove(Entity.x + x - i, Entity.y + y); Pass(2); } }
        public void Click(double x, double y) { Move(x, y); P.MouseButton(true); Pass(2); P.MouseButton(false); Pass(25); }
    }

    static readonly int[] Tabs = { CommunityModel.Nearby, CommunityModel.Friends, CommunityModel.Requests, CommunityModel.Blocked };

    [Test, GameData]
    public void AHeldButtonExplainsItselfAsInTheMovie([ValueSource(nameof(Tabs))] int tab)
    {
        var (movie, own) = (Friends.Open(false, tab), Friends.Open(true, tab));
        HeldTooltips.AreTheMovies(movie.H, own.H, own.Native, own.Native.Window.Width, 560, delays: true);
    }

    [Test, GameData]
    public void TheTrophiesAreExplainedAfterARestAndNotUnderAHeldButton()
    {
        var own = Friends.Open(true, CommunityModel.Nearby);
        var w = own.Native.Window;
        var ((x, y), cup) = (w.RowAt(0), w.TrophyRect(0));
        (x, y) = (x + cup.X + 8, y + cup.Y + cup.H / 2);
        own.Move(x, y);
        Assert.That(w.HitTest(x, y), Is.EqualTo(new CommunityHit(CommunityPart.Trophy, 0)));
        own.Pass(8);
        Assert.That(w.TrophiesShown, Is.EqualTo(-1), "the mouse has only just come");
        own.Pass(12);
        Assert.That(w.TrophiesShown, Is.EqualTo(0), "after 0.3 s");
        own.P.MouseButton(true); own.Pass(30);
        Assert.That(w.TrophiesShown, Is.EqualTo(-1), "pressed");
        own.P.MouseButton(false); own.Pass(30);
        Assert.That(w.TrophiesShown, Is.EqualTo(-1), "let go");
        own.Move(300, 40); own.Pass(5); own.Move(x, y); own.Pass(20);
        Assert.That(w.TrophiesShown, Is.EqualTo(0), "come back");
        own.Move(300, 40);
        Assert.That(w.TrophiesShown, Is.EqualTo(-1), "left");
    }

    /// <summary>What a blocked row's note shows and how it is lit, while it is typed, after Enter and with the server's answer.</summary>
    [Test, GameData]
    public void ATypedNoteStaysInItsRowAfterEnter()
    {
        var lines = new List<string>[] { [], [] };
        foreach (bool native in new[] { false, true })
        {
            var f = Friends.Open(native, CommunityModel.Blocked);
            var plan = native ? f.Native.Window : new CommunityWindow(LobbyFeatures.LocaleOf(TestData.Packs(DataSets.Dir())) != "NA");
            var (rowX, rowY) = plan.RowAt(0);
            var r = plan.MemoRect;
            var box = (X: rowX + r.X, Y: rowY + r.Y, Width: r.W, Height: r.H);
            double x = Math.Floor(box.X + 150), y = Math.Floor(box.Y + 15);
            string Typed(AsDisplayObject d)
            {
                if (d is AsTextField { type: "input" } t && t.GetBounds(f.Entity) is var b && b.Y > box.Y - 5 && b.Y < box.Y + 20) return t.Text;
                return d is AsContainer c ? c.Children.Select(Typed).FirstOrDefault(s => s != null) : null;
            }
            string Text() => !native ? Typed(f.Entity) : plan.Model.Editing != null ? plan.Model.Field.Text : plan.Model.Rows[0].Memo;
            string Look() => !native ? PartLooks.OfMovie(f.H, box) : plan.NoteLit(0) ? "over" : "none";
            bool Hinted(AsDisplayObject d) => d.IsVisible && (d.name == "m_textClick" && d.GetBounds(f.Entity) is var b && b.Y > box.Y - 5 && b.Y < box.Y + 20 || d is AsContainer c && c.Children.Any(Hinted));
            var (ext, tip) = (f.P.External, false);
            f.P.External = (what, args) => { if (what == "Tooltip") tip = args[0] is "createTooltip"; return ext(what, args); };
            void Note(string step, Action act)
            {
                act(); f.Pass(30);
                lines[native ? 1 : 0].Add($"{step}: '{Text()}' {Look()}{((native ? plan.NoteHinted(0) : Hinted(f.Entity)) ? " Click" : "")}{(tip ? " explained" : "")} sent {f.Sent.Count}");
            }
            void Enter() => f.C.OnKey(true);
            Note("open", () => { });
            Note("over", () => f.Move(x, y));
            Note("clicked", () => f.Click(x, y));
            Note("typed", () => f.P.TypeText("ab"));
            Note("entered", Enter);
            Note("moved on it", () => f.Move(x + 6, y));
            Note("beside", () => f.Move(x, y - 50));
            Note("back", () => f.Move(x, y));
            Note("the server's note", () => f.C.Book.Apply(new BuddyMessage(10) { Id = 401, Name = "Player30", Memo = "Other words" }));
            Note("clicked again", () => f.Click(x + 3, y));
            Note("entered as it is", Enter);
            Note("beside again", () => f.Move(x, y - 50));
            Note("clicked anew", () => f.Click(x, y));
            Note("typed anew", () => f.P.TypeText("cd"));
            Note("clicked in what is typed", () => f.Click(x + 4, y));
            Note("typed on", () =>
            {
                if (native) plan.Model.Field.Select(99, 99);    // without a canvas it does not know where its letters stand
                f.P.TypeText("e");
            });
            Note("off it while typed", () => f.Move(x, y - 50));
            Note("back on what is typed", () => f.Move(x, y));
            Note("entered anew", Enter);
        }
        TestContext.Out.WriteLine(string.Join("\n", lines[0]));
        Assert.That(string.Join("\n", lines[1]), Is.EqualTo(string.Join("\n", lines[0])));
        Assert.That(lines[0].Count(l => l.Contains(" Click ")), Is.InRange(1, lines[0].Count - 1), "the word comes and goes");
    }

    [Test, GameData]
    public void ARefusedNoteIsTypedAnewAndGivesWayToTheOldOne()
    {
        var f = Friends.Open(true, CommunityModel.Blocked);
        var m = f.Native.Window.Model;
        string id = m.Rows[0].Id, old = m.Rows[0].Memo;
        m.EditMemo(id, false);
        f.P.TypeText("ab");
        f.C.OnKey(true);
        Assert.That((m.Rows[0].Memo, f.Sent.Count), Is.EqualTo((old + "ab", 1)));
        m.EditMemo(id, true);                      // the box about the refused words went
        Assert.That((m.Field.Text, m.Rows[0].Memo), Is.EqualTo((old + "ab", old)));
        f.C.OnKey(true);
        Assert.That(f.Sent, Has.Count.EqualTo(2), "it is asked again, not taken as it stands");
        m.EditMemo(id, true);
        m.DropMemo();
        Assert.That(m.Rows[0].Memo, Is.EqualTo(old));
    }

    /// <summary>With the button held from a note that is typed or from the scroll bar's thumb, what the mouse comes over lights up as in
    /// the movie.</summary>
    [Test, GameData]
    public void TheWindowAnswersWhileTheButtonIsHeldFromANoteOrTheThumb([Values] bool thumb)
    {
        var plan = Friends.Open(true, CommunityModel.Blocked).Native.Window;
        var (rowX, rowY) = plan.RowAt(0);
        double x = Math.Floor(rowX + plan.MemoRect.X + 150), y = Math.Floor(rowY + plan.MemoRect.Y + 15);
        var places = new Dictionary<CommunityHit, (double X, double Y, double Width, double Height)>();
        for (double v = 5; v < 835; v += 5)
            for (double u = 5; u < plan.Width; u += 5)
                if (plan.HitTest(u, v) is var h && h.Part is CommunityPart.Close or CommunityPart.Add or CommunityPart.Tab or CommunityPart.Cancel or CommunityPart.ScrollThumb && h.Index < 4)
                    places[h] = !places.TryGetValue(h, out var b) ? (u, v, 0, 0) : (Math.Min(b.X, u), b.Y, Math.Max(b.X + b.Width, u) - Math.Min(b.X, u), v - b.Y);
        var lines = new List<string>[] { [], [] };
        if (thumb)
        {
            var (hit, b) = places.Single(p => p.Key.Part == CommunityPart.ScrollThumb);
            places.Remove(hit);
            (x, y) = (Math.Floor(b.X + b.Width / 2), Math.Floor(b.Y + b.Height / 2));
        }
        foreach (bool native in new[] { false, true })
            foreach (var (hit, b) in places)
            {
                var f = Friends.Open(native, CommunityModel.Blocked);
                string Look() => native ? f.Native.Window.LookOf(hit) : PartLooks.OfMovie(f.H, (b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6));
                if (!thumb) f.Click(x, y);
                f.Move(x + 3, y);
                f.P.MouseButton(true);
                f.Pass(3);
                if (native) Assert.That(thumb ? f.Native.Window.Scroll.Dragging : f.Native.Window.Model.Field.Dragging, Is.True, "held");
                f.Move(Math.Floor(b.X + b.Width / 2), Math.Floor(b.Y + b.Height / 2));
                f.Pass(20);
                string held = Look();
                f.P.MouseButton(false);
                f.Pass(20);
                lines[native ? 1 : 0].Add($"{hit}: held {held}, let go {Look()}");
            }
        TestContext.Out.WriteLine(string.Join("\n", lines[0]) + "\n--\n" + string.Join("\n", lines[1]));
        Assert.That(string.Join("\n", lines[1]), Is.EqualTo(string.Join("\n", lines[0])));
    }

    static readonly CommunityPart[] Looking =
    {
        CommunityPart.Close, CommunityPart.Add, CommunityPart.Tab, CommunityPart.Visit, CommunityPart.Cancel, CommunityPart.Accept, CommunityPart.Decline,
        CommunityPart.ScrollUp, CommunityPart.ScrollDown, CommunityPart.ScrollThumb,
    };

    [Test, GameData]
    public void ThePartsLookAsTheMoviesDoUnderTheMouse([ValueSource(nameof(Tabs))] int tab)
    {
        var w = Friends.Open(true, tab).Native.Window;
        var places = new Dictionary<CommunityHit, (double X, double Y, double Width, double Height)>();
        for (double y = 5; y < 835; y += 5)
            for (double x = 5; x < w.Width; x += 5)
                if (w.HitTest(x, y) is var h && Looking.Contains(h.Part) && h.Index < 3 + (h.Part == CommunityPart.Tab ? 2 : 0))
                    places[h] = !places.TryGetValue(h, out var b) ? (x, y, 0, 0) : (Math.Min(b.X, x), b.Y, Math.Max(b.X + b.Width, x) - Math.Min(b.X, x), y - b.Y);
        var apart = new List<string>();
        foreach (var (hit, b) in places)
        {
            var (movie, own) = (Friends.Open(false, tab), Friends.Open(true, tab));
            var box = (b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6);
            double x = Math.Floor(b.X + b.Width / 2), y = Math.Floor(b.Y + b.Height / 2);
            var theirs = PartLooks.Walk(new(movie.Move, d => movie.P.MouseButton(d), movie.Pass, () => PartLooks.OfMovie(movie.H, box)), x, y, 300, 120);
            var ours = PartLooks.Walk(new(own.Move, d => own.P.MouseButton(d), own.Pass, () => own.Native.Window.LookOf(hit)), x, y, 300, 120);
            // the native answer buttons rest until the server answers
            if (hit.Part is CommunityPart.Cancel or CommunityPart.Accept or CommunityPart.Decline)
                foreach (var l in new[] { theirs, ours }) l.RemoveRange(5, l.Count - 5);
            string t = PartLooks.Line(theirs), o = PartLooks.Line(ours), s = string.Join(";", movie.Sent), so = string.Join(";", own.Sent);
            if (t != o || s != so) apart.Add($"{hit}:\n  movie  {t} {s}\n  native {o} {so}");
        }
        Assert.That(apart, Is.Empty, places.Count + " parts\n" + string.Join("\n", apart));
    }
}
