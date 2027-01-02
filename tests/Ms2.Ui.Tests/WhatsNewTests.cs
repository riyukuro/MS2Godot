using Ms2.Formats.Options;
using Ms2.Formats.Update;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The notes after an update: the file they come from, which of them a start shows, and their window.</summary>
public class WhatsNewTests
{
    static readonly WhatsNew.Version[] Three = new[] { "2026-03-02.2", "2026-03-02", "2026-02-11" }
        .Select(id => new WhatsNew.Version(id, new[] { new WhatsNew.Note("Note of " + id, "K") })).ToArray();

    static string[] Due(string seen, bool had = true) => WhatsNew.Due(Three, had, seen).Select(v => v.Id).ToArray();

    [Test]
    public void NotesOfANewerReleaseAreThoseThisBuildHasNot()
    {
        var own = WhatsNew.Parse("[2026-03-02]\nen: Two.\nko: b\n\n[2026-02-11]\nen: One.\nko: a\n");
        string news = "[2026-03-05]\nen: Four.\nko: d\n\n[2026-03-02]\nen: Three.\nko: c\nen: Two.\nko: b\n\n[2026-02-11]\nen: Old, reworded.\nko: a\n";
        var ahead = WhatsNew.Ahead(news, own);
        Assert.That(ahead.Select(v => v.Id + " " + string.Join("|", v.Notes.Select(n => n.English))), Is.EqualTo(new[] { "2026-03-05 Four.", "2026-03-02 Three." }));
        Assert.That(WhatsNew.Ahead("nonsense", own), Is.Empty);
        Assert.That(WhatsNew.Ahead(null, own), Is.Empty);
        // a stranger's text: no control characters, no endless line or list
        string bad = "[2026-03-05]\n" + string.Concat(Enumerable.Range(0, 500).Select(i => $"en: {i} \u0007{new string('x', 5000)}\nko: {i}\n"));
        var held = WhatsNew.Ahead(bad, own);
        Assert.That(held.Sum(v => v.Notes.Count), Is.LessThanOrEqualTo(60));
        Assert.That(held.SelectMany(v => v.Notes).All(n => n.English.Length <= 400 && !n.English.Any(char.IsControl)), Is.True);
    }

