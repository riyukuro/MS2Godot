using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The mailbox beside its movie, both over the same letters: what explains itself under the mouse, and how the parts look.</summary>
[DataFixture]
public partial class MailWindowMovieTests
{
    /// <summary>One of the two windows.</summary>
    sealed class Mails
    {
        public MailListController C;
        public Player P;
        public UiHost H;
        public MailBook Book;
        public MailWindowHost Native;
        public readonly List<string> Sent = [];
        public AsDisplayObject Entity => (AsDisplayObject)H.Entity;

        public static Mails Open(bool native, params MailInfo[] more)
        {
            var packs = TestData.Packs(DataSets.Dir());
            var tables = GameTables.Shared(packs, "en");
            var strings = Ms2.Formats.World.GameStrings.FlashTable(packs, "en", LobbyFeatures.LocaleOf(packs));
            var book = new MailBook(MailTexts.Empty());
            book.Texts.CommonByKey = tables.Common;
            var letters = new List<MailInfo>();
            for (int i = 0; i < 20; i++)
            {
                var m = new MailInfo { Kind = 101, Id = 101 + i, Sender = "Player" + i, Title = "Letter " + i, Content = i == 2 ? string.Concat(Enumerable.Repeat("A line of a long letter<br>", 60)) : "Hello", SentTime = 1000 - i, ExpireTime = 900_000, ReadTime = i % 3 == 0 ? 1 : 0, Meso = new MailRange { Begin = i == 1 ? 500 : 0 } };
                if (i == 1) m.Attachments[0] = new MailAttachment { ItemId = 20000004, Uid = 700, Slot = 0, Rarity = 1, Amount = 1, Item = new EquipItem { Id = 20000004, Uid = 700, Amount = 1, Rarity = 1 } };
                letters.Add(m);
            }
            letters.AddRange(more);
            book.Apply(new MailMessage.Listed(letters.ToArray()), false, 0);
            var w = new Mails { Book = book };
            w.C = new MailListController(book) { ServerTime = () => 1000, Milliseconds = () => 0, ShowBox = _ => { }, Send = p => w.Sent.Add(p.ToString()) };
            if (native) { w.Native = new MailWindowHost(w.C); w.P = w.Native.Player; }
            else (_, w.P) = TestData.Movies(packs).Open(w.C.Movie, r => r.Budget = 200_000_000);
            (w.P.StageW, w.P.StageH) = (1920, 1080);
            w.P.Translate = k => strings.TryGetValue(k, out var v) ? v : k;
            w.H = new UiHost(w.P, w.C, new UiModel(tables) { HasLocalPlayer = true }) { ClientStageW = 1920, ClientStageH = 1080 };
            Assert.That(w.H.Load(), Is.True);
            if (native) w.Native.Window.TextHeight = h => h.Split("<br>").Length * 19;
            book.Apply(new MailMessage.EndList(), true, 1000);
            w.Pass(60);
            w.Sent.Clear();
            return w;
        }

        public void Pass(int ticks) { for (int i = 0; i < ticks; i++) { P.Tick(); C.Process(); Native?.Advance(1.0 / 60); } }
        public void Move(double x, double y) { for (int i = 1; i >= 0; i--) { P.MouseMove(Entity.x + x - i, Entity.y + y); Pass(2); } }
        public void Click(double x, double y) { Move(x, y); P.MouseButton(true); Pass(2); P.MouseButton(false); Pass(25); }
    }

    /// <summary>The list as it opens, a letter that holds something, and a long one.</summary>
    static readonly int[] Letters = { -1, 1, 2 };

    static (Mails Movie, Mails Own) Both(int letter)
    {
        var both = (Mails.Open(false), Mails.Open(true));
        if (letter >= 0) foreach (var w in new[] { both.Item1, both.Item2 }) { w.Click(300, MailWindow.ListY + (letter + 0.5) * MailWindow.RowHeight); w.Sent.Clear(); }
        return both;
    }

    [Test, GameData]
    public void AHeldButtonExplainsItselfAsInTheMovie([ValueSource(nameof(Letters))] int letter)
    {
        var (movie, own) = Both(letter);
        HeldTooltips.AreTheMovies(movie.H, own.H, own.Native, MailWindow.Width, MailWindow.Height, delays: true);
    }

