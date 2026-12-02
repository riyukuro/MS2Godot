using System.Text.RegularExpressions;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The cut scene movie pane over a usm (needs the game data): UICutSceneMovie::Play (@0x14190fef0, uicutscenemovie.cpp:377-389)
/// plays a usm in the pane's own movie (PlayUsm :392-404), and OnLoadComplete (:118-139) shows the skip window (m_exit) unless the
/// path is the intro story. The key prompts and the system text layers are hidden at the same time (FUN_141adb7b0 :1789-1794), the pane's
/// layer (0x21) is not among them.</summary>
[NonParallelizable]
[DataFixture]
public class CutSceneMovieUsmPaneTests
{
    static readonly Regex UsmMovie = new(@"<action\s+name=""PlaySceneMovie""[^>]*?fileName=[""'](?<f>[^""']*\.usm)[""']", RegexOptions.IgnoreCase);

    /// <summary>A member of the pane's movie (m_exit, m_bg: set in its script, not named in the display list).</summary>
    static AsDisplayObject Child(CutSceneMovieController c, string name) => c.Host.Child(name) as AsDisplayObject;

    [Test]
    [GameData]
    public void AUsmShowsTheSkipWindowOverTheVideoAndNoBlackBackdrop()
    {
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs, s => s.Start("common/Common_Opening.usm", 5));
        c.Play(state.Path);
        for (int i = 0; i < 10; i++) p.Tick();
        Assert.That(rt.Errors, Is.Empty);
        Assert.That(Child(c, "m_exit")?.IsVisible, Is.True, "ShowSkipButton (:540-557) at OnLoadComplete");
        Assert.That(Child(c, "m_bg")?.IsVisible, Is.False, "the picture is the HUD's video: a black backdrop would cover it");
        Assert.That(state.AskExitOnEsc(), Is.True, "Esc asks the skip box while the window shows (vfunc_13 :246-254)");
        Assert.That(sent, Is.Empty, "nothing is sent before the answer");
    }

    [Test]
    [GameData]
    public void TheIntroStoryHasNoSkipWindowAtLoad()
    {
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs, s => s.Start("Common/MS2IntroStory.usm", 5));
        c.Play(state.Path);
        for (int i = 0; i < 10; i++) p.Tick();
        Assert.That(Child(c, "m_exit")?.IsVisible ?? false, Is.False, "OnLoadComplete skips ShowSkipButton for m_bIntroStory (:118-139)");
        Assert.That(state.AskExitOnEsc(), Is.False);
    }

    [Test]
    [GameData]
    public void TheSkipWindowShowsWhileTheGuideAndTheSystemTextLayersAreHidden()
    {
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var layers = new MovieLayers();
        var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs, s => { s.Layers = layers; s.Start("common/Common_Opening.usm", 5); });
        c.Play(state.Path);
        for (int i = 0; i < 10; i++) p.Tick();
        Assert.That(layers.IsVisible(CommonDepth.GuideEvent), Is.False);
        Assert.That(layers.IsVisible(CommonDepth.SystemText), Is.False);
        Assert.That(layers.IsVisible(CommonDepth.Cutscene), Is.True, "the pane's own layer is not hidden");
        Assert.That(Child(c, "m_exit")?.IsVisible, Is.True);
    }

    /// <summary>The usm player's subtitle goes to the pane's VideoPlayer the way the client's NetStream does (SendSubtitle @0x140025990 runs the
    /// client object's onSubtitle with the cue's text): the VideoPlayer puts the movie string table's caption into its m_subtitle field, and an
    /// empty text (a cue's end) clears it. The GMS2 opening movie's cues are keys of the usm subtitle table (the data set's english captions).</summary>
    [Test]
    [GameData]
    public void ASubtitleCueFillsThePanesSubtitleField()
    {
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs, s => s.Start("common/Common_Opening.usm", 5));
        var table = Ms2.Formats.World.GameStrings.FlashTable(packs, "en", LobbyFeatures.LocaleOf(packs));
        p.Translate = k => table.TryGetValue(k, out var t) ? t : null;
        c.Play(state.Path);
        for (int i = 0; i < 10; i++) p.Tick();
        var player = c.Host.Child("m_videoPlayer");
        var field = c.Host.Get(player, "m_subtitle") as AsTextField;
        Assert.That(field, Is.Not.Null, "the pane gives its VideoPlayer the subtitle text field");
        Assert.That(c.Subtitle("Common_Opening_caption1"), Is.True);
        string shown = field.text;
        TestContext.Out.WriteLine("caption 1: " + shown);
        Assert.That(shown, Is.Not.Empty);
        Assert.That(table.TryGetValue("Common_Opening_caption1", out var caption1), Is.True, "the usm subtitle keys are in the string table");
        Assert.That(shown, Does.Contain(caption1.Trim()), "the key is turned into the caption by the string table");
        Assert.That(c.Subtitle("Common_Opening_caption2"), Is.True);
        Assert.That(field.text, Is.Not.EqualTo(shown), "the next cue replaces the text");
        Assert.That(c.Subtitle(""), Is.True);
        Assert.That(field.text, Is.Empty, "a cue's end clears the text");
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>A cue whose key the loaded string tables lack shows nothing, not the key (a deviation from the client, which shows the key:
    /// the GMS2 tables have no KiliansTruth_caption keys, so its trigger movie showed raw keys over the picture). A translated cue still shows.</summary>
    [Test]
    [GameData]
    public void ASubtitleCueWithoutATranslationShowsNothing()
    {
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs, s => s.Start("common/KiliansTruth.usm", 5));
        var table = new Dictionary<string, string> { ["KiliansTruth_caption1"] = "first line" };
        p.Translate = k => table.TryGetValue(k, out var t) ? t : null;
        c.Play(state.Path);
        for (int i = 0; i < 10; i++) p.Tick();
        var field = c.Host.Get(c.Host.Child("m_videoPlayer"), "m_subtitle") as AsTextField;
        Assert.That(field, Is.Not.Null);
        Assert.That(c.Subtitle("KiliansTruth_caption1"), Is.True);
        Assert.That(field.text, Does.Contain("first line"), "a key the table has shows its caption");
        Assert.That(c.Subtitle("KiliansTruth_caption2"), Is.True);
        Assert.That(field.text, Is.Empty, "a key the table lacks clears the field instead of showing the key");
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>The HUD frees a pane per movie and the state lives on: after the first movie's pane is gone, the next movie's Esc
    /// does not read the freed pane's m_exit (gone, so never visible) but its own pane's, or the state's ExitShown without one
    /// (vfunc_13 :246-254 reads the pane's own m_exit).</summary>
    [Test]
    [GameData]
    public void AFreedPaneNoLongerAnswersTheNextMoviesEsc()
    {
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs, s => s.Start("common/Common_Opening.usm", 5));
        c.Play(state.Path);
        for (int i = 0; i < 10; i++) p.Tick();
        Assert.That(state.AskExitOnEsc(), Is.True, "the first movie's own pane shows the skip window");
        state.Stop();
        c.Host.Unload();
        c.Detach();
        try
        {
            state.Start("common/Common_Opening.usm", 6);
            Assert.That(state.AskExitOnEsc(), Is.True, "the freed pane's m_exit no longer answers for the next movie");
        }
        finally { state.Stop(); }
    }

    /// <summary>Whole list: every usm the trigger scripts play shows the skip window, except the intro story.</summary>
    [Test]
    [GameData]
    public void EveryTriggerUsmMovieShowsTheSkipWindow()
    {
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { "Common/MS2IntroStory.usm" };
        foreach (var n in packs.List("Xml").Where(n => n.StartsWith("trigger/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml")))
        {
            var text = System.Text.Encoding.UTF8.GetString(packs.Read("Xml", n));
            if (!text.Contains(".usm", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (Match m in UsmMovie.Matches(text)) paths.Add(m.Groups["f"].Value);
        }
        Assert.That(paths.Count, Is.GreaterThan(1));
        var bad = new List<string>();
        foreach (var path in paths)
        {
            var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs, s => s.Start(path, 9));
            c.Play(state.Path);
            for (int i = 0; i < 10; i++) p.Tick();
            bool shown = Child(c, "m_exit")?.IsVisible == true;
            bool backdrop = Child(c, "m_bg")?.IsVisible == true;
            if (shown == CutSceneMovie.IsIntroStory(path) || backdrop || rt.Errors.Count > 0) bad.Add($"{path}: skip window {shown}, backdrop {backdrop}, errors {rt.Errors.Count}");
        }
        TestContext.Out.WriteLine($"{paths.Count} usm movies");
        Assert.That(bad, Is.Empty);
    }
}