    [Test]
    public void AStartShowsTheVersionsSinceTheLastOne()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Due("2026-02-11"), Is.EqualTo(new[] { "2026-03-02.2", "2026-03-02" }));
            Assert.That(Due("2026-03-02"), Is.EqualTo(new[] { "2026-03-02.2" }), "the second of a day");
            Assert.That(Due("2026-02-28"), Is.EqualTo(new[] { "2026-03-02.2", "2026-03-02" }), "a version whose notes are gone");
            Assert.That(Due("2026-03-02.2"), Is.Empty, "the same build again");
            Assert.That(Due("2027-01-01"), Is.Empty, "an older build again");
        });
    }

    /// <summary>The heads change from dates to numbers one day: what a player has read stays read, and every number is after every date.</summary>
    [Test]
    public void VersionsWithNumbersComeAfterThoseWithDates()
    {
        var all = WhatsNew.Parse(string.Concat(new[] { "1.0", "0.1000", "0.827", "2027-01-05.2", "2027-01-05" }.Select(id => $"[{id}]\nen: Of {id}.\nko: k\n")));
        string[] After(string seen) => WhatsNew.Due(all, true, seen).Select(v => v.Id).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(all.Select(v => v.Id), Is.Ordered.Descending.Using(WhatsNew.Order));
            Assert.That(all.Select(v => v.Shown), Is.EqualTo(new[] { "MS2Godot 1.0", "MS2Godot 0.1000", "MS2Godot 0.827", "2027-01-05", "2027-01-05" }));
            Assert.That(After("2027-01-05"), Is.EqualTo(new[] { "1.0", "0.1000", "0.827", "2027-01-05.2" }));
            Assert.That(After("2027-01-05.2"), Is.EqualTo(new[] { "1.0", "0.1000", "0.827" }));
            Assert.That(After("0.827"), Is.EqualTo(new[] { "1.0", "0.1000" }));
            Assert.That(After("0.1000"), Is.EqualTo(new[] { "1.0" }));
            Assert.That(After("1.0"), Is.Empty);
        });
        string[] Ahead(int own) => WhatsNew.Ahead(string.Concat(all.Select(v => $"[{v.Id}]\nen: Of {v.Id}.\nko: k\n")), all.Skip(own).ToArray()).Select(v => v.Id).ToArray();
        Assert.That(Ahead(3), Is.EqualTo(new[] { "1.0", "0.1000", "0.827" }), "a game whose notes have dates reads those of one with numbers");
        Assert.That(Ahead(1), Is.EqualTo(new[] { "1.0" }));
        Assert.That(WhatsNew.Ahead("[2099-01-02]\nen: New.\nko: k\n", all.Skip(2).ToArray()), Is.Empty, "a date is never ahead of a number");
    }

    [Test]
    public void TheNotesOfANewerNumberedReleaseReachAPlayerWithTheShippedNotes()
    {
        // the update banner offers What's new when the release text carries notes newer than this build's own
        var own = WhatsNew.All;
        Assume.That(own.Count, Is.GreaterThan(0));
        Assume.That(ReleaseName.IsNumber(own[0].Id), "the build's newest notes belong to a numbered release");
        var parts = own[0].Id.Split('.');
        string next = parts[0] + "." + (int.Parse(parts[1]) + 1);
        string Feed(string id) => UpdateCheck.NotesIn($"text\n<!-- whats-new\n[{id}]\nen: A new thing.\nko: k\n-->\n");
        Assert.Multiple(() =>
        {
            Assert.That(WhatsNew.Ahead(Feed(next), own).Select(v => v.Id), Is.EqualTo(new[] { next }));
            // a date sorts before every number, so the notes of a release dated after the build are not ahead of it
            Assert.That(WhatsNew.Ahead(Feed("2099-01-02"), own), Is.Empty);
        });
    }

    [Test]
    public void ANewInstallShowsNothingAndOneFromBeforeTheWindowTheNewestOnly()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Due("", had: false), Is.Empty);
            Assert.That(Due(""), Is.EqualTo(new[] { "2026-03-02.2" }));
            Assert.That(Due(null), Is.EqualTo(new[] { "2026-03-02.2" }));
            Assert.That(WhatsNew.Due(Array.Empty<WhatsNew.Version>(), true, ""), Is.Empty);
        });
    }

    [Test]
    public void OnlyAPlayersOwnStartOpensIt()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WhatsNew.MayOpen(LaunchRoute.FlowScene, false, false), Is.True);
            Assert.That(WhatsNew.MayOpen(LaunchRoute.FlowScene, true, false), Is.False, "no display");
            Assert.That(WhatsNew.MayOpen(LaunchRoute.FlowScene, false, true), Is.False, "a scripted run");
            Assert.That(WhatsNew.MayOpen("res://tests/other.tscn", false, false), Is.False, "a test scene");
            Assert.That(WhatsNew.MayOpen(null, false, false), Is.False);
        });
    }

    [TestCase(LaunchMode.Launcher, WhatsNew.Place.LauncherPage)]
    [TestCase(LaunchMode.Live, WhatsNew.Place.CharacterSelect)]
    [TestCase(LaunchMode.Offline, WhatsNew.Place.CharacterSelect)]
    public void ItNeverOpensOverTheLogin(LaunchMode mode, WhatsNew.Place place)
    {
        Assert.Multiple(() =>
        {
            Assert.That(WhatsNew.OpensAt(LaunchRoute.FlowScene, false, false, mode), Is.EqualTo(place));
            Assert.That(WhatsNew.OpensAt(LaunchRoute.FlowScene, true, false, mode), Is.EqualTo(WhatsNew.Place.None));
            Assert.That(WhatsNew.OpensAt(LaunchRoute.FlowScene, false, true, mode), Is.EqualTo(WhatsNew.Place.None));
        });
    }

    [Test]
    public void TheBuildsNotesAreWholeAndNewestFirst()
    {
        var all = WhatsNew.All;
        Assert.That(all, Is.Not.Empty);
        Assert.That(all.Select(v => v.Id), Is.Ordered.Descending.Using(WhatsNew.Order));
        Assert.That(all.Select(v => v.Id), Is.Unique);
        Assert.That(WhatsNew.Newest, Is.EqualTo(all[0].Id));
        Assert.Multiple(() =>
        {
            foreach (var v in all)
            {
                Assert.That(v.Notes, Is.Not.Empty, v.Id);
                foreach (var n in v.Notes)
                {
                    Assert.That(n.English, Does.Match("^[ -~]{10,160}$").And.EndsWith("."), v.Id);
                    Assert.That(n.Korean.Any(c => c is >= '\uAC00' and <= '\uD7A3'), Is.True, "no Korean: " + n.English);
                    Assert.That(n.Korean, Does.EndWith(".").And.Not.Contain("\\"), n.English);
                }
            }
        });
        Assert.That(WhatsNew.Text().All(c => c is '\n' or >= ' ' and <= '~'), Is.True, "the file is plain ASCII");
    }

    [Test]
    public void TheFileIsRead()
    {
        var v = WhatsNew.Parse("# how\n\n[2026-03-02.2]\nen: One, two.\nko: \\uAC00 1.\n\n[2026-03-02]\r\nen: Three.\r\nko: \\uB098.\r\n");
        Assert.That(v.Select(x => x.Id), Is.EqualTo(new[] { "2026-03-02.2", "2026-03-02" }));
        Assert.That(v[0].Shown, Is.EqualTo("2026-03-02"));
        Assert.That(v[0].Notes, Is.EqualTo(new[] { new WhatsNew.Note("One, two.", "\uAC00 1.") }));
        Assert.That(v[1].Notes, Is.EqualTo(new[] { new WhatsNew.Note("Three.", "\uB098.") }));
    }

    [TestCase("en: One.\nko: 1.", TestName = "A note before any version")]
    [TestCase("[2026-13-02]\n", TestName = "No such month")]
    [TestCase("[v0.827]\n", TestName = "A number has nothing before it")]
    [TestCase("[0.0827]\n", TestName = "A number has no zeros before it")]
    [TestCase("[2026-03-02.1]\n", TestName = "The first of a day has no number")]
    [TestCase("[2026-03-02]\nen: One.\nen: Two.", TestName = "No Korean line")]
    [TestCase("[2026-03-02]\nen: One.\n", TestName = "No Korean line at the end")]
    [TestCase("[2026-03-02]\nko: 1.", TestName = "No English line")]
    [TestCase("[2026-03-02]\nen: One.\nko: \\uAC0", TestName = "Half a letter")]
    [TestCase("[2026-03-02]\nOne.", TestName = "Neither")]
    public void ASlipInTheFileThrows(string text) => Assert.Throws<FormatException>(() => WhatsNew.Parse(text));

    // ---- the window

    static PhoneKit Kit(double k = 1, double text = 1) =>
        new(new PhoneMetrics(new PhoneScreen(1 << 20, (int)(1440 * k), 96), 1700, text), new PhonePartsTests.Letters());

    static NewsView Open(double k = 1, double text = 1, bool korean = false, IReadOnlyList<WhatsNew.Version> versions = null)
    {
        var v = new NewsView(versions ?? WhatsNew.All, korean);
        v.Lay(Kit(k, text));
        return v;
    }

    [Test]
    public void EveryNoteStandsInsideTheListUnderItsDate([Values(0.25, 0.5, 1)] double k, [Values(1, 1.5)] double text, [Values] bool korean)
    {
        var v = Open(k, text, korean);
        var parts = v.List.Parts;
        Assert.Multiple(() =>
        {
            Assert.That(parts.Count(p => p.Name.StartsWith("version ")), Is.EqualTo(WhatsNew.All.Count));
            Assert.That(parts.Count(p => p.Name.StartsWith("mark ")), Is.EqualTo(WhatsNew.All.Sum(x => x.Notes.Count)));
            int last = 0;
            foreach (var p in parts.Where(p => !p.Name.StartsWith("mark ")))
            {
                Assert.That(p.Box.X, Is.GreaterThanOrEqualTo(0), p.Name);
                Assert.That(p.Box.Right, Is.LessThanOrEqualTo(v.List.View.W), p.Name);
                Assert.That(p.Box.Y, Is.GreaterThanOrEqualTo(last), p.Name);
                last = p.Box.Bottom;
            }
            Assert.That(last, Is.LessThanOrEqualTo(v.List.Content));
            Assert.That(v.List.Bar.Empty, Is.EqualTo(v.List.Content <= v.List.View.H));
        });
    }

    [Test]
    public void AllWordsOfANoteAreShown()
    {
        var v = Open();
        var words = v.List.Parts.Where(p => p.Name.StartsWith("note ")).Select(p => p.Texts.Single().Text.Trim());
        Assert.That(string.Join(" ", words), Is.EqualTo(string.Join(" ", WhatsNew.All.SelectMany(x => x.Notes).Select(n => n.English))));
    }

    [Test]
    public void OkStandsInTheMiddleAndClosesAsEnterDoes()
    {
        var v = Open();
        var ok = v.Find("ok");
        Assert.That(2 * ok.Box.X + ok.Box.W, Is.EqualTo(v.Find("window").Box.W).Within(1));
        Assert.That(v.Default, Is.SameAs(ok));
        int closed = 0;
        v.Closed = () => closed++;
        v.Press(v.Default);
        Assert.That(closed, Is.EqualTo(1));
    }

    // ---- on a desktop

    /// <summary>The window as the game lays it out there, where the client's own windows have this scale.</summary>
    static NewsView OnDesktop(int width, int height, double ui, double larger = 1, double text = 1, bool korean = false)
    {
        var v = new NewsView(WhatsNew.All, korean);
        double k = Math.Min(v.Desktop.On(width, height, ui, larger), Math.Min(height / 1440.0, width / (v.ReferenceWidth + 40.0)));
        v.Lay(Kit(k, text), width, height);
        return v;
    }

    static int Letters(NewsView v) => v.List.Parts.First(p => p.Name.StartsWith("note ")).Texts[0].Size;

    [Test]
    public void OnADesktopItIsAPageToRead()
    {
        var v = OnDesktop(1920, 1080, 1);
        Assert.Multiple(() =>
        {
            Assert.That(v.Box.W / 1920.0, Is.InRange(0.45, 0.5));
            Assert.That(v.Box.H / 1080.0, Is.InRange(0.70, 0.75));
            Assert.That(Letters(v), Is.InRange(16, 17));
            var ok = v.Find("ok").Box;
            var notes = v.Find("notes").Box;
            Assert.That(ok.Y - notes.Bottom, Is.EqualTo(v.Kit.M.Gap), "the notes take the room there is");
            Assert.That(v.Box.H - ok.Bottom, Is.InRange(v.Kit.M.Gap, 2 * v.Kit.M.Gap));
        });
    }

    [TestCase(1024, 768, 0.56)]
    [TestCase(1280, 720, 0.698)]
    [TestCase(1920, 1080, 1)]
    [TestCase(1920, 1200, 1)]
    [TestCase(2560, 1440, 1)]
    [TestCase(3840, 2160, 1)]
    [TestCase(3840, 2160, 2)]
    [TestCase(3440, 1440, 1)]
    [TestCase(5120, 1440, 1)]
    public void ItGrowsWithTheScreenAndTheOptionsAndStaysOnIt(int width, int height, double ui)
    {
        double screen = Math.Min(width / 1920.0, height / 1080.0);
        int plain = Letters(OnDesktop(width, height, ui));
        Assert.Multiple(() =>
        {
            Assert.That(plain, Is.GreaterThanOrEqualTo(Math.Max(14, (int)(16 * screen))));
            foreach (double larger in new[] { 1, 1.5, 2 })
            foreach (double text in new[] { 1, 1.5, 2 })
            foreach (bool korean in new[] { false, true })
            {
                var v = OnDesktop(width, height, ui * larger, larger, text, korean);
                string at = $"{larger} {text} {korean}";
                Assert.That(v.Box.W, Is.LessThanOrEqualTo(width * 0.94), at);
                Assert.That(v.Box.H, Is.InRange((int)(height * 0.7), height * 0.94), at);
                Assert.That(Letters(v), larger * text > 1 ? Is.GreaterThan(plain) : Is.EqualTo(plain), at);
                // a line that is too long is not read: about 95 letters of the average width
                Assert.That(v.List.View.W, Is.LessThanOrEqualTo(56 * Letters(v)), at);
                Assert.That(v.List.View.H, Is.GreaterThan(4 * PhoneKit.LinePitch(Letters(v))), at);
                Assert.That(v.Find("window").Box.Has(v.Find("ok").Box) && v.Find("window").Box.Has(v.Find("close").Box), at);
                foreach (var p in v.List.Parts) Assert.That(p.Box.Right, Is.LessThanOrEqualTo(v.List.View.W), at + " " + p.Name);
            }
        });
    }
}