    [Test, GameData]
    public void TheSendersMenuOpensWhereTheMovieHasIt([Values(35, 60, 100, 140)] int inRow)
    {
        var letter = new MailInfo { Kind = 1, Id = 900, SenderId = 1400, Sender = "Mapler", Title = "A letter", Content = "Hello", SentTime = 900, ExpireTime = 900_000 };
        var said = new List<string>();
        foreach (bool native in new[] { false, true })
        {
            var w = Mails.Open(native, letter);
            w.C.SenderMenuRequested += (name, x, y) => said.Add($"{name} {x - w.Entity.x:0.#} {y - w.Entity.y:0.#}");
            w.Click(MailWindow.TabX + MailWindow.TabStep + MailWindow.TabWidth / 2, MailWindow.TabY + 15);
            w.Move(MailWindow.ListX + inRow, MailWindow.ListY + 17);
            w.P.MouseButton(true, Player.RightButton); w.Pass(2);
            w.P.MouseButton(false, Player.RightButton); w.Pass(2);
        }
        TestContext.Out.WriteLine(string.Join("; ", said));
        Assert.That(said, Has.Count.EqualTo(2));
        Assert.That(said[1], Is.EqualTo(said[0]));
    }

    static bool Looks(MailHit h) => h.Part is >= MailSpot.Close and <= MailSpot.MarkAll or MailSpot.Tab or MailSpot.TextUp or MailSpot.TextDown or MailSpot.TextThumb or MailSpot.Act or MailSpot.Remove
        || h.Part is MailSpot.Row or MailSpot.Mark && h.Index is 1 or 3;

    [Test, GameData]
    public void ThePartsLookAsTheMoviesDoUnderTheMouse([ValueSource(nameof(Letters))] int letter)
    {
        var w = Both(letter).Own.Native.Window;
        var places = new Dictionary<MailHit, (double X, double Y, double Width, double Height)>();
        for (double y = 5; y < MailWindow.Height; y += 5)
            for (double x = 5; x < MailWindow.Width; x += 5)
                if (w.HitTest(x, y) is var h && Looks(h) && h.Part != MailSpot.TakeAll)      // ours: the movie has nothing there
                    places[h] = !places.TryGetValue(h, out var b) ? (x, y, 0, 0) : (Math.Min(b.X, x), b.Y, Math.Max(b.X + b.Width, x) - Math.Min(b.X, x), y - b.Y);
        var apart = new List<string>();
        foreach (var (hit, b) in places)
        {
            if (letter >= 0 && hit.Part < MailSpot.TextUp && hit.Part != MailSpot.Row) continue;
            var (movie, own) = Both(letter);
            var box = hit.Part == MailSpot.Row ? (MailWindow.ListX, b.Y - 3, MailWindow.RowWidth, b.Height + 6) : (b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6);
            double x = hit.Part == MailSpot.Row ? 300 : Math.Floor(b.X + b.Width / 2), y = Math.Floor(b.Y + b.Height / 2);
            int slow = hit.Part == MailSpot.Write ? 8 : 1;                    // its press is played to the end, half a second
            var theirs = PartLooks.Walk(new(movie.Move, d => movie.P.MouseButton(d), n => movie.Pass(n * slow), () => PartLooks.OfMovie(movie.H, box)), x, y, 500, 30);
            var ours = PartLooks.Walk(new(own.Move, d => own.P.MouseButton(d), n => own.Pass(n * slow), () => own.Native.Window.LookOf(hit)), x, y, 500, 30);
            // the button for a new letter stays down after a click until the mouse goes, which the canvas sees to (PressPlay); the native button that takes what a
            // letter holds rests until the server has answered
            if (hit.Part is MailSpot.Write or MailSpot.Act)
                foreach (var looks in new[] { theirs, ours }) looks.RemoveAll(l => hit.Part == MailSpot.Write ? l.Step is "clicked again" or "third" : looks.IndexOf(l) >= looks.FindIndex(c => c.Step == "clicked"));
            string t = PartLooks.Line(theirs), o = PartLooks.Line(ours), s = string.Join(";", movie.Sent), so = string.Join(";", own.Sent);
            if (t != o || s != so) apart.Add($"{hit}:\n  movie  {t} {s}\n  native {o} {so}");
        }
        Assert.That(apart, Is.Empty, places.Count + " parts\n" + string.Join("\n", apart));
    }

    [Test, GameData]
    public void APageButtonLooksAsTheMoviesDoesWhileThereAreMorePages([Values] bool on)
    {
        var more = Enumerable.Range(0, 100).Select(i => new MailInfo { Kind = 101, Id = 1000 + i, Sender = "Player", Title = "Letter", Content = "Hello", SentTime = 500, ExpireTime = 1_000_000 }).ToArray();
        var (x, y) = (on ? 277.0 : 215.0, 601.0);
        string Of(Mails w, Func<string> look)
        {
            if (!on) for (int i = 0; i < 5; i++) w.Click(273 + i, y);
            return PartLooks.Line(PartLooks.Walk(new(w.Move, d => w.P.MouseButton(d), w.Pass, look), x, y, 500, 30));
        }
        var (movie, own) = (Mails.Open(false, more), Mails.Open(true, more));
        string theirs = Of(movie, () => PartLooks.OfMovie(movie.H, (x - 21, y - 21, 42, 42)));
        string ours = Of(own, () => own.Native.Window.LookOf(new(on ? MailSpot.PageOn : MailSpot.PageBack)));
        Assert.That(ours, Is.EqualTo(theirs));
    }

