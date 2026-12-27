using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;
using static Ms2.Ui.Hud.SystemTextController;

namespace Ms2.Ui.Tests;

/// <summary>
/// The system lines drawn by the engine beside the movie's: the same controller is given the same messages at the same times, and in
/// every frame both show the same lines, at the same frame of their timelines (<see cref="NativeSystemText"/>).
/// </summary>
[DataFixture]
public class NativeSystemTextTests
{
    static readonly (int Type, string Clip)[] Clips =
    [
        (Warning, "m_gameWarnMessage"), (Warning2, "m_gameWarnMessage2"), (Info, "m_gameInfoMessage"), (Info2, "m_gameInfoMessage2"),
        (SystemTextController.Quest, "m_questMessage"), (Gm, "m_gmMessage"), (FieldName, "m_fieldMessage"), (Letter, "m_letterMessage"),
        (Emergency, "m_emergency"), (Interact, "m_interactMessage"), (GuildMegaphone, "m_guildMegaphoneMessage"), (AiWarning, "m_aiWarningMessage"),
    ];

    /// <summary>One set of lines, the movie's or ours.</summary>
    sealed class Rig
    {
        public readonly SystemTextController C;
        public UiHost H;
        public double Now = 100_000;
        public readonly List<string> Said = new(), Sounds = new();

        public Rig(bool native, bool classic)
        {
            C = new SystemTextController { TickMs = () => (uint)Now, ClassicBanners = classic };
            C.MessageShown += Said.Add;
            C.SystemSound += Sounds.Add;
            Load(native);
        }

        public void Load(bool native)
        {
            if (native) H = new UiHost(NativeSystemText.NewHost(C).Player, C, HudTests.Model());
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                p.StageW = 1920; p.StageH = 1080;
                H = new UiHost(p, C, HudTests.Model());
            }
            Assert.That(H.Load(), Is.True);
            H.Player.Clock = () => Now;
            for (int i = 0; i < 3; i++) H.Player.Tick();
        }

        public void Switch()
        {
            bool native = C.PartHost == null;
            C.KeepLines();
            H.Unload();
            C.PartHost?.Release();
            Load(native);
        }

        public void Frame()
        {
            Now += NativeSystemText.FrameMs;
            C.Process();
            if (C.Native is { } n) { n.Turn(); return; }
            H.Player.Tick();
            // with the movie's own timing its clock stops at the last quest text and leaves a line up for good: ours goes on
            if (C.ClassicBanners && Slot("m_timer") is AsTimer { running: false } clock && ((AsMovieClip)H.Child("m_questMessage")).Frame > 0)
                clock.start();
        }

        object Slot(string name)
        {
            var o = (AsObject)H.Entity;
            return o.Slots[o.Traits.FindAny(name).Slot];
        }

        static string Texts(AsDisplayObject of, string step)
        {
            string found = "";
            void Walk(AsDisplayObject o)
            {
                if (o is AsTextField f) found += f.Text.TrimEnd('\r', '\n');
                else if (o is AsContainer c)
                    foreach (var k in c.Children)
                        if (k.InstanceName is not ("step1" or "step2" or "step3") || (step ?? "step1") == k.InstanceName) Walk(k);
            }
            Walk(of);
            return found;
        }

