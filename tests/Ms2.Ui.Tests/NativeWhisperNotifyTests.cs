using Ms2.Avm2.Flash;
using Ms2.Tests;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whisper, gift and boss notes drawn by the engine beside the movie's: the same notes stand at the same places in the same sizes
/// in every frame, grow, fall out and wait alike (<see cref="NativeWhisperNotify"/>).
/// </summary>
[DataFixture]
public class NativeWhisperNotifyTests
{
    sealed class Rig
    {
        public readonly WhisperNotifyController C;
        public UiHost H;
        public double Now = 100_000;
        bool native;

        public Rig(bool native)
        {
            this.native = native;
            C = new WhisperNotifyController { Ticks = () => (long)Now, ProfileImage = (_, p) => p, ProfileImagePath = k => "new" + k };
            Load();
        }

        void Load()
        {
            if (native) H = new UiHost(NativeWhisperNotify.NewHost(C).Player, C, HudTests.Model());
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                p.StageW = 1920; p.StageH = 1080;
                H = new UiHost(p, C, HudTests.Model());
            }
            H.Player.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
        }

        /// <summary>What the option does while notes stand.</summary>
        public void Switch()
        {
            native = !native;
            C.KeepNotes();
            H.Unload();
            C.PartHost?.Release();
            Load();
        }

        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            if (C.Native is { } n) n.Turn(); else H.Player.Tick();
        }

        public (double X, double Y) Place => (((AsDisplayObject)H.Entity).x, ((AsDisplayObject)H.Entity).y);

        /// <summary>Every note: its words, place, size, how much of it shows, and its field and balloon.</summary>
        public List<(string Text, double[] At)> Notes()
        {
            if (C.Native is { } n)
                return n.Rows.Select(r => (r.Text, new[] { r.X, r.Y, r.Scale, r.Alpha, r.Kind == NativeWhisperNotify.Kind.Whisper ? r.Frame : 0, r.FieldW, r.FieldH, r.BalloonW, r.BalloonH })).ToList();
            return ((AsContainer)H.Entity).Children.Select(o =>
            {
                var field = TooltipTests.TextFields(o).First(t => t.InstanceName == "textField");
                var balloon = field.parent.Children.First(c => c.InstanceName == "balloon");
                bool whisper = Math.Abs(field.x - 14) < 2.1;
                return (field.Text.TrimEnd('\r', '\n').Replace('\r', '\n'),
                    new[] { o.x, o.y, o.scaleX, o.alpha, whisper ? ((AsMovieClip)o).Frame : 0, field.width, field.height, balloon.width, balloon.height });
            }).ToList();
        }
    }

    static readonly string[] Texts =
    [
        "hello", "", "two\nlines", "three\nlines\nhere", "a & b", string.Join(' ', Enumerable.Repeat("words", 12)), string.Join(' ', Enumerable.Repeat("many words", 25)),
    ];

    /// <summary>The movie's tweens count whole milliseconds of its clock: what moves may be one ahead or behind.</summary>
    /// <param name="apart">A leave may begin a frame earlier or later than the growth beside it.</param>
    static double Allowed(int value, double[] at, bool apart) => value switch
    {
        0 => .11 + (apart && at[2] != 1 ? .03 : .002) * at[7],
        1 => .11 + (at[3] == 1 ? 0 : .035 * at[8]),
        2 => apart && at[2] != 1 ? .06 : .003,
        3 => at[3] == 1 ? 0 : .035,
        4 => apart && at[4] < NativeWhisperNotify.WhisperFrames ? 1 : 0,
        _ => .11,
    };

    /// <summary>What the two showed in the last three frames: a time that is over just at a frame may count in it or in the next.</summary>
    sealed class Film(Rig movie, Rig native)
    {
        readonly List<(string Text, double[] At)>[] shown = new List<(string Text, double[] At)>[3];
        List<(string Text, double[] At)> expected;

        public void Same(int frame, bool places = true, bool sizes = true, double trembled = 0, bool apart = false)
        {
            // one that has faded out may stay for a frame more
            (shown[0], shown[1], shown[2]) = (shown[1], shown[2], native.Notes().FindAll(n => n.At[3] > .001));
            var last = expected;
            expected = movie.Notes().FindAll(n => n.At[3] > .001);
            if (shown[0] == null || Array.Exists([1, 2, 0], k => Alike(last, shown[k], places, sizes, trembled, apart))) return;
            Assert.Fail($"frame {frame - 1}\nmovie\n  {All(last)}\nnative\n  {string.Join("\n or\n  ", shown.Select(All))}");
        }

        static string All(List<(string Text, double[] At)> l) =>
            string.Join("\n  ", l.Select(n => $"[{n.Text[..Math.Min(12, n.Text.Length)].Replace('\n', ' ')}] {string.Join(' ', n.At.Select(v => v.ToString("0.###")))}"));

        static bool Alike(List<(string Text, double[] At)> expected, List<(string Text, double[] At)> shown, bool places, bool sizes, double trembled, bool apart)
        {
            if (expected.Count != shown.Count) return false;
            // the others come down with the one that leaves
            double falls = (shown.Count > 0 && shown[0].At[3] < 1 ? .035 * shown[0].At[8] : 0) + trembled * shown.Sum(n => n.At[8]);
            for (int i = 0; i < expected.Count; i++)
            {
                if (expected[i].Text != shown[i].Text) return false;
                for (int k = 0; k < expected[i].At.Length; k++)
                {
                    if (k == 1 && !places || k is 0 or 2 && !sizes) continue;
                    if (Math.Abs(expected[i].At[k] - shown[i].At[k]) > Allowed(k, shown[i].At, apart) + (k == 1 ? falls : 0)) return false;
                }
            }
            return true;
        }
    }

    /// <summary>Notes of all kinds and lengths at any time, some of them over the most.</summary>
    [Test, GameData]
    public void SameAsTheMovie([Values(1, 2, 18, 21)] int seed)
    {
        Rig movie = new(false), native = new(true);
        var film = new Film(movie, native);
        Assert.That(native.Place, Is.EqualTo(movie.Place));
        var random = new Random(seed);
        int most = 0, placed = 0, left = -100, grew = -100;
        bool crooked = false;
        for (int frame = 0; frame < 4000; frame++)
        {
            if (random.Next((frame / 1000 % 4) switch { 0 => 60, 3 => 400, _ => 100 }) == 0)
            {
                int count = frame < 1000 && random.Next(5) == 0 ? 5 : 1;
                for (int k = 0; k < count; k++)
                {
                    long id = random.Next(1, 1000);
                    string text = Texts[random.Next(Texts.Length)];
                    bool whisper = random.Next(2) == 0;
                    foreach (var r in new[] { movie, native })
                        if (whisper) r.C.AddWhisper(id, text, "p"); else r.C.AddSystemWhisper(id.ToString(), "p", text);
                }
            }
            int before = native.C.Native.Rows.Count;
            movie.Frame();
            native.Frame();
            var notes = native.C.Native.Rows;
            most = Math.Max(most, notes.Count);
            if (notes.Count < before) left = frame;
            // the movie stacks the notes by what they measure while they grow, so they tremble and stay a unit or two off, and as far off as
            // they were still small when one goes meanwhile, until all are gone; and where one goes, the others' growth stands still for a frame
            if (notes.Any(n => n.Scale != 1 || n.Kind == NativeWhisperNotify.Kind.Whisper && n.Frame < NativeWhisperNotify.WhisperFrames)) grew = frame;
            crooked = notes.Count > 0 && (crooked || left == frame && frame <= grew + 3);
            bool places = !crooked && frame > left + 2 && frame > grew + 3;
            if (places && notes.Count > 1) placed++;
            film.Same(frame, places,
                sizes: frame > left + NativeWhisperNotify.GrowFrames + 2, trembled: .025, apart: true);
        }
        Assert.That((most > 3, placed > 30), Is.EqualTo((true, true)), $"{most} {placed}");
    }

    /// <summary>However many are too many, the last of them all go when their time after the last new one is over.</summary>
    [Test, GameData]
    public void TooManyTakeNoTimeFromTheOthers([Values(3, 4, 6)] int count)
    {
        Rig movie = new(false), native = new(true);
        foreach (var r in new[] { movie, native })
            for (int k = 1; k <= count; k++) r.C.AddWhisper(k, "a", "");
        List<int> Leaves(Rig rig)
        {
            var at = new List<int>();
            for (int frame = 0, before = count; frame < 700; frame++)
            {
                rig.Frame();
                int now = rig.Notes().Count;
                if (now < before) at.Add(frame);
                before = now;
            }
            return at;
        }
        var expected = Leaves(movie);
        var shown = Leaves(native);
        Assert.That(expected, Has.Count.EqualTo(count));
        Assert.That(shown, Has.Count.EqualTo(count));
        for (int i = 0; i < count; i++) Assert.That(shown[i], Is.EqualTo(expected[i]).Within(1), $"{string.Join(' ', shown)} / {string.Join(' ', expected)}");
    }

    /// <summary>The fall of the oldest, with all the others at rest.</summary>
    [Test, GameData]
    public void TheOldestFallsOutLikeTheMovies()
    {
        Rig movie = new(false), native = new(true);
        foreach (var r in new[] { movie, native })
            for (int k = 1; k <= 3; k++) r.C.AddSystemWhisper("" + k, "", Texts[k]);
        var film = new Film(movie, native);
        int falling = 0;
        for (int frame = 0; frame < 700; frame++)
        {
            movie.Frame();
            native.Frame();
            if (native.C.Native.Rows.Any(n => n.Alpha < 1)) falling++;
            film.Same(frame);
        }
        Assert.That((falling, native.C.Native.Rows.Count), Is.EqualTo((24, 0)));
    }

    /// <summary>A gift's slot says what the movie's slot is given, and its note is as wide.</summary>
    [Test, GameData]
    public void AGiftShowsItsItem()
    {
        Rig movie = new(false), native = new(true);
        var items = native.H.Model.Tables.Items;
        int gift = new[] { 11400001, 15000001, 13100001, 13000001, 11400021, 11300451, 15400068 }
            .First(id => Ms2.Ui.Items.Item.Create(items, id, 3) is { Rarity: 3 });   // a rank of its own comes before the packet's
        foreach (var r in new[] { movie, native }) r.C.OnGift("Sender", gift, 3, 5);
        Assert.That(native.C.Native.Rows, Has.Count.EqualTo(1));
        for (int frame = 0; frame < 30; frame++) { movie.Frame(); native.Frame(); }
        var row = native.C.Native.Rows[0];
        var expected = movie.Notes()[0].At;
        Assert.That((row.Kind, row.Look.Empty, row.Look.Icon?.Length > 0), Is.EqualTo((NativeWhisperNotify.Kind.Gift, false, true)));
        Assert.That(row.Look.Under.Concat(row.Look.Over).Select(l => l.Symbol), Does.Contain("export_slot_rank_03"));
        Assert.That(new[] { row.FieldW, row.FieldH, row.BalloonW }, Is.EqualTo(expected[5..8]).Within(.11));
    }

    /// <summary>A sender's picture that comes later is shown by all their notes and by no other.</summary>
    [Test, GameData]
    public void ALatePictureReachesItsSender()
    {
        var native = new Rig(true);
        native.C.AddWhisper(7, "a", "old");
        native.C.AddWhisper(8, "b", "old");
        native.Now += 1100;
        native.C.AddWhisper(7, "c", "old");
        native.C.OnProfileImage(7, "K");
        Assert.That(native.C.Native.Rows.Select(r => r.Picture), Is.EqualTo(new[] { "newK", "old", "newK" }));
    }

    /// <summary>The notes that stand go on in the other form, both ways, and those whose time is over do not come back.</summary>
    [Test, GameData]
    public void TheNotesGoOnInTheOtherForm([Values] bool fromNative)
    {
        var r = new Rig(fromNative);
        for (int k = 1; k <= 3; k++) r.C.AddWhisper(k, "note" + k, "");
        for (int frame = 0; frame < 200; frame++) r.Frame();
        Assert.That(r.Notes().Select(n => n.Text), Is.EqualTo(new[] { "note2", "note3" }));
        for (int k = 0; k < 2; k++)
        {
            r.Switch();
            r.Frame();
            Assert.That(r.Notes().Select(n => n.Text), Is.EqualTo(new[] { "note2", "note3" }));
        }
        for (int frame = 0; frame < 600; frame++) r.Frame();
        Assert.That(r.Notes(), Is.Empty);
        r.Switch();
        r.Frame();
        Assert.That(r.Notes(), Is.Empty);
    }

    /// <summary>On a phone the notes hang from the upper edge, the newest first, within the width and the height they are given.</summary>
    [Test, GameData]
    public void OnAPhoneTheyStayInTheirRoom()
    {
        var r = new Rig(true);
        var part = r.C.Native;
        part.PhoneRoom = (260, 120, false);
        for (int k = 1; k <= 3; k++) r.C.AddSystemWhisper("" + k, "", Texts[5]);
        for (int frame = 0; frame < 60; frame++) r.Frame();
        Assert.That(part.Rows, Is.Not.Empty);
        Assert.That(part.Rows[^1].Y, Is.Zero, "the newest is at the top");
        Assert.That(part.Rows.Count == 1 || part.Rows[0].Y + part.Rows[0].Height <= 120, Is.True);
        foreach (var row in part.Rows) Assert.That((row.X + row.Width, row.Width <= 260), Is.EqualTo((0d, true)));
        double wide = part.Rows.Max(row => row.Width), high = part.Rows[0].Y + part.Rows[0].Height;
        Assert.That(part.Taken, Is.EqualTo(new RectD(-wide, 0, wide, high)), "what others keep off");
        part.PhoneRoom = (260, 120, true);
        foreach (var row in part.Rows) Assert.That(row.X, Is.Zero, "at the left edge");
        Assert.That(part.Taken, Is.EqualTo(new RectD(0, 0, wide, high)));
        part.PhoneRoom = null;
        Assert.That(part.Rows[0].Y, Is.Zero, "the oldest is on the lowest place again");
    }

    /// <summary>The letters are drawn wider than the ruler's: the balloon holds them, and the note above stands on it.</summary>
    [Test, GameData]
    public void TheBalloonHoldsTheDrawnWords()
    {
        var r = new Rig(true);
        var part = r.C.Native;
        for (int k = 1; k <= 2; k++) r.C.AddSystemWhisper("" + k, "", Texts[5]);
        var (old, last) = (part.Rows[0], part.Rows[1]);
        var (wide, high) = (last.BalloonW, last.BalloonH);
        part.Holds(last, 10, 10);
        Assert.That((last.BalloonW, last.BalloonH), Is.EqualTo((wide, high)));
        part.Holds(old, wide + 20, high + 40);
        Assert.That(old.BalloonW, Is.GreaterThan(wide + 20));
        Assert.That(old.BalloonH, Is.GreaterThanOrEqualTo(high + 40));
        Assert.That((old.Y, last.Y), Is.EqualTo((0d, -last.Height)));
    }

    /// <summary>Notes at rest and no notes at all cost nothing.</summary>
    [Test, GameData]
    public void AtRestNothingIsMade()
    {
        var r = new Rig(true);
        var part = r.C.Native;
        void Frames() { for (int k = 0; k < 20; k++) { r.Now += NoticeClock.FrameMs; part.Step(); } }
        Assert.That(Alloc.Least(Frames), Is.Zero);
        r.C.AddWhisper(1, "note", "");
        for (int k = 0; k < 40; k++) r.Frame();
        part.Drawn();
        Frames();
        Assert.That(part.Dirty, Is.False, "a note that stands is not drawn again");
    }

    /// <summary>For the reading aloud of notices: a boss's or a gift's note once, not again in the other form; a whisper is read as chat.</summary>
    [Test, GameData]
    public void ABossesNoteIsToldOnce([Values] bool native)
    {
        var r = new Rig(native);
        var told = new List<string>();
        r.C.MessageShown += told.Add;
        r.C.AddWhisper(1, "whisper", "");
        r.C.AddSystemWhisper("boss", "", "note");
        r.C.OnGift("Sender", 20300327, 3, 5);
        for (int k = 0; k < 40; k++) r.Frame();
        r.Switch();
        for (int k = 0; k < 5; k++) r.Frame();
        var stands = r.Notes().Select(n => n.Text).ToList();
        Assert.That(stands, Has.Count.GreaterThanOrEqualTo(2).And.Contains("whisper"));
        Assert.That(told, Has.Count.EqualTo(stands.Count - 1).And.Contains("note").And.No.Contains("whisper"));
    }

    /// <summary>A gift shows the item: the sender's picture that comes late is not put in its place.</summary>
    [Test, GameData]
    public void ALatePictureDoesNotReplaceTheGift()
    {
        var r = new Rig(true);
        r.C.OnGift("Sender", 20300327, 3, 5);
        r.Frame();
        var part = r.C.Native;
        var row = part.Rows[0];
        (string picture, int version) = (row.Picture, row.Version);
        part.Show(row.Key, "late");
        Assert.That((row.Picture, row.Version), Is.EqualTo((picture, version)));
    }

    [Test, GameData]
    public void TheSameAgainIsNotDrawnAgain()
    {
        var r = new Rig(true);
        var part = r.C.Native;
        r.C.AddWhisper(1, "note", "");
        part.Letters(20);
        part.PhoneRoom = (300, 400, true);
        var row = part.Rows[0];
        part.Show(row.Key, "a");
        for (int i = 0; i < 40; i++) r.Frame();
        part.Drawn();
        int version = row.Version;
        part.Letters(20);
        part.PhoneRoom = (300, 400, true);
        part.Show(row.Key, "a");
        Assert.That((part.Dirty, row.Version), Is.EqualTo((false, version)));
        part.Show(row.Key, "b");
        Assert.That((part.Dirty, row.Version), Is.EqualTo((true, version + 1)));
    }
}