    /// <summary>With the thumb of a long letter held, what the mouse comes over lights up as in the movie.</summary>
    [Test, GameData]
    public void TheWindowAnswersWhileTheThumbIsHeld()
    {
        var plan = Both(2).Own.Native.Window;
        double thumbX = 0, thumbY = 0;
        for (double y = 5; y < MailWindow.Height; y += 5) for (double x = 5; x < MailWindow.Width; x += 2) if (thumbX == 0 && plan.HitTest(x, y).Part == MailSpot.TextThumb) (thumbX, thumbY) = (x + 4, y + 10);
        var lines = new List<string>[] { [], [] };
        for (int n = 0; n < 2; n++)
            foreach (var hit in new MailHit[] { new(MailSpot.Row, 4), new(MailSpot.Mark, 4), new(MailSpot.Tab, 1), new(MailSpot.Close), new(MailSpot.TextUp), new(MailSpot.Remove), new(MailSpot.Write) })
            {
                double l = 9999, t = 9999, r = 0, b = 0;
                for (double v = 5; v < MailWindow.Height; v += 5) for (double u = 5; u < MailWindow.Width; u += 5)
                    if (plan.HitTest(u, v) == hit) (l, t, r, b) = (Math.Min(l, u), Math.Min(t, v), Math.Max(r, u), Math.Max(b, v));
                if (hit.Part == MailSpot.Row) (l, r) = (MailWindow.ListX + 3, MailWindow.ListX + MailWindow.RowWidth - 3);
                var both = Both(2);
                var w = n == 1 ? both.Own : both.Movie;
                string Look() => n == 1 ? w.Native.Window.LookOf(hit) : PartLooks.OfMovie(w.H, (l - 3, t - 3, r - l + 6, b - t + 6));
                w.Move(thumbX, thumbY);
                w.P.MouseButton(true);
                w.Pass(4);
                if (n == 1) Assert.That(w.Native.Window.Text.Dragging, Is.True, "held");
                w.Move(hit.Part == MailSpot.Row ? 300 : Math.Floor((l + r) / 2), Math.Floor((t + b) / 2));
                w.Pass(20);
                string held = Look();
                w.P.MouseButton(false);
                w.Pass(20);
                lines[n].Add($"{hit}: held {held}, let go {Look()}");
            }
        TestContext.Out.WriteLine(string.Join("\n", lines[0]) + "\n--\n" + string.Join("\n", lines[1]));
        Assert.That(string.Join("\n", lines[1]), Is.EqualTo(string.Join("\n", lines[0])));
    }

    /// <summary>When a letter goes while the mouse is where it opened one, the letter that has come under it lights up. (The movie keeps
    /// the yellow of the letter that was open, though the page is empty then.)</summary>
    [Test, GameData]
    public void TheRowUnderTheMouseLightsUpAsTheMoviesDoesWhenALetterGoes([Values(102, 105, 109)] int gone)
    {
        var (movie, own) = Both(4);
        var said = new List<string>[] { [], [] };
        for (int n = 0; n < 2; n++)
        {
            var w = n == 1 ? own : movie;
            string Look(int row) => n == 1 ? w.Native.Window.LookOf(new(MailSpot.Row, row)) : PartLooks.OfMovie(w.H, (MailWindow.ListX, MailWindow.ListY + row * MailWindow.RowHeight, MailWindow.RowWidth, MailWindow.RowHeight));
            void See(string when) => said[n].Add($"{when} {Look(3)} {Look(4)} {Look(5)}".Replace(when == "open" ? "-" : "selected_", ""));
            See("open");
            w.Book.Apply(new MailMessage.Deleted(gone), true, 1000);
            w.Pass(30);
            w.Move(302, MailWindow.ListY + 4.5 * MailWindow.RowHeight);
            w.Pass(20);
            See("gone");
            w.Move(300, MailWindow.ListY + 0.5 * MailWindow.RowHeight);
            w.Pass(20);
            See("away");
        }
        Assert.That(string.Join(", ", said[1]), Is.EqualTo(string.Join(", ", said[0])));
    }
}