        /// <summary>Every line that shows: its type, its frame and its texts.</summary>
        public string Shown()
        {
            var all = new List<string>();
            foreach (var (type, clip) in Clips)
            {
                if (C.Native is { } n)
                {
                    var l = n.Of(type);
                    if (l.Frame > 1) all.Add($"{type}@{l.Frame} {l.Text}/{l.Before}/{l.Oldest}");
                    continue;
                }
                var m = (AsMovieClip)H.Child(clip);
                // the interact line's clip stands on its last frame, on which nothing is to be seen: ours has ended
                if (m.Frame == 0 || type == Interact && m.Frame + 1 == m.totalFrames) continue;
                bool steps = type is Warning or SystemTextController.Quest or GuildMegaphone or AiWarning;
                all.Add($"{type}@{m.Frame + 1} {Texts(m, null)}/{(steps ? Texts(m, "step2") : "")}/{(type == SystemTextController.Quest ? Texts(m, "step3") : "")}");
            }
            return string.Join(", ", all);
        }
    }

    /// <summary>Messages at random times, close together and far apart; the lines of both forms, frame by frame.</summary>
    [Test, GameData]
    public void SameAsTheMovie([Values] bool classic, [Values(1, 2, 3, 4)] int seed)
    {
        Rig movie = new(false, classic), native = new(true, classic);
        var random = new Random(seed * 1000 + (classic ? 1 : 0));
        var log = new List<string>();
        string last = "";
        int number = 0;
        for (int frame = 0; frame < 9000; frame++)
        {
            // busy stretches and quiet ones, in which everything ends
            bool busy = frame / 700 % 2 == 0;
            int odds = frame / 1400 % 3 == 0 ? 12 : 60;
            while (busy && random.Next(odds) == 0)
            {
                int type = Clips[random.Next(4) == 0 ? random.Next(Clips.Length) : random.Next(5)].Type;
                string text = random.Next(5) == 0 ? "again" : random.Next(12) == 0 && type is not (Warning or SystemTextController.Quest) ? "" : $"t{number++}";
                log.Add($"f{frame}: {type} '{text}'");
                foreach (var r in new[] { movie, native })
                    if (type == AiWarning) r.C.ShowTimedMessage(text, type, 1500);
                    else r.C.ShowMessage(text, type, 0);
            }
            string expected = movie.Shown(), shown = native.Shown();
            if (shown != expected)
                Assert.Fail($"frame {frame}\nmovie  {expected}\nnative {shown}\nbefore {last}\n{string.Join("\n", log.TakeLast(12))}");
            last = expected;
            movie.Frame();
            native.Frame();
        }
        Assert.That(number, Is.GreaterThan(100));
        Assert.That(native.Said, Is.EqualTo(movie.Said));
        Assert.That(native.Sounds, Is.EqualTo(movie.Sounds));
    }

    /// <summary>The option that changes the form while lines show: each goes on from where it is, is not told again and ends as it would
    /// have, and those that wait come after it.</summary>
    [Test, GameData]
    public void TheLinesGoOnInTheOtherForm([Values] bool classic, [Values] bool fromNative, [Values(12, 30)] int at)
    {
        foreach (var (type, _) in Clips)
        {
            Rig stays = new(fromNative, classic), changes = new(fromNative, classic);
            for (int i = 0; i < 3; i++)
                foreach (var r in new[] { stays, changes })
                    if (type == AiWarning) r.C.ShowTimedMessage($"line {i}", type, 3000);
                    else r.C.ShowMessage($"line {i}", type, 0);
            for (int f = 0; f < at; f++) { stays.Frame(); changes.Frame(); }
            changes.Switch();
            changes.C.Process();
            string First(Rig r) => r.Shown() is { Length: > 0 } s ? s[..s.IndexOf('/')] : "";
            int FrameOf(string s) => int.Parse(s[(s.IndexOf('@') + 1)..s.IndexOf(' ')]);
            string a = First(stays), b = First(changes);
            Assert.That(b, Is.Not.Empty, $"type {type}: gone; {stays.Shown()}");
            Assert.That(b[b.IndexOf(' ')..], Is.EqualTo(a[a.IndexOf(' ')..]), $"type {type}");
            Assert.That(FrameOf(b), Is.EqualTo(FrameOf(a)).Within(5), $"type {type}");
            List<string> Runs(Rig r)
            {
                var texts = new List<string>();
                for (int f = 0; f < 2500; f++)
                {
                    r.Frame();
                    string t = First(r);
                    if (t.Length > 0) t = t[(t.IndexOf(' ') + 1)..];
                    if (texts.Count == 0 || texts[^1] != t) texts.Add(t);
                }
                return texts;
            }
            var end = Runs(stays);
            Assert.That(Runs(changes), Is.EqualTo(end), $"type {type}: what comes after");
            Assert.That(end[^1], Is.Empty, $"type {type}: ends");
            Assert.That(changes.Said, Is.EqualTo(stays.Said), $"type {type}: told again");
            Assert.That(changes.Sounds, Is.EqualTo(stays.Sounds), $"type {type}: sounds");
        }
    }

    /// <summary>A field's unload keeps nothing, and a timed line of the old field does not end one of the new.</summary>
    [Test, GameData]
    public void NothingIsKeptOverAField([Values] bool native)
    {
        var r = new Rig(native, false);
        r.C.ShowTimedMessage("old", AiWarning, 3000);
        r.C.ShowMessage("old", Gm, 0);
        r.Frame();
        r.H.Unload();
        r.C.PartHost?.Release();
        r.C.ForgetParked();
        r.Load(native);
        Assert.That(r.Shown(), Is.Empty);
        r.C.ShowTimedMessage("new", AiWarning, 3000);
        for (int f = 0; f < 120; f++) r.Frame();
        Assert.That(r.Shown(), Does.Contain("new"));
    }

    /// <summary>The types whose texts are read as markup are those the movie does.</summary>
    [Test, GameData]
    public void MarkupIsReadWhereTheMovieReadsIt()
    {
        foreach (var (type, _) in Clips)
        {
            var r = new Rig(false, true);
            const string text = "a <b>bold</b> word";
            if (type == AiWarning) r.C.ShowTimedMessage(text, type, 3000);
            else r.C.ShowMessage(text, type, 0);
            r.Frame();
            Assert.That(r.Shown().Contains("a bold word"), Is.EqualTo(NativeSystemText.IsMarked(type)), $"type {type}: {r.Shown()}");
        }
    }

    [Test, GameData]
    public void NoLineCostsNothing()
    {
        var r = new Rig(true, false);
        r.C.ShowMessage("a line", Info, 0);
        for (int f = 0; f < 400; f++) r.Frame();
        Assert.That(r.Shown(), Is.Empty);
        r.C.Native.Drawn();
        void Run() { for (int f = 0; f < 600; f++) { r.Now += NativeSystemText.FrameMs; r.C.Process(); r.C.Native.Step(); } }
        Run();
        long bytes = Alloc.Least(Run);
        Assert.That(bytes, Is.Zero);
        Assert.That(r.C.Native.Dirty, Is.False);
    }

    /// <summary>The field's name can be hidden; it is there again when that ends.</summary>
    [Test, GameData]
    public void AHiddenFieldNameDoesNotShow()
    {
        var r = new Rig(true, false);
        r.C.ShowMessage("a field", FieldName, 0);
        for (int i = 0; i < 5; i++) r.Frame();
        var lines = r.C.Native;
        Assert.That(lines.Shows(FieldName), Is.True);
        lines.ShowFieldName(false);
        Assert.That(lines.Shows(FieldName), Is.False);
        lines.ShowFieldName(true);
        Assert.That(lines.Shows(FieldName), Is.True);
    }

    /// <summary>A line after a long pause begins at its beginning.</summary>
    [Test, GameData]
    public void NothingOfAPauseIsCaughtUp()
    {
        var r = new Rig(true, false);
        var lines = r.C.Native;
        for (int i = 0; i < 50; i++) { r.Now += 100; r.C.Process(); lines.Step(); }
        r.C.ShowMessage("a line", Info, 0);
        int first = lines.Of(Info).Frame;
        r.Now += 17;
        lines.Step();
        Assert.That(lines.Of(Info).Frame - first, Is.EqualTo(1));
    }

    /// <summary>The warnings roll on together at an even time, not later with every round.</summary>
    [Test, GameData]
    public void TheWarningsRollAtAnEvenTime()
    {
        var r = new Rig(true, false);
        var movie = new Rig(false, false);
        for (int i = 0; i < 1500; i++)
        {
            if (i % 100 == 0 && i < 1000) foreach (var one in new[] { r, movie }) one.C.ShowMessage("warning " + i, Warning, 0);
            r.Frame();
            movie.Frame();
            Assert.That(r.Shown(), Is.EqualTo(movie.Shown()), "frame " + i);
        }
    }

    /// <summary>On a phone a red line, as a refused purchase's, stands as long as an information line; the lines others wait behind still go on
    /// quickly.</summary>
    [Test, GameData]
    public void OnAPhoneTheLastWarningStandsAsLongAsAnInformationLine([Values] bool native)
    {
        double Stands(int type, bool phone, int more = 0)
        {
            var r = new Rig(native, false);
            if (phone) r.C.WarningHold = SystemTextController.PhoneWarningHoldMs;
            for (int i = 0; i <= more; i++) r.C.ShowMessage("line " + i, type, 0);
            double from = r.Now;
            for (int i = 0; i < 2000 && r.Shown().Length > 0; i++) r.Frame();
            return r.Now - from;
        }
        double info = Stands(Info, true), phone = Stands(Warning, true), desk = Stands(Warning, false);
        Assert.That(phone, Is.EqualTo(info).Within(100), "information " + info);
        Assert.That(phone - desk, Is.EqualTo(SystemTextController.PhoneWarningHoldMs - SystemTextController.WarningHoldMs).Within(40.0));
        Assert.That(Stands(Warning, true, 3) - phone, Is.EqualTo(Stands(Warning, false, 3) - desk).Within(40.0), "those that wait");
    }

    /// <summary>When the last warning and quest text are gone the clock that rolls them stands still: nothing is drawn any more.</summary>
    [Test, GameData]
    public void AfterTheLastLineNothingIsDrawn()
    {
        var r = new Rig(true, false);
        var lines = r.C.Native;
        r.C.ShowMessage("a warning", Warning, 0);
        r.C.ShowMessage("a quest", SystemTextController.Quest, 0);
        for (int i = 0; i < 3000; i++) r.Frame();
        Assert.That(r.Shown(), Is.Empty);
        lines.Drawn();
        for (int i = 0; i < 1000; i++) { r.Frame(); Assert.That(lines.Dirty, Is.False, "frame " + i); }
    }

    /// <summary>From a phone's places back to the client's every text is written again, once.</summary>
    [Test, GameData]
    public void BackToTheClientsPlacesTheTextsAreWrittenAgain()
    {
        var lines = new Rig(true, false).C.Native;
        lines.TakeAnew();
        lines.PhoneRoom = new Ms2.Ui.Phone.NoticeRoom();
        Assert.That(lines.TakeAnew(), Is.False);
        lines.PhoneRoom = null;
        Assert.That((lines.TakeAnew(), lines.TakeAnew()), Is.EqualTo((true, false)));
    }
}
